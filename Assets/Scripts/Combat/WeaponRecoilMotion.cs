using UnityEngine;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 商业 FPS 三层动态：枪身二阶弹簧后坐 + 镜头上抬自动回正 + 持枪随动/走路晃动。
    /// Update 内零 GC：所有临时变量预分配，无 LINQ / 字符串 / new。
    /// </summary>
    [DisallowMultipleComponent]
    public class WeaponRecoilMotion : MonoBehaviour
    {
        #region 序列化调参

        [Header("目标引用")]
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private Transform _weaponHolder;
        [SerializeField] private FirstPersonPlayerController _playerController;

        [Header("弹簧参数（枪身后坐——扎实机械感 +1 级手感）")]
        [SerializeField] private float _springStiffness = 240f;
        [SerializeField] private float _springDamping = 20f;
        [SerializeField] private float _maxRecoilBackward = 0.065f;  // 枪身后退 6.5cm
        [SerializeField] private float _maxRecoilPitch = 5.5f;       // 枪身上抬 5.5°
        [SerializeField] private float _maxRecoilRoll = 1.8f;        // ★ 开火随机微幅滚转（±1.8°，机械撞击感）
        [SerializeField] private float _maxRecoilYawJitter = 0.6f;   // ★ 开火轻微水平随机抖动（±0.6°）

        [Header("镜头上抬（高速回正）")]
        [SerializeField] private float _maxCameraPitchKick = 1.1f;   // 单发镜头上抬 ~1.1°
        [SerializeField] private float _cameraRecoilReturnSpeed = 20f; // 极快回正
        [SerializeField] private float _cameraPitchThreshold = 0.01f;

        [Header("持枪随动（Weapon Sway）")]
        [SerializeField] private float _swayAmount = 0.3f;
        [SerializeField] private float _swaySmooth = 10f;

        [Header("走路晃动（Walk Bob + Strafe Tilt）")]
        [SerializeField] private float _bobSpeed = 10f;
        [SerializeField] private float _bobAmount = 0.014f;          // ★ 从 0.004 提升到 0.014（明显节奏感）
        [SerializeField] private float _bobPitchAmount = 0f;
        [SerializeField] private float _bobRollAmount = 0f;
        [SerializeField] private float _strafeTiltAmount = 1.2f;     // ★ A/D 横移时相机 Z 轴 ±1.2° 倾斜

        [Header("落地缓冲（沉重 Punch）")]
        [SerializeField] private float _landSinkAmount = 0.045f;     // ★ 从 0.015 提升到 0.045f（更明显的落地沉感）
        [SerializeField] private float _landSinkDuration = 0.16f;   // ★ 从 0.1 提升到 0.16f（0.16s 恢复）
        [SerializeField] private float _landCamSinkAmount = 0.12f;   // ★ 相机 Y 轴瞬时下沉 0.06~0.14m
        [SerializeField] private float _landCamSinkDuration = 0.16f; // ★ 相机下沉回弹时长

        [Header("准星扩散（连射稳如老狗）")]
        [SerializeField] private float _maxMoveSpeedForSpread = 10f;
        [SerializeField] private float _continuousRecoilDecay = 6f;
        [SerializeField] private float _maxContinuousRecoilSpread = 0.15f;

        #endregion

        #region 运行时状态

        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot;

        // 弹簧速度（二阶系统）
        private Vector3 _springPosVel;
        private Vector3 _springRotVel;

        // 瞬时后坐目标（被弹簧拉回）
        private Vector3 _recoilOffsetPos;
        private Vector3 _recoilOffsetRot;

        // 镜头累计上抬量（自动回正，限幅，不影响玩家手动压枪）
        private float _cameraPitchKick;

        // Sway
        private Vector2 _targetSway;
        private Vector2 _currentSway;

        // Walk Bob
        private float _bobTime;
        private bool _wasGrounded;
        private float _landSinkTimer;
        private float _landSinkOffset;

        // 连发积累（给准星扩散用）
        private float _continuousRecoil;

        // 上一帧 Mouse Delta（用于 Sway）
        private float _lastMouseX;
        private float _lastMouseY;

        // —— 冲刺持枪姿态 ——
        private const float SprintPoseLerpSpeed = 10f;
        private const float SprintPosOffsetX = -0.04f;
        private const float SprintPosOffsetY = -0.06f;
        private const float SprintPosOffsetZ = 0.02f;
        private const float SprintRotPitch = 10f;
        private const float SprintRotYaw = -22f;
        private const float SprintRotRoll = 12f;
        private const float SprintBobMul = 1.35f;  // ★ 从 1.5 降到 1.35（冲刺时走路晃动更自然，不过分夸张）
        private float _sprintPoseWeight;

        // ★ Strafe Tilt：当前横移方向的累计倾斜（-1 ~ +1），用于相机 Z 轴倾斜
        private float _strafeTilt;

        // ★ 落地相机 Y 轴下沉状态（二阶弹簧回弹）
        private float _landCamSinkTimer;
        private float _landCamSinkOffset;

        #endregion

        #region 对外 API

        /// <summary>综合移动速度与连发后坐的准星扩散，0~1。</summary>
        public static float CurrentCrosshairSpread { get; private set; }

        /// <summary>
        /// ★ 开火瞬间施加后坐力（枪身弹簧 + 镜头上抬 + 随机滚转 + 水平抖动）。
        /// 机械撞击感：每次开火有 ±1.8° 随机滚转 + ±0.6° 水平抖动，不是纯上下抖。
        /// </summary>
        public void TriggerFireRecoil(float recoilStrength)
        {
            if (recoilStrength <= 0f) return;

            // 1) 枪身后坐位移：直接用 _maxRecoilBackward
            float back = Mathf.Min(_maxRecoilBackward, recoilStrength * _maxRecoilBackward * 3f);
            _recoilOffsetPos.z -= back;

            // 2) 枪口上抬：直接用 _maxRecoilPitch
            float pitch = Mathf.Min(_maxRecoilPitch, recoilStrength * _maxRecoilPitch * 3f);
            _recoilOffsetRot.x -= pitch;

            // 3) ★ 开火随机微幅滚转（±1.8°）—— 机械撞击感
            float roll = Random.Range(-1f, 1f) * _maxRecoilRoll * recoilStrength * 3f;
            _recoilOffsetRot.z += roll;

            // 4) ★ 开火轻微水平随机抖动（±0.6°）—— 每发子弹都有细微差异
            float yawJitter = Random.Range(-1f, 1f) * _maxRecoilYawJitter * recoilStrength * 3f;
            _recoilOffsetRot.y += yawJitter;

            // 5) 镜头上抬：极轻微
            float camKick = Mathf.Min(_maxCameraPitchKick, recoilStrength * _maxCameraPitchKick * 3f);
            _cameraPitchKick += camKick;
            if (_cameraPitchKick > _maxCameraPitchKick) _cameraPitchKick = _maxCameraPitchKick;

            // 6) 连发积累
            _continuousRecoil = Mathf.Min(1f, _continuousRecoil + recoilStrength * 2f);
        }

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            CacheReferences();
            if (_weaponHolder != null)
            {
                _baseLocalPos = _weaponHolder.localPosition;
                _baseLocalRot = _weaponHolder.localRotation;
            }
            _wasGrounded = IsPlayerGrounded();
        }

        private void LateUpdate()
        {
            if (_weaponHolder == null || _mainCamera == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateSpring(dt);
            UpdateCameraRecoilReturn(dt);
            UpdateSway(dt);
            UpdateWalkBob(dt);
            UpdateCrosshairSpread(dt);

            // 冲刺持枪姿态权重（开火或松开 Shift 会因 IsSprinting 变 false 自动回正）
            bool isSprinting = _playerController != null && _playerController.IsSprinting;
            float tW = 1f - Mathf.Exp(-SprintPoseLerpSpeed * dt);
            _sprintPoseWeight = Mathf.Lerp(_sprintPoseWeight, isSprinting ? 1f : 0f, tW);

            // 合成最终 localPosition / localRotation
            Vector3 finalPos = _baseLocalPos + _recoilOffsetPos;
            Quaternion bobRot = Quaternion.Euler(_recoilOffsetRot + new Vector3(_currentSway.y, _currentSway.x, _currentSway.x * 0.5f));
            Quaternion finalRot = _baseLocalRot;

            if (_sprintPoseWeight > 0.001f)
            {
                finalPos.x += SprintPosOffsetX * _sprintPoseWeight;
                finalPos.y += SprintPosOffsetY * _sprintPoseWeight;
                finalPos.z += SprintPosOffsetZ * _sprintPoseWeight;
                finalRot *= Quaternion.Euler(
                    SprintRotPitch * _sprintPoseWeight,
                    SprintRotYaw * _sprintPoseWeight,
                    SprintRotRoll * _sprintPoseWeight);
            }
            finalRot *= bobRot;

            _weaponHolder.localPosition = finalPos;
            _weaponHolder.localRotation = finalRot;
        }

        #endregion

        #region 内部实现

        private void CacheReferences()
        {
            // 找 Player 根
            if (_playerController == null)
            {
                _playerController = GetComponentInParent<FirstPersonPlayerController>();
            }

            // 相机（兼容 "Main Camera" / "MainCamera" / Camera.main）
            if (_mainCamera == null)
            {
                if (_playerController != null)
                {
                    Transform cam = _playerController.transform.Find("Main Camera");
                    if (cam == null) cam = _playerController.transform.Find("MainCamera");
                    if (cam != null) _mainCamera = cam.GetComponent<Camera>();
                }
                if (_mainCamera == null) _mainCamera = Camera.main;
            }

            // WeaponHolder：优先自身，再相机下，再根下
            if (_weaponHolder == null)
            {
                _weaponHolder = transform;
                if (_weaponHolder.name != "WeaponHolder" && _mainCamera != null)
                {
                    Transform wh = _mainCamera.transform.Find("WeaponHolder");
                    if (wh != null) _weaponHolder = wh;
                }
                if (_weaponHolder == transform && _playerController != null)
                {
                    Transform wh = _playerController.transform.Find("WeaponHolder");
                    if (wh != null) _weaponHolder = wh;
                }
            }
        }

        private bool IsPlayerGrounded()
        {
            return _playerController != null && _playerController.IsGrounded;
        }

        private void UpdateSpring(float dt)
        {
            // 经典二阶弹簧：accel = -stiffness*x - damping*v
            float k = _springStiffness;
            float c = _springDamping;

            // Position spring
            Vector3 pAccel = -k * _recoilOffsetPos - c * _springPosVel;
            _springPosVel += pAccel * dt;
            _recoilOffsetPos += _springPosVel * dt;

            // Rotation spring（欧拉角，用 Vector3 近似小角度）
            Vector3 rAccel = -k * _recoilOffsetRot - c * _springRotVel;
            _springRotVel += rAccel * dt;
            _recoilOffsetRot += _springRotVel * dt;

            // 归零截断，避免永远趋近
            if (_recoilOffsetPos.sqrMagnitude < 0.00001f && _springPosVel.sqrMagnitude < 0.0001f)
            {
                _recoilOffsetPos = Vector3.zero;
                _springPosVel = Vector3.zero;
            }
            if (_recoilOffsetRot.sqrMagnitude < 0.001f && _springRotVel.sqrMagnitude < 0.01f)
            {
                _recoilOffsetRot = Vector3.zero;
                _springRotVel = Vector3.zero;
            }
        }

        private void UpdateCameraRecoilReturn(float dt)
        {
            // 1) Kick 自动衰减趋近 0（停火后自动回正）
            if (_cameraPitchKick > _cameraPitchThreshold)
            {
                _cameraPitchKick = Mathf.Max(0f, _cameraPitchKick - _cameraRecoilReturnSpeed * dt);
            }
            else
            {
                _cameraPitchKick = 0f;
            }

            // 2) 不再读写 camera.localRotation —— 统一交给 FirstPersonPlayerController.LateUpdate
            //    WeaponRecoilMotion 只负责衰减 kick 值并通过 SetRecoilKick 写入 PlayerController
            if (_playerController != null)
            {
                _playerController.SetRecoilKick(_cameraPitchKick);
            }
        }

        private void UpdateSway(float dt)
        {
            // 本帧 mouse delta
            float mx = Input.GetAxisRaw("Mouse X");
            float my = Input.GetAxisRaw("Mouse Y");

            float mxDelta = mx - _lastMouseX;
            float myDelta = my - _lastMouseY;
            _lastMouseX = mx;
            _lastMouseY = my;

            // 目标 Sway（与鼠标运动幅度成正比，有符号）
            _targetSway.x = Mathf.Clamp(-mxDelta * _swayAmount, -1f, 1f);
            _targetSway.y = Mathf.Clamp(myDelta * _swayAmount, -1f, 1f);

            // 平滑过渡到目标
            float t = 1f - Mathf.Exp(-_swaySmooth * dt);
            _currentSway = Vector2.Lerp(_currentSway, _targetSway, t);
        }

        private void UpdateWalkBob(float dt)
        {
            bool grounded = IsPlayerGrounded();

            // ★ 落地瞬间触发下沉（量化：读 PlayerController.PeakFallSpeed 越大下沉越重）
            if (grounded && !_wasGrounded)
            {
                float peak = _playerController != null ? _playerController.PeakFallSpeed : 5f;
                // 枪身下沉缩放：落速 3m/s → 0.045m，落速 15m/s → 0.18m（clamp 0.045~0.22m）
                float sinkScale = Mathf.Clamp01(Mathf.InverseLerp(3f, 15f, peak));
                _landSinkOffset = Mathf.Lerp(_landSinkAmount, _landSinkAmount * 4.5f, sinkScale);
                _landSinkTimer = _landSinkDuration;

                // ★ 相机 Y 轴瞬时下沉（同样量化：0.06~0.14m）
                _landCamSinkOffset = Mathf.Lerp(0.06f, 0.14f, sinkScale);
                _landCamSinkTimer = _landCamSinkDuration;
            }
            _wasGrounded = grounded;

            // 落地缓冲回弹（枪身）
            if (_landSinkTimer > 0f)
            {
                _landSinkTimer -= dt;
                if (_landSinkTimer <= 0f) _landSinkOffset = 0f;
                else _landSinkOffset = _landSinkOffset * (_landSinkTimer / _landSinkDuration);
            }

            // ★ 相机 Y 轴下沉：WeaponRecoilMotion 只负责计算 _landCamSinkOffset（量化 + 衰减），
            // 不再直接写 localPosition.y（会和 FirstPersonPlayerController.UpdateCrouch 互相覆写）。
            // 统一由 PlayerController 叠到 targetCamY 里写入相机 Y。
            if (_landCamSinkTimer > 0f)
            {
                _landCamSinkTimer -= dt;
                if (_landCamSinkTimer <= 0f) _landCamSinkOffset = 0f;
                else _landCamSinkOffset = _landCamSinkOffset * (_landCamSinkTimer / _landCamSinkDuration);

                // ★ 只调用 PlayerController 的 SetLandingCamSink（它会在 UpdateCrouch 内统一写入相机 Y）
                if (_playerController != null)
                {
                    _playerController.SetLandingCamSink(_landCamSinkOffset);
                }
            }

            // 走路晃动 + Strafe Tilt：只有落地时才做
            if (grounded && _playerController != null)
            {
                // 用输入轴判断移动（避免外力飞出去也算走路）
                float h = Input.GetAxisRaw("Horizontal");
                float v = Input.GetAxisRaw("Vertical");
                float moveMag = Mathf.Sqrt(h * h + v * v);

                if (moveMag > 0.01f)
                {
                    float bobMul = (_playerController != null && _playerController.IsSprinting) ? SprintBobMul : 1f;
                    _bobTime += dt * _bobSpeed * moveMag * bobMul;
                }
                else
                {
                    _bobTime = Mathf.Lerp(_bobTime, Mathf.Round(_bobTime / (Mathf.PI * 2f)) * (Mathf.PI * 2f), dt * 4f);
                }

                // 8 字形：sin(t) 水平，cos(2t) 垂直
                float bobX = Mathf.Sin(_bobTime) * _bobAmount;
                float bobY = Mathf.Cos(_bobTime * 2f) * _bobAmount * 0.5f - _landSinkOffset;
                float bobPitch = Mathf.Sin(_bobTime) * _bobPitchAmount;
                float bobRoll = Mathf.Cos(_bobTime) * _bobRollAmount;

                // ★ Strafe Tilt：A/D 横移时相机 Z 轴平滑倾斜 ±1.2°，松手自动回正
                // 左横移（h < 0）→ 相机 Z 轴负向倾斜（-1.2°），右横移反之
                float targetTilt = -h * _strafeTiltAmount;  // 左移 → 负向 tilt（相机往左歪）
                float tiltLerp = 1f - Mathf.Exp(-10f * dt);
                _strafeTilt = Mathf.Lerp(_strafeTilt, targetTilt, tiltLerp);

                // 叠加到 recoil offset
                _recoilOffsetPos.x += bobX * dt * 30f;
                _recoilOffsetPos.y += bobY * dt * 30f;
                _recoilOffsetRot.x += bobPitch * dt * 30f;
                _recoilOffsetRot.z += (bobRoll + _strafeTilt) * dt * 30f;
            }
            else
            {
                // 在空中把 walk bob + strafe tilt 归零
                _recoilOffsetPos.x = Mathf.Lerp(_recoilOffsetPos.x, 0f, dt * 8f);
                _recoilOffsetPos.y = Mathf.Lerp(_recoilOffsetPos.y, 0f, dt * 8f);
                _strafeTilt = Mathf.Lerp(_strafeTilt, 0f, dt * 8f);
            }
        }

        private void UpdateCrosshairSpread(float dt)
        {
            // 移动速度分量
            float moveSpeed = 0f;
            if (_playerController != null && _playerController.IsGrounded)
            {
                Vector3 vel = _playerController.ExternalVelocity;
                moveSpeed = Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);
                // 加上玩家输入速度（粗略）
                float h = Input.GetAxisRaw("Horizontal");
                float v = Input.GetAxisRaw("Vertical");
                float inputMag = Mathf.Sqrt(h * h + v * v);
                moveSpeed += inputMag * 6f; // 假设默认移速 6
            }
            float moveSpread = Mathf.Clamp01(moveSpeed / _maxMoveSpeedForSpread);

            // 连发分量衰减
            _continuousRecoil = Mathf.Max(0f, _continuousRecoil - _continuousRecoilDecay * dt);
            float fireSpread = Mathf.Clamp01(_continuousRecoil) * _maxContinuousRecoilSpread;

            CurrentCrosshairSpread = Mathf.Clamp01(moveSpread * 0.5f + fireSpread);
        }

        #endregion
    }
}
