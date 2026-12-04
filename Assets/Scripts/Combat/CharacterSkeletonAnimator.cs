using UnityEngine;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 零 GC 程序化骨骼动作驱动（无 SkinnedMeshRenderer 角色 HasRig=false 静默跳过）。
    /// - Awake/BindRig 一次性缓存所有骨骼 Transform + Rest Pose localRotation；
    /// - Update/LateUpdate 严禁 Find、new、LINQ、字符串操作，全用 Mathf.SmoothDamp / Quaternion.Slerp；
    /// - 上下半身分离驱动：下半身 Run/Jump/Dive，上半身 Idle/FireRecoil/HitReact；
    /// - 可选飘动骨（Tail/Ear/Hair）做二阶阻尼摆动；
    /// - 静态入口 TriggerXXX() 由 SimpleAvatarCharacter 转发调用。
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public class CharacterSkeletonAnimator : MonoBehaviour
    {
        // ========= 骨骼命名约定（glTF 资产需按此导出） =========
        // 躯干：Hips, Spine, Chest, Neck, Head
        // 左臂：UpperArm_L, LowerArm_L, Hand_L
        // 右臂：UpperArm_R, LowerArm_R, Hand_R
        // 左腿：UpperLeg_L, LowerLeg_L, Foot_L
        // 右腿：UpperLeg_R, LowerLeg_R, Foot_R
        // 可选飘动：Tail, Ear_L, Ear_R, Hair_L, Hair_R

        #region 骨骼 Transform + Rest Pose 缓存（Awake/BindRig 一次性填充）

        public bool HasRig { get; private set; }

        private Transform _hips, _spine, _chest, _neck, _head;
        private Transform _upperArmL, _lowerArmL, _handL;
        private Transform _upperArmR, _lowerArmR, _handR;
        private Transform _upperLegL, _lowerLegL, _footL;
        private Transform _upperLegR, _lowerLegR, _footR;

        // Rest Pose local rotation
        private Quaternion _rHips, _rSpine, _rChest, _rNeck, _rHead;
        private Quaternion _rUpperArmL, _rLowerArmL, _rHandL;
        private Quaternion _rUpperArmR, _rLowerArmR, _rHandR;
        private Quaternion _rUpperLegL, _rLowerLegL, _rFootL;
        private Quaternion _rUpperLegR, _rLowerLegR, _rFootR;

        // 可选飘动骨（存在即驱动，不存在静默跳过）
        private Transform _tail, _earL, _earR, _hairL, _hairR;
        private Quaternion _rTail, _rEarL, _rEarR, _rHairL, _rHairR;

        #endregion

        #region Locomotion 输入（由 AvatarCombatMotor 每帧调用 SetLocomotionState）

        private float _normalizedSpeed;   // 0 = 站立, 1 = 全速跑
        private bool _isGrounded = true;
        private float _verticalVelocity;  // >0 上升, <0 下落
        private float _forwardDot = 1f;   // 角色 forward 与世界 forward 对齐（用于跑动方向）

        /// <summary>每帧外部（AvatarCombatMotor）调此更新。</summary>
        public void SetLocomotionState(float normalizedSpeed, bool isGrounded, float verticalVelocity)
        {
            _normalizedSpeed = Mathf.Clamp01(normalizedSpeed);
            _isGrounded = isGrounded;
            _verticalVelocity = verticalVelocity;
        }

        #endregion

        #region 触发式状态（由 SimpleAvatarCharacter 转发）

        // 开火后坐力（上半身瞬时叠加）
        private float _fireRecoilTimer;   // 剩余时间（秒）
        private const float FireRecoilDur = 0.18f;
        private bool _fireRecoilActive => _fireRecoilTimer > 0f;

        /// <summary>开火瞬间触发（0.18s 后自动衰减归零）。</summary>
        public void TriggerFireRecoil() { _fireRecoilTimer = FireRecoilDur; }

        // 受击反应（上半身后仰 + 头部甩动）
        private float _hitReactTimer;
        private const float HitReactDur = 0.30f;
        private bool _hitReactActive => _hitReactTimer > 0f;
        // ★ 一次受击只随机一次方向（不在 LateUpdate 里每帧调 Random.value）
        private float _hitDirSign;

        /// <summary>受击瞬间触发（_hitDirSign 一次随机，全 Duration 内统一用）。</summary>
        public void TriggerHitReact()
        {
            _hitReactTimer = HitReactDur;
            _hitDirSign = Random.value > 0.5f ? 1f : -1f;
        }

        // 飞扑超人姿态（全身前倾水平，0.45s 后平滑回正）
        private float _diveTimer;
        private const float DiveDur = 0.45f;
        private bool _diveActive => _diveTimer > 0f;

        /// <summary>飞扑触发。</summary>
        public void TriggerDive() { _diveTimer = DiveDur; }

        // 掉出场地 / 快速下坠 → 四肢乱蹬
        private bool _fallPanic;

        public bool FallPanic
        {
            set { _fallPanic = value; }
        }

        // Victory / 结算展示
        private bool _victoryActive;

        public void SetVictoryPose(bool active) { _victoryActive = active; }

        // 大厅切换角色 SelectPop（0.6s 小跳开心摆手）
        private float _selectPopTimer;
        private const float SelectPopDur = 0.60f;
        private bool _selectPopActive => _selectPopTimer > 0f;

        /// <summary>大厅切换角色瞬间触发。</summary>
        public void TriggerSelectPop() { _selectPopTimer = SelectPopDur; }

        #endregion

        #region 内部状态（零 GC 全部用 float 跟踪）

        private float _animTime;            // 全局动作时间（用于 Run 周期呼吸等）
        private float _idleBreathTime;      // Idle 呼吸时间
        private float _idleHeadSwayPhase;   // 头部微晃相位
        private float _nextIdleTrickTime;   // 下次待机小动作时间（0 表示未初始化）
        private float _runPhase;            // Run 腿部摆动相位（0~1）

        // 平滑阻尼速度缓存（每个骨骼各有一个）
        private Vector3 _velHips, _velSpine, _velChest, _velNeck, _velHead;
        private Vector3 _velUAL, _velLAL, _velHandL;
        private Vector3 _velUAR, _velLAR, _velHandR;
        private Vector3 _velULL, _velLLL, _velFootL;
        private Vector3 _velULR, _velLLR, _velFootR;
        private Vector3 _velTail, _velEarL, _velEarR, _velHairL, _velHairR;

        private float _lastHorizontalVel;   // 检测加速度跳变触发 Run 相位重置

        #endregion

        #region Rig 绑定（Awake 或外部显式调用）

        public void Awake()
        {
            // 如果父节点层级里已有骨骼结构（SkinnedMeshRenderer 的 bones 都在它下面），
            // 尝试按名字找到所有标准骨骼。
            TryAutoBindFromHierarchy();
        }

        /// <summary>显式绑定（由 GlbCharacterModelLoader.InstantiateCharacter 调用）。</summary>
        public void BindRig(Transform[] allBones)
        {
            if (allBones == null || allBones.Length == 0) return;
            _hips = FindByName(allBones, "Hips") ?? FindByName(allBones, "hips");
            _spine = FindByName(allBones, "Spine") ?? FindByName(allBones, "spine");
            _chest = FindByName(allBones, "Chest") ?? FindByName(allBones, "chest");
            _neck  = FindByName(allBones, "Neck")  ?? FindByName(allBones, "neck");
            _head  = FindByName(allBones, "Head")  ?? FindByName(allBones, "head");

            _upperArmL = FindByName(allBones, "UpperArm_L") ?? FindByName(allBones, "UpperArmL") ?? FindByName(allBones, "upperArm_L");
            _lowerArmL = FindByName(allBones, "LowerArm_L") ?? FindByName(allBones, "LowerArmL");
            _handL     = FindByName(allBones, "Hand_L")     ?? FindByName(allBones, "HandL");
            _upperArmR = FindByName(allBones, "UpperArm_R") ?? FindByName(allBones, "UpperArmR") ?? FindByName(allBones, "upperArm_R");
            _lowerArmR = FindByName(allBones, "LowerArm_R") ?? FindByName(allBones, "LowerArmR");
            _handR     = FindByName(allBones, "Hand_R")     ?? FindByName(allBones, "HandR");

            _upperLegL = FindByName(allBones, "UpperLeg_L") ?? FindByName(allBones, "UpperLegL");
            _lowerLegL = FindByName(allBones, "LowerLeg_L") ?? FindByName(allBones, "LowerLegL");
            _footL     = FindByName(allBones, "Foot_L")     ?? FindByName(allBones, "FootL");
            _upperLegR = FindByName(allBones, "UpperLeg_R") ?? FindByName(allBones, "UpperLegR");
            _lowerLegR = FindByName(allBones, "LowerLeg_R") ?? FindByName(allBones, "LowerLegR");
            _footR     = FindByName(allBones, "Foot_R")     ?? FindByName(allBones, "FootR");

            _tail  = FindByName(allBones, "Tail")  ?? FindByName(allBones, "tail");
            _earL  = FindByName(allBones, "Ear_L") ?? FindByName(allBones, "EarL");
            _earR  = FindByName(allBones, "Ear_R") ?? FindByName(allBones, "EarR");
            _hairL = FindByName(allBones, "Hair_L") ?? FindByName(allBones, "HairL");
            _hairR = FindByName(allBones, "Hair_R") ?? FindByName(allBones, "HairR");

            CaptureRestPose();
            HasRig = _hips != null;
        }

        private void TryAutoBindFromHierarchy()
        {
            var all = GetComponentsInChildren<Transform>();
            BindRig(all);
        }

        private static Transform FindByName(Transform[] arr, string name)
        {
            if (arr == null || string.IsNullOrEmpty(name)) return null;
            for (int i = 0; i < arr.Length; i++)
                if (arr[i] != null && arr[i].name == name) return arr[i];
            return null;
        }

        private void CaptureRestPose()
        {
            _rHips = CaptureRest(_hips);
            _rSpine = CaptureRest(_spine);
            _rChest = CaptureRest(_chest);
            _rNeck  = CaptureRest(_neck);
            _rHead  = CaptureRest(_head);
            _rUpperArmL = CaptureRest(_upperArmL);
            _rLowerArmL = CaptureRest(_lowerArmL);
            _rHandL = CaptureRest(_handL);
            _rUpperArmR = CaptureRest(_upperArmR);
            _rLowerArmR = CaptureRest(_lowerArmR);
            _rHandR = CaptureRest(_handR);
            _rUpperLegL = CaptureRest(_upperLegL);
            _rLowerLegL = CaptureRest(_lowerLegL);
            _rFootL = CaptureRest(_footL);
            _rUpperLegR = CaptureRest(_upperLegR);
            _rLowerLegR = CaptureRest(_lowerLegR);
            _rFootR = CaptureRest(_footR);
            _rTail  = CaptureRest(_tail);
            _rEarL  = CaptureRest(_earL);
            _rEarR  = CaptureRest(_earR);
            _rHairL = CaptureRest(_hairL);
            _rHairR = CaptureRest(_hairR);
        }

        private static Quaternion CaptureRest(Transform t) => t != null ? t.localRotation : Quaternion.identity;

        #endregion

        #region LateUpdate 驱动（零 GC 核心循环）

        private void LateUpdate()
        {
            if (!HasRig) return;  // 无骨骼（无蒙皮 GLB）静默跳过

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _animTime += dt;

            // 衰减触发式定时器（每次 LateUpdate 先衰减，后面用到 timer Active 时自然是新状态）
            if (_fireRecoilTimer > 0f) _fireRecoilTimer = Mathf.Max(0f, _fireRecoilTimer - dt);
            if (_hitReactTimer > 0f)   _hitReactTimer   = Mathf.Max(0f, _hitReactTimer - dt);
            if (_diveTimer > 0f)       _diveTimer       = Mathf.Max(0f, _diveTimer - dt);
            if (_selectPopTimer > 0f)  _selectPopTimer  = Mathf.Max(0f, _selectPopTimer - dt);

            // Run 相位推进（速度决定频率）
            _runPhase += dt * (2.5f + _normalizedSpeed * 3.5f);
            float runSin = Mathf.Sin(_runPhase * Mathf.PI * 2f);
            float runCos = Mathf.Cos(_runPhase * Mathf.PI * 2f);

            // ========== 1. Hips：Idle 呼吸 + Run 上下微弹 ==========
            float hipsBreath = Mathf.Sin(_animTime * 1.6f) * 1.2f;
            float hipsRun = _isGrounded ? runSin * _normalizedSpeed * 4.0f : 0f;
            Vector3 eulerHips = new Vector3(hipsBreath * 0.15f, 0f, hipsRun * 0.1f);
            eulerHips = ApplyFireRecoilUpper(eulerHips);
            eulerHips = ApplyHitReactUpper(eulerHips);
            ApplyDiveWhole(ref eulerHips);
            ApplyQuatEuler(_hips, _rHips, eulerHips, ref _velHips, dt, 14f);

            // ========== 2. Spine + Chest：Idle 呼吸 + Run 前倾 ==========
            float chestBreath = Mathf.Sin(_animTime * 1.6f + 1.2f) * 1.8f;
            float chestForwardTilt = -_normalizedSpeed * 5.5f;
            Vector3 eulerSpine = new Vector3(chestForwardTilt + chestBreath * 0.1f, 0f, -runSin * _normalizedSpeed * 2.5f);
            eulerSpine = ApplyFireRecoilUpper(eulerSpine);
            eulerSpine = ApplyHitReactUpper(eulerSpine);
            ApplyDiveWhole(ref eulerSpine);
            ApplyQuatEuler(_spine, _rSpine, eulerSpine, ref _velSpine, dt, 14f);

            Vector3 eulerChest = new Vector3(chestBreath * 0.35f, 0f, -runSin * _normalizedSpeed * 1.2f);
            eulerChest.x += chestForwardTilt * 0.4f;
            eulerChest = ApplyFireRecoilUpper(eulerChest);
            eulerChest = ApplyHitReactUpper(eulerChest);
            ApplyDiveWhole(ref eulerChest);
            ApplyQuatEuler(_chest, _rChest, eulerChest, ref _velChest, dt, 14f);

            // ========== 3. Neck + Head：Idle 微晃 + Hit 反应 ==========
            if (_head != null || _neck != null)
            {
                // Head 微晃（每 4~6s 触发一次小歪头 trick，避免机械重复）
                if (_nextIdleTrickTime <= 0f)
                {
                    _nextIdleTrickTime = _animTime + Random.Range(4f, 6f);
                }
                float headTrickPitch = 0f, headTrickYaw = 0f, headTrickRoll = 0f;
                if (_animTime > _nextIdleTrickTime - 1.0f && _victoryActive)
                {
                    // Victory 举手摇摆时头部也跟着晃
                    headTrickYaw = Mathf.Sin(_animTime * 3f) * 10f;
                    headTrickRoll = Mathf.Sin(_animTime * 1.5f) * 4f;
                }
                else if (_animTime > _nextIdleTrickTime - 0.5f && _animTime < _nextIdleTrickTime)
                {
                    headTrickRoll = Random.value < 0.5f ? -6f : 6f;
                    headTrickYaw = Random.Range(-4f, 4f);
                }

                float breathPhase = Mathf.Sin(_animTime * 0.9f) * 2.0f;
                Vector3 neckEuler = new Vector3(breathPhase * 0.05f, Mathf.Sin(_animTime * 0.4f) * 2.0f + headTrickYaw * 0.5f, headTrickRoll * 0.5f);
                neckEuler = ApplyHitReactUpper(neckEuler);
                ApplyQuatEuler(_neck, _rNeck, neckEuler, ref _velNeck, dt, 16f);

                Vector3 headEuler = new Vector3(Mathf.Sin(_animTime * 0.6f) * 1.2f + headTrickPitch,
                                                 Mathf.Sin(_animTime * 0.4f) * 2.0f + headTrickYaw,
                                                 headTrickRoll);
                headEuler = ApplyHitReactHead(headEuler);
                ApplyQuatEuler(_head, _rHead, headEuler, ref _velHead, dt, 18f);
            }

            // ========== 4. 上半身手臂：Run 摆臂 + Fire 举枪 + Dive 前伸 ==========
            DriveArm(_upperArmR, _lowerArmR, _handR, _rUpperArmR, _rLowerArmR, _rHandR,
                ref _velUAR, ref _velLAR, ref _velHandR, dt, runSin, runCos, isRight: true);
            DriveArm(_upperArmL, _lowerArmL, _handL, _rUpperArmL, _rLowerArmL, _rHandL,
                ref _velUAL, ref _velLAL, ref _velHandL, dt, -runSin, -runCos, isRight: false);

            // ========== 5. 下半身腿：Run 交替摆腿 + Jump 蜷曲 + FallPanic 乱蹬 ==========
            DriveLeg(_upperLegR, _lowerLegR, _footR, _rUpperLegR, _rLowerLegR, _rFootR,
                ref _velULR, ref _velLLR, ref _velFootR, dt, runSin, _isGrounded, _verticalVelocity);
            DriveLeg(_upperLegL, _lowerLegL, _footL, _rUpperLegL, _rLowerLegL, _rFootL,
                ref _velULL, ref _velLLL, ref _velFootL, dt, -runSin, _isGrounded, _verticalVelocity);

            // ========== 6. 飘动骨二阶阻尼摆动（Tail/Ear/Hair） ==========
            DriveSway(_tail, _rTail, ref _velTail, dt, strength: 8f);
            DriveSway(_earL, _rEarL, ref _velEarL, dt, strength: 6f);
            DriveSway(_earR, _rEarR, ref _velEarR, dt, strength: 6f);
            DriveSway(_hairL, _rHairL, ref _velHairL, dt, strength: 7f);
            DriveSway(_hairR, _rHairR, ref _velHairR, dt, strength: 7f);

            // ========== 7. SelectPop 大厅切换小跳（一次性 0.6s） ==========
            if (_selectPopActive && _hips != null)
            {
                float t = 1f - _selectPopTimer / SelectPopDur;
                float jumpY = Mathf.Sin(t * Mathf.PI) * 12f;  // 抛物线小跳
                _hips.localRotation = _rHips * Quaternion.Euler(-3f + jumpY * 0.15f, 0f, 0f);
                // 加个开心摆手
                if (_handL != null) _handL.localRotation = _rHandL * Quaternion.Euler(-30f - Mathf.Sin(t * 6f) * 15f, 0f, 0f);
                if (_handR != null) _handR.localRotation = _rHandR * Quaternion.Euler(-30f + Mathf.Sin(t * 6f) * 15f, 0f, 0f);
            }
        }

        #endregion

        #region 骨骼驱动辅助方法

        private void DriveArm(Transform upperArm, Transform lowerArm, Transform hand,
                              Quaternion rUA, Quaternion rLA, Quaternion rHand,
                              ref Vector3 velUA, ref Vector3 velLA, ref Vector3 velHand,
                              float dt, float runSin, float runCos, bool isRight)
        {
            // Run 摆臂
            float runUpperAngle = runSin * _normalizedSpeed * (isRight ? -35f : 35f);
            float runLowerAngle = Mathf.Abs(runSin) * _normalizedSpeed * (isRight ? 10f : 10f);

            // Fire Recoil：举枪 + 后坐力后仰（右肩）
            float fireAngleX = 0f, fireAngleY = 0f;
            if (_fireRecoilActive)
            {
                float t = _fireRecoilTimer / FireRecoilDur;
                float snap = t * (1f - t) * 4f;  // 钟形脉冲
                if (isRight)
                {
                    fireAngleX = 20f + snap * 10f;  // 举枪前伸
                    fireAngleY = -5f - snap * 8f;   // 后坐力后仰
                }
                else
                {
                    fireAngleX = 18f;
                    fireAngleY = 3f;
                }
            }

            // Dive：手臂前伸（超人扑）
            if (_diveActive)
            {
                if (isRight) fireAngleX = 70f; else fireAngleX = 65f;
            }

            // Jump Air：双手张开上举
            if (!_isGrounded && _verticalVelocity > 2f && !_diveActive && !_fireRecoilActive)
            {
                if (isRight) fireAngleX = -60f; else fireAngleX = -55f;
            }

            // Fall Panic：四肢乱蹬
            float panicAngle = 0f;
            if (_fallPanic && !_isGrounded)
            {
                panicAngle = Mathf.Sin(_animTime * 16f + (isRight ? 0f : Mathf.PI)) * 35f;
                fireAngleX = panicAngle * (isRight ? 1f : 1f);
            }

            // ★ Victory：双臂上举 + Sin(animTime*6f) 左右欢快摇摆
            if (_victoryActive && !_fireRecoilActive && !_diveActive)
            {
                float swing = Mathf.Sin(_animTime * 6f) * 25f;  // 左右摇摆 ±25°
                fireAngleX = -70f;  // 向后上举
                fireAngleY = swing * (isRight ? 1f : 0.7f);
            }

            // Idle 呼吸微摆
            float idleBreathAngle = Mathf.Sin(_animTime * 1.2f + (isRight ? 0f : 0.6f)) * 2.0f;

            float uaX = runUpperAngle + fireAngleX + panicAngle;
            float uaY = fireAngleY + idleBreathAngle;

            ApplyQuatEuler(upperArm, rUA, new Vector3(uaX, uaY, 0f), ref velUA, dt, 18f);

            // LowerArm：Run 时的微弯 + Fire/Dive 保持伸直 + Idle 自然下垂 + FallPanic 乱弯
            float laX = runLowerAngle + fireAngleX * 0.15f + idleBreathAngle * 0.5f;
            if (_fireRecoilActive || _diveActive || (!_isGrounded && _verticalVelocity > 2f)) laX = 5f;
            if (_fallPanic) laX = Mathf.Sin(_animTime * 16f + (isRight ? 0f : Mathf.PI)) * 25f;
            ApplyQuatEuler(lowerArm, rLA, new Vector3(laX, 0f, 0f), ref velLA, dt, 18f);

            ApplyQuatEuler(hand, rHand, new Vector3(0f, 0f, 0f), ref velHand, dt, 20f);
        }

        private void DriveLeg(Transform upperLeg, Transform lowerLeg, Transform foot,
                              Quaternion rUL, Quaternion rLL, Quaternion rFoot,
                              ref Vector3 velUL, ref Vector3 velLL, ref Vector3 velFoot,
                              float dt, float runSin, bool grounded, float vertVel)
        {
            // Run：UpperLeg 前后交替摆（sin 直接驱动）
            float ulAngle = runSin * _normalizedSpeed * 40f;
            // LowerLeg：只有当前腿在后面时才弯曲（sin < 0 时）
            float llAngle = 0f;
            if (_normalizedSpeed > 0.1f)
            {
                llAngle = Mathf.Max(0f, -runSin) * _normalizedSpeed * 60f;
            }

            // JumpAir：双腿微曲蹬（在空中但不是掉下去）
            if (!grounded && vertVel > 0f && !_fallPanic)
            {
                ulAngle = Mathf.Lerp(ulAngle, 15f, 0.5f);
                llAngle = Mathf.Lerp(llAngle, 45f, 0.5f);
            }
            // FallPanic：四肢乱蹬
            if (_fallPanic && !grounded)
            {
                ulAngle = Mathf.Sin(_animTime * 14f + runSin) * 40f;
                llAngle = Mathf.Abs(Mathf.Sin(_animTime * 14f + runSin)) * 50f;
            }
            // Dive：腿也跟着前倾
            if (_diveActive)
            {
                ulAngle = 6f;  // 微屈，身体前倾的自然腿姿态
                llAngle = 0f;
            }

            ApplyQuatEuler(upperLeg, rUL, new Vector3(ulAngle, 0f, 0f), ref velUL, dt, 16f);
            ApplyQuatEuler(lowerLeg, rLL, new Vector3(llAngle, 0f, 0f), ref velLL, dt, 16f);

            // Foot：跑酷/跳跃时脚踝补偿，确保脚底对齐地面
            float footAngle = grounded ? Mathf.Sin(runSin) * _normalizedSpeed * 3f : 0f;
            if (_diveActive) footAngle = -10f;
            ApplyQuatEuler(foot, rFoot, new Vector3(footAngle, 0f, 0f), ref velFoot, dt, 20f);
        }

        /// <summary>
        /// 飘动骨二阶阻尼摆动（Tail/Ear/Hair 等）——用角色移速 + 周期 sin 计算平滑目标角，Clamp ±25° 防发散。
        /// </summary>
        private void DriveSway(Transform bone, Quaternion rBone, ref Vector3 vel, float dt, float strength)
        {
            if (bone == null) return;
            // ★ 目标角：基于角色移速 + 动画时间 sin 周期摆动（确定性，零 Random）
            float runSin = Mathf.Sin(_animTime * 4.5f);
            float targetX = -_normalizedSpeed * strength * 1.2f + runSin * strength * 0.5f;
            float targetZ = Mathf.Sin(_animTime * 3.2f) * strength * 0.8f;
            Vector3 targetDelta = new Vector3(targetX, 0f, targetZ);
            // ★ Clamp 在 [-25°, 25°] 防发散
            targetDelta.x = Mathf.Clamp(targetDelta.x, -25f, 25f);
            targetDelta.z = Mathf.Clamp(targetDelta.z, -25f, 25f);
            ApplyQuatEuler(bone, rBone, targetDelta, ref vel, dt, 8f);
        }

        #endregion

        #region Euler 混合辅助（触发式效果叠加）

        private Vector3 ApplyFireRecoilUpper(Vector3 euler)
        {
            if (!_fireRecoilActive) return euler;
            float t = _fireRecoilTimer / FireRecoilDur;
            float snap = t * (1f - t) * 6f;  // 钟形脉冲
            euler.x -= 6f + snap * 8f;       // 上半身后坐力后仰
            euler.y -= 2f + snap * 3f;
            return euler;
        }

        private Vector3 ApplyHitReactUpper(Vector3 euler)
        {
            if (!_hitReactActive) return euler;
            float t = _hitReactTimer / HitReactDur;
            float snap = t * (1f - t) * 5f;
            euler.x -= 4f + snap * 10f;      // 躯干后仰
            // ★ 统一用 _hitDirSign（一次受击只随机一次方向）
            euler.y += _hitDirSign * 2f * snap;
            euler.z -= 3f * snap;
            return euler;
        }

        private Vector3 ApplyHitReactHead(Vector3 euler)
        {
            if (!_hitReactActive) return euler;
            float t = _hitReactTimer / HitReactDur;
            float snap = t * (1f - t) * 6f;
            // ★ 统一用 _hitDirSign（一次受击只随机一次方向）
            euler.y += _hitDirSign * (6f + snap * 8f);
            euler.z += _hitDirSign * (4f + snap * 6f);
            return euler;
        }

        private void ApplyDiveWhole(ref Vector3 euler)
        {
            if (!_diveActive) return;
            float t = 1f - _diveTimer / DiveDur;
            // 入 0~0.2s 前倾，稳姿态 0.2~0.8，回收 0.8~1.0
            float prog;
            if (t < 0.2f) prog = t / 0.2f;
            else if (t > 0.8f) prog = (1f - t) / 0.2f;
            else prog = 1f;
            euler.x -= prog * 30f;  // 身体前倾水平
        }

        #endregion

        #region 统一平滑阻尼写入（每个骨骼唯一 vel ref，零 GC）

        private static void ApplyQuatEuler(Transform t, Quaternion rest, Vector3 eulerDelta,
                                           ref Vector3 vel, float dt, float smoothTime)
        {
            if (t == null) return;
            // ★ 反解 delta 的正确顺序：localRotation = rest * delta → delta = Inverse(rest) * localRotation
            Vector3 currentEuler = (Quaternion.Inverse(rest) * t.localRotation).eulerAngles;
            // 归一化到 [-180, 180]
            currentEuler = new Vector3(
                NormalizeAngle(currentEuler.x),
                NormalizeAngle(currentEuler.y),
                NormalizeAngle(currentEuler.z));

            Vector3 smoothed = Vector3.SmoothDamp(currentEuler, eulerDelta, ref vel,
                1f / Mathf.Max(1f, smoothTime), Mathf.Infinity, dt);
            t.localRotation = rest * Quaternion.Euler(smoothed);
        }

        private static float NormalizeAngle(float a)
        {
            while (a > 180f) a -= 360f;
            while (a < -180f) a += 360f;
            return a;
        }

        #endregion
    }
}
