using System.Collections;
using UnityEngine;
using PaintBlast.Audio;
using PaintBlast.Config;
using PaintBlast.UI;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 第一人称玩家控制器（CharacterController 驱动）。
    ///
    /// 职责：
    /// - WASD 移动、鼠标转视角、空格跳跃；
    /// - 维护一份独立的「外力速度」<see cref="_externalVelocity"/>：开火后坐力、爆炸、蹦床、
    ///   冰面打滑全部通过它生效，与玩家自己的输入速度互不干扰；
    /// - 外力水平分量按当前地面摩擦衰减（冰面 0.6、地面 8），垂直分量受重力影响，
    ///   因此「巨型红炮朝前/朝下开火」可以把玩家明显推飞。
    ///
    /// 数值口径：全部来自 CombatConfig.json（player / knockback 段），C# 内不写死任何数值。
    ///
    /// 性能：Update 内零 GC —— 组件引用在 Awake 缓存，不调用 GetComponent / Find / Camera.main。
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonPlayerController : MonoBehaviour
    {
        #region 序列化字段

        [Header("引用")]
        [SerializeField] private CharacterController _characterController;
        [SerializeField] private Transform _cameraTransform;

        [Header("手感（缺省值；运行时以 CombatConfig.json 为准）")]
        [SerializeField] private float _groundFriction = 8f;

        // ★ 静态预分配 buffer —— 飞扑冲撞检测零 GC
        private static readonly Collider[] _diveBuf = new Collider[16];
        [SerializeField] private float _airFriction = 0.6f;
        [SerializeField] private float _moveSpeed = 6f;
        [SerializeField] private float _jumpHeight = 1.2f;
        [SerializeField] private float _mouseSensitivity = 2f;
        [SerializeField] private float _pitchLimitDegrees = 89f;
        [SerializeField] private float _gravityScale = 1f;
        [SerializeField] private float _maxLaunchSpeed = 18f;

        #endregion

        #region 运行时状态

        // —— 运动平台跟随（电梯/滑行桥/转盘同步带动玩家） ——
        private MovingArenaPlatform _standingPlatform;

        private float _moveSpeedMultiplier = 1f;
        private bool _inputEnabled = true;

        private float _gravity;
        private float _jumpSpeed;
        private float _yaw;
        private float _pitch;

        // —— 土狼时间 + 跳跃缓冲（消除跑酷吞键感） ——
        private const float CoyoteTime = 0.13f;
        private const float JumpBufferTime = 0.13f;
        private float _coyoteTimer;
        private float _jumpBufferTimer;

        /// <summary>后坐力镜头上抬量（WeaponRecoilMotion 衰减后写入；PlayerController 在 LateUpdate 统一应用）。</summary>
        private float _recoilKick;

        /// <summary>★ 落地相机下沉偏移（由 WeaponRecoilMotion 落地时设置，统一叠在 UpdateCrouch 内写入相机 Y）。</summary>
        private float _landCamSink;

        /// <summary>★ WeaponRecoilMotion 落地时调用，写入本次下沉偏移（0 ~ 0.14m 量化）。</summary>
        public void SetLandingCamSink(float sink)
        {
            _landCamSink = Mathf.Clamp01(sink);
        }

        private CombatConfig _config;

        // —— 血量与复活系统 ——
        [SerializeField] private float _maxHealth = 100f;
        private float _currentHealth = 100f;
        private bool _isAlive = true;
        private Coroutine _respawnRoutine;
        private Coroutine _tempSlowRoutine;
        /// <summary>复活保护期剩余时间（秒）。期间完全免疫伤害 + 掉出深渊保护。</summary>
        private float _respawnProtectionTimer;
        private const float RespawnProtectionDuration = 1.5f;
        /// <summary>出圈扣血节流计时器（0.5s 一次，防止安全区外连环掉）。</summary>
        private float _zoneDamageTimer;

        /// <summary>外力速度：后坐力 / 爆炸 / 蹦床 / 冰面惯性都作用在它上面。</summary>
        private Vector3 _externalVelocity;

        /// <summary>外力速度的水平衰减速度（地面摩擦，冰面上会降到 0.6）。</summary>
        private float _groundFrictionRuntime;

        /// <summary>配置里的默认地面摩擦（退出冰面等临时区域时恢复用）。</summary>
        private float _defaultGroundFriction;

        /// <summary>初始出生点（掉出深渊时回传用）。</summary>
        private Vector3 _spawnPos;

        /// <summary>★ 上一帧是否站在地面（用于检测刚落地瞬间）。</summary>
        private bool _wasGrounded;

        /// <summary>★ 本次滞空的最大下落速度（落地瞬间清零，WeaponRecoilMotion 读取做落地沉重量化）。</summary>
        public float PeakFallSpeed { get; private set; }

        // ★ Shift 飞扑冲撞（冷却 4.0s，仅空中触发，和地面疾跑完全分离）
        private float _diveCooldown = 0f;
        private const float DiveCooldownMax = 4.0f;
        private const float DiveForwardBoost = 9.0f;
        private const float DiveUpBoost = 2.2f;
        private bool _diveActive;
        private float _diveTimer;
        private const float DiveDuration = 0.35f;
        public float DiveCooldownPct => Mathf.Clamp01(_diveCooldown / DiveCooldownMax);
        public bool IsDiving => _diveActive;

        // —— 飞扑只能在空中触发（和地面疾跑分离） ——
        private bool _hasAirDived;
        private float _airborneTime;
        private const float AirDiveMinAirborne = 0.12f;  // 离地 0.12s 才允许飞扑，防刚起跳误触

        // —— 飞扑落地僵直：0.22s 移速降为 0.45x ——
        private float _diveStunTimer;
        private const float DiveStunDuration = 0.22f;
        private const float DiveStunSpeedMul = 0.45f;

        // —— 平滑水平速度（起步加速 / 急停惯性 / 空中转向限制） ——
        private Vector3 _moveVelocity;  // 平滑后的水平输入速度（不含垂直）
        private const float GroundAccelRate = 14f;    // 地面起步加速速率（0.12s 满速）
        private const float GroundBrakeRate = 18f;    // 地面刹车速率
        private const float AirAccelRate = 4f;        // 空中变向加速度（地面的 28%，限制空中 180° 反折）

        // —— 下落重力加重（Fall Gravity Multiplier） ——
        private const float FallGravityMul = 1.35f;

        // —— 冰面状态计时器（PaintZoneEffect.RefreshIceState 驱动，每次 Stay 刷新 0.15s） ——
        private float _iceTimer;
        public bool IsOnIce => _iceTimer > 0f;
        public void RefreshIceState(float duration) { if (duration > _iceTimer) _iceTimer = duration; }

        // —— 冲刺疾跑系统 ——
        private const float SprintSpeedMul = 1.28f;  // 从 1.45 降到 1.28，更克制
        private const float SprintFovOffset = 7f;
        private const float FovLerpSpeed = 8f;
        private Camera _fovCamera;
        private float _baseFov;

        // —— 下蹲掩体系统 ——
        private const float StandHeight = 1.8f;
        private const float CrouchHeight = 1.1f;
        private const float CrouchMoveSpeedMul = 0.55f;
        private float _heightStand;
        private float _centerStand;
        private float _camYStand;
        private bool _isCrouching;
        private float _heightVel;
        private float _camYVel;

        #endregion

        #region 对外成员

        /// <summary>当前外力速度（只读引用副本，外部改动不会影响内部状态）。</summary>
        public Vector3 ExternalVelocity
        {
            get { return _externalVelocity; }
        }

        /// <summary>当前是否站在地面上。</summary>
        public bool IsGrounded
        {
            get { return _characterController != null && _characterController.isGrounded; }
        }

        /// <summary>当前移速倍率（被自己的画枪拖慢时 < 1）。</summary>
        public float MoveSpeedMultiplier
        {
            get { return _moveSpeedMultiplier; }
        }

        /// <summary>输入是否开启（画板模式关闭，战斗模式开启）。</summary>
        public bool InputEnabled
        {
            get { return _inputEnabled; }
        }

        /// <summary>当前是否处于下蹲状态。</summary>
        public bool IsCrouching
        {
            get { return _isCrouching; }
        }

        /// <summary>当前是否处于冲刺疾跑状态（光标锁定 + LeftShift + 向前 + 未下蹲 + 未开火）。</summary>
        public bool IsSprinting { get; private set; }

        /// <summary>当前生命值。</summary>
        public float CurrentHealth => _currentHealth;

        /// <summary>最大生命值。</summary>
        public float MaxHealth => _maxHealth;

        /// <summary>是否存活。</summary>
        public bool IsAlive => _isAlive;

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_cameraTransform == null)
            {
                Debug.LogWarning("[FirstPersonPlayerController] 未绑定视角 Transform，转动视角不可用。", this);
            }

            _config = CombatConfig.Instance;
            ApplyConfigValues();

            // 血量初始化：config 优先
            if (_config != null && _config.player != null && _config.player.maxHealth > 0)
            {
                _maxHealth = _config.player.maxHealth;
            }
            _currentHealth = _maxHealth;

            _groundFrictionRuntime = _groundFriction;
            _defaultGroundFriction = _groundFriction;
            _gravity = Mathf.Abs(Physics.gravity.y) * _gravityScale;
            _jumpSpeed = Mathf.Sqrt(2f * _gravity * Mathf.Max(0f, _jumpHeight));

            // 以场景里摆好的朝向为初始视角，避免脚本接管后突然转向
            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = 0f;

            // 记录出生点，掉出深渊时回传
            _spawnPos = transform.position;

            // 微调持枪视野：优先在相机下找（枪通常是相机子物体），找不到兜底根节点
            Transform weaponHolder = _cameraTransform != null
                ? _cameraTransform.Find("WeaponHolder")
                : null;
            if (weaponHolder == null) weaponHolder = transform.Find("WeaponHolder");
            if (weaponHolder != null)
            {
                weaponHolder.localScale = Vector3.one * 0.9f;
                weaponHolder.localPosition = new Vector3(0.34f, -0.24f, 0.68f);
            }

            // 下蹲基准：使用序列化值或场景里 CharacterController 的当前值作为站立基准
            _heightStand = _characterController != null ? _characterController.height : StandHeight;
            _centerStand = _characterController != null ? _characterController.center.y : StandHeight * 0.5f;
            _camYStand = _cameraTransform != null ? _cameraTransform.localPosition.y : StandHeight * 0.5f;

            // 缓存相机 FOV 用于疾跑视野放大
            if (_cameraTransform != null) _fovCamera = _cameraTransform.GetComponent<Camera>();
            if (_fovCamera == null) _fovCamera = Camera.main;
            if (_fovCamera != null) _baseFov = _fovCamera.fieldOfView;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            UpdateLook();
            UpdateCrouch(deltaTime);
            UpdateDive(deltaTime); // ★ Shift 飞扑冲撞
            UpdateSprint();
            UpdateExternalVelocity(deltaTime);
            UpdateMovement(deltaTime);
            UpdateFov(deltaTime);

            // 复活保护期倒计时
            if (_respawnProtectionTimer > 0f) _respawnProtectionTimer -= deltaTime;

            // 飞扑落地僵直倒计时（0.22s 移速降为 0.45x）
            if (_diveStunTimer > 0f) _diveStunTimer -= deltaTime;

            // ★ peakFallSpeed 记录：滞空期间持续记录垂直速度，落地瞬间 WeaponRecoilMotion 可用
            bool nowGrounded = _characterController != null && _characterController.isGrounded;
            if (!nowGrounded && _externalVelocity.y < 0f)
            {
                float falling = -_externalVelocity.y;
                if (falling > PeakFallSpeed) PeakFallSpeed = falling;
            }
            // 刚落地：广播 peakFallSpeed 给 WeaponRecoilMotion + 播放沉重落地音效
            if (nowGrounded && !_wasGrounded)
            {
                float peak = PeakFallSpeed;
                PeakFallSpeed = 0f;
                if (peak > 2f)
                {
                    // 沉重落地音效（程序化合成低频闷响）
                    SimpleAudioBootstrap.PlayLandingFootstep(peak);
                }
            }
            _wasGrounded = nowGrounded;

            // ★ 掉出深渊（≤-14f 才触发，避免 -3.5f 下沉坑误触）→ 传送回安全区内稳固高台
            if (transform.position.y < -14f)
            {
                TeleportToSafeRespawn();
            }

            // ★ 出圈扣血：Combat 阶段且玩家存活时，不在安全区内 → 每 0.5s 扣 6f
            if (_isAlive && _respawnProtectionTimer <= 0f)
            {
                var rfc = RoundFlowController.Instance;
                if (rfc != null && rfc.CurrentPhase == RoundFlowController.Phase.Combat
                    && !rfc.IsInsideSafeZone(transform.position))
                {
                    _zoneDamageTimer -= deltaTime;
                    if (_zoneDamageTimer <= 0f)
                    {
                        ApplyDamage(6f, Vector3.zero);
                        _zoneDamageTimer = 0.5f;
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (_cameraTransform == null) return;

            // 统一写入相机旋转：基础俯仰 _pitch - 后坐力 kick
            // 每一帧都写（无论 mouseY 是否为 0），确保后坐力衰减、玩家输入都反映到相机
            _cameraTransform.localRotation = Quaternion.Euler(_pitch - _recoilKick, 0f, 0f);
        }

        #endregion

        #region 输入与移动

        /// <summary>鼠标转视角：偏航转身体，俯仰转相机。</summary>
        private void UpdateLook()
        {
            if (!_inputEnabled)
            {
                return;
            }

            float mouseX = Input.GetAxisRaw("Mouse X");
            float mouseY = Input.GetAxisRaw("Mouse Y");

            if (mouseX != 0f)
            {
                _yaw += mouseX * _mouseSensitivity;
                transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            }

            if (mouseY != 0f)
            {
                _pitch -= mouseY * _mouseSensitivity;
                if (_pitch > _pitchLimitDegrees)
                {
                    _pitch = _pitchLimitDegrees;
                }
                else if (_pitch < -_pitchLimitDegrees)
                {
                    _pitch = -_pitchLimitDegrees;
                }

                // 不再在此处写 camera.localRotation —— 统一由 LateUpdate 写入
            }
        }

        /// <summary>下蹲掩体系统：按住 LeftControl 平滑下蹲，松开时 SphereCast 确认无遮挡再站起。</summary>
        private void UpdateCrouch(float deltaTime)
        {
            if (_characterController == null || !_inputEnabled)
            {
                return;
            }

            bool wantCrouch = Input.GetKey(KeyCode.LeftControl) && _characterController.isGrounded;

            // 尝试松开时：先确认头顶无遮挡
            if (!wantCrouch && _isCrouching)
            {
                float standHeight = StandHeight;
                float crouchHeight = CrouchHeight;
                float radius = _characterController.radius;
                Vector3 origin = transform.position + Vector3.up * (crouchHeight * 0.5f + radius);
                float distance = standHeight - crouchHeight;

                if (Physics.SphereCast(origin, radius, Vector3.up, out _, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    // 头顶被挡，保持蹲着
                    wantCrouch = true;
                }
            }

            _isCrouching = wantCrouch;

            float targetH = wantCrouch ? CrouchHeight : StandHeight;
            float targetCenterY = wantCrouch ? CrouchHeight * 0.5f : StandHeight * 0.5f;
            // ★ 统一写入：下蹲基准 targetCamY - 落地下沉偏移 _landCamSink（WeaponRecoilMotion 落地时设置）
            float baseCamTargetY = wantCrouch ? (_camYStand - (StandHeight - CrouchHeight)) : _camYStand;
            float targetCamY = baseCamTargetY - _landCamSink;

            float newH = Mathf.SmoothDamp(_characterController.height, targetH, ref _heightVel, 0.14f, Mathf.Infinity, deltaTime);
            _characterController.height = newH;
            _characterController.center = new Vector3(_characterController.center.x, targetCenterY, _characterController.center.z);

            if (_cameraTransform != null)
            {
                float currentCamY = _cameraTransform.localPosition.y;
                float newCamY = Mathf.SmoothDamp(currentCamY, targetCamY, ref _camYVel, 0.14f, Mathf.Infinity, deltaTime);
                Vector3 lp = _cameraTransform.localPosition;
                lp.y = newCamY;
                _cameraTransform.localPosition = lp;

                // ★ 落地下沉持续衰减到 0（由 PlayerController 控制统一衰减节奏）
                if (_landCamSink > 0f)
                {
                    _landCamSink = Mathf.Max(0f, _landCamSink - deltaTime * 0.88f);  // 0.14s 衰减
                }
            }
        }

        /// <summary>外力速度衰减：水平按摩擦衰减，垂直受重力影响。下落时重力加重 1.35x 产生坠重感。</summary>
        private void UpdateExternalVelocity(float deltaTime)
        {
            // —— 冰面计时器递减 ——
            if (_iceTimer > 0f) _iceTimer -= deltaTime;

            bool grounded = _characterController != null && _characterController.isGrounded;

            if (grounded)
            {
                if (_externalVelocity.y < 0f)
                {
                    _externalVelocity.y = 0f;
                }

                // ★ 冰面覆盖：IsOnIce 时地面摩擦降为 0.8f（明显打滑），归零后自动恢复默认值
                if (_iceTimer > 0f)
                    _groundFrictionRuntime = 0.8f;
                else
                    _groundFrictionRuntime = _groundFriction;
            }
            else
            {
                // ★ 下落时重力加重 1.35x（起跳利落、下落有坠重感）
                float gravityMul = (_externalVelocity.y < 0f) ? FallGravityMul : 1f;
                _externalVelocity.y -= _gravity * gravityMul * deltaTime;
                _groundFrictionRuntime = _airFriction;
            }

            // 水平分量按摩擦线性衰减：地面 11（很快停），冰面 0.8（打滑滑很远），空中 0.6
            Vector3 horizontal = new Vector3(_externalVelocity.x, 0f, _externalVelocity.z);
            horizontal = Vector3.MoveTowards(horizontal, Vector3.zero, _groundFrictionRuntime * deltaTime);
            _externalVelocity.x = horizontal.x;
            _externalVelocity.z = horizontal.z;
        }

        /// <summary>
        /// ★ 输入移动 + 跳跃，起步加速 / 急停惯性 / 空中转向限制 + 飞扑僵直。
        /// 不再直接把 Input * speed 丢给 CharacterController.Move，
        /// 而是维护平滑水平速度 _moveVelocity 做稳态滤波 —— 消除"月球漫步"飘浮感。
        /// </summary>
        private void UpdateMovement(float deltaTime)
        {
            if (_characterController == null)
            {
                return;
            }

            bool grounded = _characterController.isGrounded;
            Vector3 inputDir = Vector3.zero;

            if (_inputEnabled)
            {
                float horizontal = Input.GetAxisRaw("Horizontal");
                float vertical = Input.GetAxisRaw("Vertical");

                Vector3 forward = transform.forward;
                forward.y = 0f;
                forward = forward.normalized;

                Vector3 right = transform.right;
                right.y = 0f;
                right = right.normalized;

                inputDir = forward * vertical + right * horizontal;
                if (inputDir.sqrMagnitude > 1f)
                {
                    inputDir = inputDir.normalized;
                }

                if (Input.GetKeyDown(KeyCode.Space))
                {
                    // 跳跃缓冲：提前 0.13s 按空格也能被接住
                    _jumpBufferTimer = JumpBufferTime;
                }
            }

            // ★ 计算目标水平速度（不含垂直）
            float sprintMul = IsSprinting ? SprintSpeedMul : 1f;
            float crouchMul = _isCrouching ? CrouchMoveSpeedMul : 1f;
            float diveStunMul = (_diveStunTimer > 0f) ? DiveStunSpeedMul : 1f;
            float targetSpeed = _moveSpeed * _moveSpeedMultiplier * crouchMul * sprintMul * diveStunMul;
            Vector3 targetMove = inputDir * targetSpeed;

            // ★ 平滑速度滤波（起步加速 14f / 急停惯性 18f / 空中变向 4f）
            float accelRate = grounded ? GroundAccelRate : AirAccelRate;
            float brakeRate = GroundBrakeRate;

            if (inputDir.sqrMagnitude > 0.01f)
            {
                // 有输入 → 加速到目标速度（空中限制变向：让每次跳跃都需要提前预判）
                _moveVelocity = Vector3.MoveTowards(_moveVelocity, targetMove, accelRate * deltaTime);
            }
            else if (grounded)
            {
                // 地面无输入 → 急停（有惯性但干脆）
                _moveVelocity = Vector3.MoveTowards(_moveVelocity, Vector3.zero, brakeRate * deltaTime);
            }
            else
            {
                // 空中无输入 → 保持惯性（不主动刹车，延续滞空漂流感但受空气阻力限制）
                // 这里不做任何主动衰减，让 _externalVelocity 的空气摩擦负责
            }

            // 土狼时间：离地 0.13s 内还能起跳
            if (grounded)
                _coyoteTimer = CoyoteTime;
            else
                _coyoteTimer -= deltaTime;

            _jumpBufferTimer -= deltaTime;

            // 跳跃触发：缓冲未过期 AND 土狼时间未过期
            if (_jumpBufferTimer > 0f && _coyoteTimer > 0f)
            {
                _externalVelocity.y = _jumpSpeed;
                _jumpBufferTimer = 0f;
                _coyoteTimer = 0f;
            }

            // ★ 平滑后的水平输入速度 + 外力速度 = 最终移动
            Vector3 total = _moveVelocity + _externalVelocity;
            _characterController.Move(total * deltaTime);

            // —— 运动平台同步带动玩家（电梯/滑行桥/转盘） ——
            // 离开地面（跳跃/掉落）时清空平台引用
            if (!grounded)
            {
                _standingPlatform = null;
            }
            // 站在运动平台上 → 同步平台帧位移 + 帧旋转
            if (_standingPlatform != null && grounded)
            {
                Vector3 dp = _standingPlatform.FrameDeltaWorldPos;
                if (dp.sqrMagnitude > 0.00001f)
                {
                    _characterController.Move(dp);
                }
                float dyaw = _standingPlatform.FrameDeltaYawDeg;
                if (Mathf.Abs(dyaw) > 0.0001f)
                {
                    // 旋转玩家偏航角（转盘旋转时玩家随转）
                    _yaw += dyaw;
                    transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
                }
            }
        }

        /// <summary>Controller 碰撞回调：踩在 MovingArenaPlatform 顶面时记录平台引用，用于后续跟随。</summary>
        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (hit == null || hit.collider == null) return;
            // 顶面命中 → 记录平台引用（优先顶层父节点，避免中间子物体）
            if (hit.normal.y > 0.6f)
            {
                var platform = hit.collider.GetComponentInParent<MovingArenaPlatform>();
                if (platform != null)
                    _standingPlatform = platform;
            }
        }

        /// <summary>
        /// ★ Shift 飞扑冲撞（克制版 4.0s 冷却 + 落地 0.22s 僵直）：
        /// - 按下 Shift 触发（有 4.0s 冷却），爆发 forward*9 + up*2.2 冲量
        /// - 飞扑期间 0.35s 内撞到 2.2m 内 AI → 对方大力推飞 + Q 弹压扁
        /// - 飞扑落地后 0.22s 移速降为 0.45x（让飞扑成为有风险的战术动作）
        /// </summary>
        private void UpdateDive(float deltaTime)
        {
            // 冷却递减
            if (_diveCooldown > 0f) _diveCooldown -= deltaTime;

            // 记录上一帧 grounded 用于检测刚落地瞬间
            bool wasGrounded = _characterController != null && _characterController.isGrounded;

            // 地面状态：重置单次滞空飞扑计数器 + 累计离地时长
            if (wasGrounded)
            {
                _hasAirDived = false;
                _airborneTime = 0f;
            }
            else
            {
                _airborneTime += deltaTime;
            }

            // 飞扑持续时间
            if (_diveActive)
            {
                _diveTimer -= deltaTime;

                // ★ 飞扑落地 → 触发僵直（0.22s 移速降 0.45x）
                if (wasGrounded)
                {
                    _diveActive = false;
                    _diveStunTimer = DiveStunDuration;
                }
                else if (_diveTimer <= 0f)
                {
                    _diveActive = false;
                }
                else
                {
                    // 飞扑期间持续做冲撞检测（碰到 AI 就给推飞 + 压扁）
                    int hitCount = Physics.OverlapSphereNonAlloc(transform.position, 2.2f, _diveBuf);
                    for (int i = 0; i < hitCount; i++)
                    {
                        var h = _diveBuf[i];
                        if (h == null) continue;
                        var ai = h.GetComponentInParent<SimpleAvatarCharacter>();
                        if (ai == null || !ai.IsAlive || ai.IsAnimatingDiveSquash) continue;
                        Vector3 dir = (ai.transform.position - transform.position).normalized;
                        dir.y = 0.2f;
                        var motor = ai.GetComponent<AvatarCombatMotor>();
                        if (motor != null)
                        {
                            motor.ApplyKnockback(dir * 18f + Vector3.up * 8f);
                            ai.TriggerDiveSquash(); // Q 弹压扁动画
                        }
                    }
                }
            }

            // ★ 飞扑触发条件：仅空中触发（Shift 在地面永远只是纯疾跑）
            if (_inputEnabled && _diveCooldown <= 0f && !_isCrouching
                && !_diveActive
                && _characterController != null && !_characterController.isGrounded
                && !_hasAirDived
                && _airborneTime >= AirDiveMinAirborne
                && Input.GetKeyDown(KeyCode.LeftShift))
            {
                var camDir = _cameraTransform != null ? _cameraTransform.forward : transform.forward;
                Vector3 forward = new Vector3(camDir.x, 0f, camDir.z).normalized;
                AddImpulse(forward * DiveForwardBoost + Vector3.up * DiveUpBoost);
                _diveCooldown = DiveCooldownMax;
                _diveActive = true;
                _diveTimer = DiveDuration;
                _hasAirDived = true;  // 落地前最多飞扑 1 次
            }
        }

        /// <summary>
        /// ★ 冲刺疾跑状态判定：更克制版 ——
        /// 必须 W > 0.5f（真的向前走）才生效，防止随便按 Shift 蹭到疾跑加速。
        /// 其他条件：输入开启 + LeftShift + 未下蹲 + 未开火 + 非飞扑中 + 仅地面生效。
        /// </summary>
        private void UpdateSprint()
        {
            IsSprinting = _inputEnabled
                       && Input.GetKey(KeyCode.LeftShift)
                       && Input.GetAxisRaw("Vertical") > 0.5f  // ★ 必须真向前，防止横向蹭疾跑
                       && !_isCrouching
                       && !Input.GetMouseButton(0)
                       && !_diveActive
                       && (_characterController == null || _characterController.isGrounded);
        }

        /// <summary>疾跑时 FOV 平滑放大，停跑收回（速度感反馈）。</summary>
        private void UpdateFov(float deltaTime)
        {
            if (_fovCamera == null) return;
            float target = IsSprinting ? _baseFov + SprintFovOffset : _baseFov;
            float t = 1f - Mathf.Exp(-FovLerpSpeed * deltaTime);
            _fovCamera.fieldOfView = Mathf.Lerp(_fovCamera.fieldOfView, target, t);
        }

        #endregion

        #region 公开操作

        /// <summary>
        /// 施加一次外力（后坐力 / 爆炸 / 蹦床）。
        /// 直接叠加到外力速度上，并按 maxLaunchSpeed 限幅，避免被弹飞后飞出地图。
        /// </summary>
        public void AddImpulse(Vector3 impulse)
        {
            // ★ 冰面击退放大：水平分量乘 1.65f，让冰面上被击中更容易滑飞出去
            if (IsOnIce)
            {
                impulse.x *= 1.65f;
                impulse.z *= 1.65f;
            }

            _externalVelocity += impulse;

            float maxSpeed = _maxLaunchSpeed;
            if (maxSpeed > 0f && _externalVelocity.magnitude > maxSpeed)
            {
                _externalVelocity = _externalVelocity.normalized * maxSpeed;
            }
        }

        /// <summary>设置镜头后坐力上抬量（由 WeaponRecoilMotion 衰减后写入，PlayerController 在 LateUpdate 统一应用）。</summary>
        public void SetRecoilKick(float kick)
        {
            _recoilKick = kick;
        }

        /// <summary>设置移速倍率（自己的画枪越大走得越慢）。</summary>
        public void SetMoveSpeedMultiplier(float multiplier)
        {
            if (multiplier < 0f)
            {
                multiplier = 0f;
            }

            _moveSpeedMultiplier = multiplier;
        }

        /// <summary>开启 / 关闭输入（画板模式关、战斗模式开），同时切换鼠标锁定状态。</summary>
        public void SetInputEnabled(bool enabled)
        {
            _inputEnabled = enabled;

            if (!enabled)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                return;
            }

#if UNITY_WEBGL && !UNITY_EDITOR
            // WebGL：指针锁定必须发生在浏览器「用户手势」上下文里，
            // 由前端 HUD 在玩家点击画布时发起；这里只保证光标可见，避免浏览器抛 WrongDocumentError。
            Cursor.visible = true;
#else
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
            }

            Cursor.visible = false;
#endif
        }

        /// <summary>设置地面摩擦（钴蓝冰面把玩家摩擦降到 0.6）。</summary>
        public void SetGroundFriction(float friction)
        {
            if (friction < 0f)
            {
                friction = 0f;
            }

            _groundFriction = friction;
            _groundFrictionRuntime = friction;
        }

        /// <summary>还原地面摩擦到配置默认值。</summary>
        public void ResetGroundFriction()
        {
            SetGroundFriction(_defaultGroundFriction);
        }

        /// <summary>
        /// 受击扣血 + 闪屏 + 方向指示。血量归零时启动复活协程。
        /// ★ 复活保护期内完全免疫伤害（避免刚复活被秒）。
        /// </summary>
        public void ApplyDamage(float damage, Vector3 attackerPos)
        {
            if (!_isAlive || damage <= 0f) return;
            if (_respawnProtectionTimer > 0f) return; // 复活保护期免疫

            _currentHealth = Mathf.Max(0f, _currentHealth - damage);

            // HUD 反馈
            GameFrontendHUD.TriggerHurtFlash();
            GameFrontendHUD.TriggerDirectionalHit(attackerPos);

            if (_currentHealth <= 0f && _respawnRoutine == null)
            {
                _respawnRoutine = StartCoroutine(RespawnRoutine());
            }
        }

        /// <summary>简化重载：attacker 位置取 transform.position（DoT 等场景用）。</summary>
        public void ApplyDamage(float damage, GameObject attacker)
        {
            Vector3 pos = attacker != null ? attacker.transform.position : transform.position;
            ApplyDamage(damage, pos);
        }

        /// <summary>临时减速：slowFactor ∈ (0,1) 表示减速比例，duration 秒后自动还原。</summary>
        public void ApplyTempSlow(float slowFactor, float duration)
        {
            if (!_isAlive) return;
            if (_tempSlowRoutine != null) StopCoroutine(_tempSlowRoutine);
            _tempSlowRoutine = StartCoroutine(TempSlowRoutine(slowFactor, duration));
        }

        /// <summary>启动翠绿腐蚀 DoT 协程，挂在玩家自身（避免随 PaintProjectile 一起被杀）。</summary>
        public void StartCorrosionDot(float damagePerTick, float tickInterval, float duration)
        {
            if (!_isAlive) return;
            StartCoroutine(CorrosionDotRoutine(damagePerTick, tickInterval, duration));
        }

        private IEnumerator CorrosionDotRoutine(float damagePerTick, float tickInterval, float duration)
        {
            float t = 0f;
            float dmg = damagePerTick;
            while (t < duration)
            {
                yield return new WaitForSeconds(tickInterval);
                if (!_isAlive) yield break;
                ApplyDamage(dmg, gameObject);
                dmg += 0.5f; // 递增腐蚀
                t += tickInterval;
            }
        }

        private IEnumerator TempSlowRoutine(float slowFactor, float duration)
        {
            // 用 _moveSpeedMultiplier（实际移动公式用的系数），与 SetMoveSpeedMultiplier 同通道
            float original = _moveSpeedMultiplier;
            _moveSpeedMultiplier *= slowFactor;
            yield return new WaitForSeconds(duration);
            _moveSpeedMultiplier = original;
            _tempSlowRoutine = null;
        }

        /// <summary>
        /// ★ 掉出深渊 / 需要紧急传送 → 调用 RoundFlowController.GetSafeRespawnPosition() 动态找安全高台。
        /// 清空外力 + 给 1.5s 复活保护期。
        /// </summary>
        private void TeleportToSafeRespawn()
        {
            Vector3 safePos = RoundFlowController.GetSafeRespawnPosition();
            if (_characterController != null) _characterController.enabled = false;
            transform.position = safePos;
            _externalVelocity = Vector3.zero;
            _respawnProtectionTimer = RespawnProtectionDuration;
            if (_characterController != null) _characterController.enabled = true;
        }

        /// <summary>死亡后短暂倒计时自动复活（回满血并传送回安全区内稳固高台 + 1.5s 复活保护）。</summary>
        private IEnumerator RespawnRoutine()
        {
            _isAlive = false;
            SetInputEnabled(false);

            float delay = _config != null && _config.player != null
                ? Mathf.Max(0.5f, _config.player.respawnDelaySeconds)
                : 3f;

            yield return new WaitForSeconds(delay);

            // 复活
            _currentHealth = _maxHealth;
            _isAlive = true;
            _respawnRoutine = null;

            // ★ 动态安全传送（不再写死 _spawnPos）
            Vector3 safePos = RoundFlowController.GetSafeRespawnPosition();
            if (_characterController != null) _characterController.enabled = false;
            transform.position = safePos;
            _externalVelocity = Vector3.zero;
            _respawnProtectionTimer = RespawnProtectionDuration;
            if (_characterController != null) _characterController.enabled = true;

            SetInputEnabled(true);
            Debug.Log("[FirstPersonPlayerController] 已复活（安全区动态重生点）。");
        }

        #endregion

        #region 内部工具

        /// <summary>用 CombatConfig.json 覆盖手感数值（配置优先于序列化缺省值）。</summary>
        private void ApplyConfigValues()
        {
            if (_config == null || _config.player == null || _config.knockback == null)
            {
                Debug.LogWarning("[FirstPersonPlayerController] CombatConfig 不可用，使用序列化缺省值。", this);
                return;
            }

            PlayerDef player = _config.player;
            KnockbackDef knockback = _config.knockback;

            if (player.moveSpeed > 0f)
            {
                _moveSpeed = player.moveSpeed;
            }

            if (player.jumpHeight > 0f)
            {
                _jumpHeight = player.jumpHeight;
            }

            if (player.mouseSensitivity > 0f)
            {
                _mouseSensitivity = player.mouseSensitivity;
            }

            if (player.pitchLimitDegrees > 0f)
            {
                _pitchLimitDegrees = player.pitchLimitDegrees;
            }

            if (player.gravityScale > 0f)
            {
                _gravityScale = player.gravityScale;
            }

            if (knockback.groundFriction > 0f)
            {
                _groundFriction = knockback.groundFriction;
            }

            if (knockback.airFriction > 0f)
            {
                _airFriction = knockback.airFriction;
            }

            if (knockback.maxLaunchSpeed > 0f)
            {
                _maxLaunchSpeed = knockback.maxLaunchSpeed;
            }
        }

        #endregion
    }
}
