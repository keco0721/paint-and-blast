using System.Collections;
using UnityEngine;
using PaintBlast.Config;
using PaintBlast.Core;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 统一角色实体：单机靶子 / AI 对手 / 后续 Steam 联机远端玩家共用。
    /// 职责：程序化拼装 1.8m 三头身简模、头顶世界空间血条、受击染身、倒地复活、联机预留字段。
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    public class SimpleAvatarCharacter : MonoBehaviour
    {
        // ──── 联机 / 同步预留字段（不可改名） ────
        public ulong SteamId;
        public string PlayerName = "PaintBot";
        public int TeamId = 1;
        public float MaxHealth = 100f;
        public float CurrentHealth;
        public bool IsAlive { get; private set; } = true;

        public static event System.Action<string, string> OnAvatarKilled;

        /// <summary>出界死法枚举：区分掉出场地/缩圈出局/击退归因。</summary>
        public enum FellOffReason { FallOff = 0, SafeZoneOutside = 1, KnockbackAttributed = 2 }

        /// <summary>出界淘汰事件：(attackerName, victimName, reason)。</summary>
        public static event System.Action<string, string, FellOffReason> OnAvatarFellOffArena;

        /// <summary>最近一次打中角色的攻击者名字（用于出界淘汰归属）。</summary>
        public string LastAttackerName { get; private set; }

        /// <summary>最近一次打中角色的时间（用于 4 秒内归公）。</summary>
        public float LastHitTime { get; private set; }

        /// <summary>静态触发出界淘汰（由 AvatarCombatMotor / RoundFlowController 调用）。</summary>
        public static void RaiseFellOffArena(string victimName, string attackerName, FellOffReason reason)
        {
            OnAvatarFellOffArena?.Invoke(attackerName, victimName, reason);
        }

        // ──── 公开节点引用 ────
        public Transform HeadNode;
        public Transform BodyNode;
        public Transform RightHandWeaponSlot;
        public Transform NameplateRoot;

        // ──── 运行时缓存 ────
        private Camera _mainCam;
        private MeshRenderer _bodyRenderer;
        private MaterialPropertyBlock _bodyPropBlock;
        private MaterialPropertyBlock _healthBgPropBlock;
        private MaterialPropertyBlock _healthFillPropBlock;
        private Transform _healthBarRoot;
        private Transform _healthFill;
        private MeshRenderer _healthFillRenderer;
        private Coroutine _respawnRoutine;
        private Material _litMat;
        private Material _unlitMat;

        // ──── 果冻形变相关（VisualRoot 形变，不影响物理 Collider） ────
        public Transform VisualRoot { get; private set; }
        private Vector3 _visBreathScale = Vector3.one;
        private Vector3 _visBeatScale = Vector3.one;
        private float _visBeatTimer;       // 挨打形变剩余时间（秒）
        private float _visBeatDuration = 0.35f;
        private bool _isOnGround = true;
        private bool _isMoving;

        // ──── GLB 3D 角色外观与 2×2 颜艺控制器 ────
        private GameObject _glbVisualRoot;
        private AnimeExpressionController _expressionCtrl;
        /// <summary>★ 程序化骨骼动作驱动（无骨骼的 default_mochi 会是 null）。</summary>
        private CharacterSkeletonAnimator _skeletonAnim;
        public string CurrentCharacterId { get; private set; } = "default_mochi";
        public AnimeExpressionController ExpressionController => _expressionCtrl;
        public CharacterSkeletonAnimator SkeletonAnimator => _skeletonAnim;

        // ──── Unity 生命周期 ────
        private void Awake()
        {
            CurrentHealth = MaxHealth;
            BuildAvatar();
            EnsureCapsule();
        }

        private static int _arenaBotCounter;

        private void Start()
        {
            _mainCam = Camera.main;

            // 战场上的 AI 角色自动分配 5 路轮换（大厅预览由 LobbyStageController 显式控制）
            bool isLobbyPreview = transform.parent != null && transform.parent.name == "Lobby_Stage_Root";
            if (!isLobbyPreview && _glbVisualRoot == null)
            {
                int slot = _arenaBotCounter++;
                int mod = slot % 5;
                if (mod == 0)
                {
                    ApplyCharacterModel("mermaid_maid");
                }
                else if (mod == 1)
                {
                    ApplyCharacterModel("claude");
                }
                else if (mod == 2)
                {
                    ApplyCharacterModel("glm");
                }
                else if (mod == 3)
                {
                    // ★ 第 4 位新角色：星芒紫猫娘 哈基咪（hakimi）
                    ApplyCharacterModel("hakimi");
                }
                // mod == 4 → 保持 default_mochi（软萌团子，非 GLB，无需 Apply）
            }
        }

        private void LateUpdate()
        {
            if (_mainCam == null) return;

            // ★ 干掉 HeadNode.rotation = Quaternion.LookRotation(-camDir) 自动拧歪脸的代码
            // 2 头身 Q 弹小团子保持呆萌自然朝前（VisualRoot 默认旋转），不再被强制转向相机背面或任意角度

            // 血条始终朝向主相机（保留）
            if (_healthBarRoot != null)
            {
                _healthBarRoot.rotation = Quaternion.LookRotation(-_mainCam.transform.forward);
            }

            // ──── VisualRoot 果冻形变（不影响物理 Collider） ────
            UpdateVisualJelly();
        }

        /// <summary>挨打触发二阶弹簧压扁回弹：duang~duang~ 0.35s 恢复。</summary>
        public void TriggerBeatJelly()
        {
            _visBeatTimer = _visBeatDuration;
        }

        // ★ 飞扑冲撞压扁（同果冻形变）
        private bool _isDiveSquashing;
        public bool IsAnimatingDiveSquash => _isDiveSquashing;
        public void TriggerDiveSquash()
        {
            _isDiveSquashing = true;
            TriggerBeatJelly(); // 复用挨打 duang~duang 压扁动画
            // ★ 程序化骨骼角色同步触发飞扑超人姿态（0.45s 后平滑回正）
            if (_skeletonAnim != null) _skeletonAnim.TriggerDive();
            StartCoroutine(_DiveSquashReset());
        }
        private IEnumerator _DiveSquashReset()
        {
            yield return new WaitForSeconds(0.4f);
            _isDiveSquashing = false;
        }

        // ★ 团子一键换皮肤（改 BodyNode 的材质颜色，用材质属性块零泄漏）
        public void SetBodyColor(Color color)
        {
            if (BodyNode == null) return;
            var mr = BodyNode.GetComponentInChildren<MeshRenderer>();
            if (mr == null) return;
            if (_bodyPropBlock == null) _bodyPropBlock = new MaterialPropertyBlock();
            _bodyPropBlock.Clear();
            _bodyPropBlock.SetColor("_BaseColor", color);
            _bodyPropBlock.SetColor("_Color", color);
            mr.SetPropertyBlock(_bodyPropBlock);
        }

        /// <summary>切换角色 3D 外观（支持 CharactersConfig.json 中的 GLB 角色与默认团子）。</summary>
        public void ApplyCharacterModel(string characterId)
        {
            CharacterDef def = CharactersConfig.Instance.GetById(characterId);
            if (def == null || VisualRoot == null) return;

            CurrentCharacterId = def.id;

            // 清理旧的 GLB 模型节点
            if (_glbVisualRoot != null)
            {
                Destroy(_glbVisualRoot);
                _glbVisualRoot = null;
                _expressionCtrl = null;
                _skeletonAnim = null;
            }

            if (def.isGlb && !string.IsNullOrEmpty(def.glbResourcePath))
            {
                GameObject loaded = GlbCharacterModelLoader.InstantiateCharacter(
                    def.glbResourcePath,
                    VisualRoot,
                    def.modelScale,
                    def.yOffset,
                    def.yawOffset,
                    out AnimeExpressionController exprCtrl,
                    out CharacterSkeletonAnimator skelAnim);

                if (loaded != null)
                {
                    _glbVisualRoot = loaded;
                    _expressionCtrl = exprCtrl;
                    _skeletonAnim = skelAnim;
                    SetProceduralVisualActive(false);
                    return;
                }
            }

            // 兜底或选择默认团子时，恢复程序化团子外观
            SetProceduralVisualActive(true);
        }

        /// <summary>切换 2×2 颜艺表情（无 GLB 表情控制器时静默跳过）。</summary>
        public void SetExpression(AnimeExpressionType expression, float duration = 0f)
        {
            if (_expressionCtrl != null)
            {
                _expressionCtrl.SetExpression(expression, duration);
            }
        }

        // ========== ★ 程序化骨骼驱动转发接口（CharacterSkeletonAnimator 为 null 时全部静默跳过） ==========

        /// <summary>每帧由 AvatarCombatMotor 调用：同步归一化移速、贴地状态、垂直速度给骨骼驱动。</summary>
        public void SetLocomotionState(float normalizedSpeed, bool isGrounded, float verticalVelocity)
        {
            if (_skeletonAnim != null) _skeletonAnim.SetLocomotionState(normalizedSpeed, isGrounded, verticalVelocity);
        }

        /// <summary>开火时叠加 0.18s 上半身后坐力后仰（不影响下半身跑动）。</summary>
        public void TriggerFireRecoil()
        {
            if (_skeletonAnim != null) _skeletonAnim.TriggerFireRecoil();
        }

        /// <summary>大厅切换角色时触发：0.6s 小跳 + 开心摆手 Pose。</summary>
        public void TriggerSelectPop()
        {
            if (_skeletonAnim != null) _skeletonAnim.TriggerSelectPop();
        }

        /// <summary>结算 Victory 循环欢快举手小舞。</summary>
        public void SetVictoryPose(bool active)
        {
            if (_skeletonAnim != null) _skeletonAnim.SetVictoryPose(active);
        }

        /// <summary>掉出场地/快速下坠时触发四肢乱蹬。</summary>
        public void SetFallPanic(bool active)
        {
            if (_skeletonAnim != null) _skeletonAnim.FallPanic = active;
        }

        private void SetProceduralVisualActive(bool active)
        {
            if (VisualRoot == null) return;
            for (int i = 0; i < VisualRoot.childCount; i++)
            {
                Transform child = VisualRoot.GetChild(i);
                if (child == null) continue;
                if (_glbVisualRoot != null && child == _glbVisualRoot.transform) continue;
                if (child == RightHandWeaponSlot || child == NameplateRoot) continue;
                // ★ 血条永不隐藏（之前挂在 HeadNode 下被 SetProceduralVisualActive 一并关掉）
                if (_healthBarRoot != null && child == _healthBarRoot) continue;
                child.gameObject.SetActive(active);
            }
        }

        /// <summary>AI/AvatarCombatMotor 调用：更新果冻形变状态。</summary>
        public void SetJellyState(bool isMoving, bool isOnGround)
        {
            _isMoving = isMoving;
            _isOnGround = isOnGround;
        }

        private void UpdateVisualJelly()
        {
            if (VisualRoot == null) return;
            float dt = Time.deltaTime;

            // —— 呼吸（待机或轻微动）——
            float breath = Mathf.Sin(Time.time * 2.4f) * 0.025f;
            float breathXZ = 1f - breath * 0.5f;
            float breathY = 1f + breath;
            _visBreathScale = new Vector3(breathXZ, breathY, breathXZ);

            // —— 挨打形变（二阶弹簧模拟）——
            if (_visBeatTimer > 0f)
            {
                _visBeatTimer -= dt;
                // 压扁 → 回弹 → 衰减：(1.32, 0.72, 1.32) 初始 → 衰减到 (0.86, 1.18, 0.86) → 1,1,1
                float t = 1f - Mathf.Clamp01(_visBeatTimer / _visBeatDuration);
                // 正弦二次方包络：快速压扁 + 慢慢回弹
                float envelope = Mathf.Sin(t * Mathf.PI);
                float ring = Mathf.Sin(t * Mathf.PI * 2f) * 0.35f; // duang~duang~
                float sx = 0.32f * envelope + ring * envelope;   // 初始 1.32 压扁到 1
                float sy = -0.28f * envelope - ring * envelope * 0.5f; // 初始 0.72 压扁到 1 → 回弹 1.18 → 1
                float sz = 0.32f * envelope + ring * envelope;
                _visBeatScale = new Vector3(1f - sx, 1f + sy, 1f - sz);
            }
            else
            {
                _visBeatScale = Vector3.one;
            }

            // 合成：呼吸 × 挨打
            Vector3 finalScale = new Vector3(
                _visBreathScale.x * _visBeatScale.x,
                _visBreathScale.y * _visBeatScale.y,
                _visBreathScale.z * _visBeatScale.z);

            VisualRoot.localScale = finalScale;

            // —— 走路企鹅摇摆（VisualRoot.rotation，左右 ±7°）——
            if (_isMoving && _isOnGround)
            {
                float sway = Mathf.Sin(Time.time * 8f) * 7f;
                VisualRoot.localRotation = Quaternion.Euler(0f, 0f, sway);
            }
            else
            {
                VisualRoot.localRotation = Quaternion.Slerp(VisualRoot.localRotation, Quaternion.identity, Time.deltaTime * 8f);
            }
        }

        // ──── 受击 / 同步契约 ────
        /// <summary>
        /// 对角色造成伤害。attackerName 为空时默认使用受害者自己的名字（即"自己杀自己"的兜底），
        /// 由调用方（PaintProjectile / 近战 / 手雷）传入正确的攻击者名字。
        /// </summary>
        public void ApplyDamage(float amount, Color32 paintColor, Vector3 hitImpulse, string attackerName = null)
        {
            if (!IsAlive || amount <= 0f) return;

            // 记录最近一次攻击者（4 秒内出界淘汰归公到这个人）
            LastAttackerName = string.IsNullOrEmpty(attackerName) ? "没人" : attackerName;
            LastHitTime = Time.time;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            SetBodyPaint(paintColor);
            TriggerBeatJelly();
            // ★ 程序化骨骼角色同步触发受击反应（0.3s 躯干后仰 + 头部甩动）
            if (_skeletonAnim != null && CurrentHealth > 0f) _skeletonAnim.TriggerHitReact();
            if (_expressionCtrl != null)
            {
                _expressionCtrl.ApplyPaintSplatter(paintColor);
                _expressionCtrl.SetExpression(CurrentHealth <= 0f ? AnimeExpressionType.KO : AnimeExpressionType.Hit, 0.45f);
            }
            RefreshHealthBar();

            var motor = GetComponent<AvatarCombatMotor>();
            if (motor != null) motor.ApplyKnockback(hitImpulse);

            if (CurrentHealth <= 0f && _respawnRoutine == null)
            {
                // 击杀播报：killer / victim。attackerName 传对了就不会再出现"自己杀自己"。
                OnAvatarKilled?.Invoke(attackerName ?? PlayerName, PlayerName);
                _respawnRoutine = StartCoroutine(RespawnRoutine(3f));
            }
        }

        // —— 翠绿腐蚀：DoT 伤害 + 减速 ——
        private Coroutine _corrosionSlowRoutine;

        public void ApplyCorrosionDamage(float damage)
        {
            if (!IsAlive || damage <= 0f) return;
            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
            RefreshHealthBar();
            if (CurrentHealth <= 0f && _respawnRoutine == null)
            {
                OnAvatarKilled?.Invoke("腐蚀", PlayerName);
                _respawnRoutine = StartCoroutine(RespawnRoutine(3f));
            }
        }

        /// <summary>启动翠绿腐蚀 DoT 协程，挂在角色自身（避免随 PaintProjectile 一起被杀）。</summary>
        public void StartCorrosionDot(float damagePerTick, float tickInterval, float duration)
        {
            if (!IsAlive) return;
            if (_corrosionSlowRoutine != null) StopCoroutine(_corrosionSlowRoutine);
            _corrosionSlowRoutine = StartCoroutine(CorrosionDotRoutine(damagePerTick, tickInterval, duration));
        }

        private IEnumerator CorrosionDotRoutine(float damagePerTick, float tickInterval, float duration)
        {
            float t = 0f;
            float dmg = damagePerTick;
            while (t < duration)
            {
                yield return new WaitForSeconds(tickInterval);
                if (!IsAlive) yield break;
                ApplyCorrosionDamage(dmg);
                dmg += 0.4f; // 递增腐蚀
                t += tickInterval;
            }
            _corrosionSlowRoutine = null;
        }

        /// <summary>翠绿腐蚀减速：真正传递到 AvatarCombatMotor 的移动速度倍率。</summary>
        public void ApplyCorrosionSlow(float slowFactor, float duration)
        {
            var motor = GetComponent<AvatarCombatMotor>();
            if (motor != null)
            {
                motor.ApplyTempSlow(slowFactor, duration);
            }
        }

        // —— 冰面状态计时器（转发给 AvatarCombatMotor 统一管理）——
        public void RefreshIceState(float duration)
        {
            var motor = GetComponent<AvatarCombatMotor>();
            if (motor != null) motor.RefreshIceState(duration);
        }

        public void EquipWeaponMesh(Mesh mesh, Material mat)
        {
            if (RightHandWeaponSlot == null || mesh == null) return;

            // 清掉旧武器
            for (int i = RightHandWeaponSlot.childCount - 1; i >= 0; i--)
            {
                Destroy(RightHandWeaponSlot.GetChild(i).gameObject);
            }

            var go = new GameObject("EquippedWeapon");
            go.transform.SetParent(RightHandWeaponSlot, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            AssignMaterial(mr, mat != null ? mat : _litMat);

            // 射线命中忽略：不把武器本身当受击体
            var col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
        }

        // ──── PaintProjectile 自动接入（纯无侵入层，不改 PaintProjectile.cs） ────
        private void OnCollisionEnter(Collision collision)
        {
            if (!IsAlive) return;

            var proj = collision.collider.GetComponentInParent<PaintProjectile>();
            if (proj == null) return;

            // 跳过已被 PaintProjectile.ApplyEffect 处理过的伤害（Explosion / CorrosionDot / HeavyKnockback 等）
            if (proj.EffectApplied) return;

            float dmg = proj.Damage > 0f ? proj.Damage : 10f;
            // PaintProjectile 需要携带 AttackerName 才能让击杀播报正确
            ApplyDamage(dmg, proj.CurrentColor, collision.impulse, proj.AttackerName);
        }

        // ──── 程序化拼装 2 头身 Q 弹糯米团子（总高 ≈ 1.35m） ────
        private void BuildAvatar()
        {
            // 根节点已是自身
            gameObject.name = string.IsNullOrEmpty(PlayerName) ? "SimpleAvatar" : PlayerName;

            _litMat = GetOrCreateLitMat();
            _unlitMat = GetOrCreateUnlitMat();

            // 队伍色：1=草莓红, 2=蓝莓蓝
            Color32 teamColor = TeamId == 2
                ? new Color32(0x00, 0x7A, 0xFF, 0xFF)
                : new Color32(0xFF, 0x3B, 0x30, 0xFF);
            Color32 skinColor = new Color32(0xFF, 0xED, 0xD6, 0xFF);  // 糯米白皮肤
            Color32 apronColor = new Color32(0xFF, 0xFF, 0xFF, 0xFF); // 暖白底
            Color32 faceColor = skinColor;
            Color32 blushPink = new Color32(0xFF, 0x9E, 0xAB, 0xFF); // 粉嫩腮红

            // ─── VisualRoot：形变只改这里，不动根节点 Collider ───
            var vis = new GameObject("VisualRoot");
            vis.transform.SetParent(transform, false);
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;
            vis.transform.localScale = Vector3.one;
            VisualRoot = vis.transform;

            // ─── HeadNode：胖圆大头 ───
            // Unity Sphere 默认半径 0.5 → localScale 后各轴半径 = localScale * 0.5
            var headGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            headGo.name = "Head";
            headGo.transform.SetParent(VisualRoot, false);
            headGo.transform.localScale = new Vector3(0.62f, 0.54f, 0.58f);
            headGo.transform.localPosition = new Vector3(0f, 0.98f, 0f);
            var headR = headGo.GetComponent<MeshRenderer>();
            AssignMaterial(headR, _litMat);
            SetRendererColor(headR, skinColor);
            HeadNode = headGo.transform;
            Destroy(headGo.GetComponent<Collider>());

            // ─── 歪戴的小画家贝雷帽 + 小揪揪 ───
            BuildBeretHat(teamColor);

            // ─── 程序化 Q 弹五官（大间距豆豆眼 + 高光 + 腮红 + 小呆 o 嘴） ───
            BuildFace(teamColor, blushPink);

            // ─── BodyNode：糖豆人胖身体（挂 VisualRoot 避免 Collider） ───
            var bodyGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bodyGo.name = "Body";
            bodyGo.transform.SetParent(VisualRoot, false);
            bodyGo.transform.localScale = new Vector3(0.56f, 0.44f, 0.50f);
            bodyGo.transform.localPosition = new Vector3(0f, 0.48f, 0f);
            _bodyRenderer = bodyGo.GetComponent<MeshRenderer>();
            AssignMaterial(_bodyRenderer, _litMat);
            SetRendererColor(_bodyRenderer, apronColor);
            _bodyPropBlock = new MaterialPropertyBlock();
            Destroy(bodyGo.GetComponent<Collider>());
            BodyNode = bodyGo.transform;

            // ─── 队伍色小领巾（绕脖子一圈） ───
            BuildNeckerchief(teamColor);

            // ─── 短粗豆豆手（挂 VisualRoot 根位置，避免继承 Body 非均匀缩放） ───
            BuildDoudouHand("HandLeft", new Vector3(-0.38f, 0.56f, 0f));
            BuildDoudouHand("HandRight", new Vector3(+0.38f, 0.56f, 0f));

            // ─── 圆小脚（挂 VisualRoot 根位置） ───
            BuildRoundFoot("FootLeft", new Vector3(-0.14f, 0.26f, 0f));
            BuildRoundFoot("FootRight", new Vector3(+0.14f, 0.26f, 0f));

            // ─── 右手持枪位 ───
            var handR = new GameObject("HandRight_Slot");
            handR.transform.SetParent(VisualRoot, false);
            handR.transform.localPosition = new Vector3(0.38f, 0.56f, 0f);
            RightHandWeaponSlot = handR.transform;

            // ─── NameplateRoot（头顶名字预留） ───
            var np = new GameObject("NameplateRoot");
            np.transform.SetParent(HeadNode, false);
            np.transform.localPosition = new Vector3(0f, 0.46f, 0f); // HeadNode localScale.y*0.54*0.5=0.27, 再加
            NameplateRoot = np.transform;

            // ─── 血条（挂 HeadNode 世界空间，HeadNode 转脸时血条也转） ───
            BuildHealthBar();
        }

        private void BuildDoudouHand(string name, Vector3 localPos)
        {
            // 短粗豆豆手：挂 VisualRoot（避免继承 Body 非均匀缩放），世界大小约 (0.18, 0.22, 0.18)m
            var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = name;
            go.transform.SetParent(VisualRoot, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(0.36f, 0.28f, 0.36f);
            var r = go.GetComponent<MeshRenderer>();
            AssignMaterial(r, _litMat);
            SetRendererColor(r, new Color32(0xFF, 0xED, 0xD6, 0xFF));
            Destroy(go.GetComponent<Collider>());
        }

        private void BuildRoundFoot(string name, Vector3 localPos)
        {
            // 圆小脚：Sphere localScale=0.24 → 世界半径 0.12m，世界大小 0.24m
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(VisualRoot, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(0.38f, 0.22f, 0.42f);
            var r = go.GetComponent<MeshRenderer>();
            AssignMaterial(r, _litMat);
            SetRendererColor(r, new Color32(0x33, 0x33, 0x44, 0xFF));
            Destroy(go.GetComponent<Collider>());
        }

        private void BuildBeretHat(Color32 teamColor)
        {
            if (HeadNode == null) return;

            // 贝雷帽主体（扁半球）：挂 HeadNode 顶部，世界 y ≈ Head localScale.y*0.54*0.5=0.27 再加 0.04 帽高
            var beret = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            beret.name = "Beret";
            beret.transform.SetParent(HeadNode, false);
            beret.transform.localPosition = new Vector3(0f, 0.34f, -0.02f);  // 歪向前一点点
            beret.transform.localScale = new Vector3(0.72f, 0.22f, 0.72f);
            beret.transform.localRotation = Quaternion.Euler(0f, 0f, 10f);    // 微歪 10°
            var br = beret.GetComponent<MeshRenderer>();
            AssignMaterial(br, _litMat);
            SetRendererColor(br, teamColor);
            Destroy(beret.GetComponent<Collider>());

            // 小揪揪（贝雷帽顶上那个小球球）
            var pom = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pom.name = "BeretPom";
            pom.transform.SetParent(beret.transform, false);
            pom.transform.localPosition = new Vector3(0.05f, 0.15f, 0f);
            pom.transform.localScale = Vector3.one * 0.28f;
            var pr = pom.GetComponent<MeshRenderer>();
            AssignMaterial(pr, _litMat);
            SetRendererColor(pr, teamColor);
            Destroy(pom.GetComponent<Collider>());
        }

        private void BuildNeckerchief(Color32 teamColor)
        {
            // 队伍色小领巾：绕脖子一圈的扁圆环（用 Box 弯成一圈太复杂，用一个扁 Cube 包住脖子前后就行）
            var scarf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            scarf.name = "Neckerchief";
            scarf.transform.SetParent(VisualRoot, false);
            scarf.transform.localPosition = new Vector3(0f, 0.82f, 0f);
            scarf.transform.localScale = new Vector3(0.68f, 0.08f, 0.56f);
            var sr = scarf.GetComponent<MeshRenderer>();
            AssignMaterial(sr, _litMat);
            SetRendererColor(sr, teamColor);
            Destroy(scarf.GetComponent<Collider>());
        }

        private void EnsureCapsule()
        {
            var cap = GetComponent<CapsuleCollider>();
            if (cap == null) cap = gameObject.AddComponent<CapsuleCollider>();
            // 2 头身糯米团子：总高 ~1.35m，胶囊 height 略大一点包住
            cap.height = 1.45f;
            cap.radius = 0.38f;
            cap.center = new Vector3(0f, 0.72f, 0f);
            cap.direction = 1; // Y
        }

        private void BuildHealthBar()
        {
            _healthBarRoot = new GameObject("HealthBar").transform;
            // ★ 关键修复：血条改挂 VisualRoot 而非 HeadNode
            // （之前挂 HeadNode 会被 SetProceduralVisualActive(false) 一起关掉！）
            _healthBarRoot.SetParent(VisualRoot != null ? VisualRoot : transform, false);
            _healthBarRoot.localPosition = new Vector3(0f, 2.0f, 0f);
            _healthBarRoot.localRotation = Quaternion.identity;

            // 背景（黑）
            var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bg.name = "Bg";
            bg.transform.SetParent(_healthBarRoot, false);
            bg.transform.localPosition = new Vector3(0f, 0f, 0f);
            bg.transform.localScale = new Vector3(0.6f, 0.06f, 1f);
            var bgR = bg.GetComponent<MeshRenderer>();
            AssignMaterial(bgR, _unlitMat);
            bgR.sortingOrder = -1;
            _healthBgPropBlock = new MaterialPropertyBlock();
            Color bgCol = new Color(0.1f, 0.1f, 0.1f, 0.9f);
            // ★ URP Unlit 只认 _BaseColor —— 两个都设
            _healthBgPropBlock.SetColor("_BaseColor", bgCol);
            _healthBgPropBlock.SetColor("_Color", bgCol);
            bgR.SetPropertyBlock(_healthBgPropBlock);
            Destroy(bg.GetComponent<Collider>());

            // 前景（绿/红，按血量拉伸）
            var fill = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fill.name = "Fill";
            fill.transform.SetParent(_healthBarRoot, false);
            fill.transform.localPosition = new Vector3(0f, 0f, 0.02f);
            fill.transform.localScale = new Vector3(0.6f, 0.06f, 1f);
            _healthFill = fill.transform;
            _healthFillRenderer = fill.GetComponent<MeshRenderer>();
            AssignMaterial(_healthFillRenderer, _unlitMat);
            _healthFillRenderer.sortingOrder = 1;
            _healthFillPropBlock = new MaterialPropertyBlock();
            Destroy(fill.GetComponent<Collider>());

            RefreshHealthBar();
        }

        private void RefreshHealthBar()
        {
            if (_healthFill == null || MaxHealth <= 0f) return;

            float ratio = Mathf.Clamp01(CurrentHealth / MaxHealth);
            _healthFill.localScale = new Vector3(0.6f * ratio, 0.06f, 1f);
            _healthFill.localPosition = new Vector3(-0.3f * (1f - ratio), 0f, 0.02f);

            Color c = ratio > 0.5f ? Color.green
                    : ratio > 0.2f ? Color.Lerp(Color.green, Color.yellow, (0.5f - ratio) / 0.3f)
                    : Color.Lerp(Color.yellow, Color.red, (0.2f - ratio) / 0.2f);
            // ★ URP Unlit 只认 _BaseColor —— 两个都设（_Color 兼容旧管线）
            _healthFillPropBlock.SetColor("_BaseColor", c);
            _healthFillPropBlock.SetColor("_Color", c);
            _healthFillRenderer.SetPropertyBlock(_healthFillPropBlock);
        }

        /// <summary>出圈惩罚掉血时刷新血条（公开入口）。</summary>
        public void RefreshHealthBarPublic() { RefreshHealthBar(); }

        public void SetBodyPaint(Color32 color)
        {
            if (_bodyRenderer == null || _bodyPropBlock == null) return;
            Color linear = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            _bodyPropBlock.Clear();
            _bodyPropBlock.SetColor("_BaseColor", linear);
            _bodyPropBlock.SetColor("_Color", linear);
            _bodyRenderer.SetPropertyBlock(_bodyPropBlock);
        }

        private static void SetRendererColor(MeshRenderer r, Color32 color)
        {
            if (r == null) return;
            var pb = new MaterialPropertyBlock();
            Color linear = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            pb.SetColor("_BaseColor", linear);
            pb.SetColor("_Color", linear);
            r.SetPropertyBlock(pb);
        }

        // ──── 程序化 Q 弹立体五官 ────
        // HeadNode localScale = (0.62, 0.54, 0.58)，Unity Sphere 默认半径 0.5
        // → HeadNode 本地空间 X 半径 0.31, Y 半径 0.27, Z 半径 0.29
        // → 五官 localPosition.z 必须在 0.505f ~ 0.535f（÷ localScale.z=0.58）才能露出头球表面
        private void BuildFace(Color32 teamColor, Color32 blushPink)
        {
            if (HeadNode == null) return;

            var motor = GetComponent<AvatarCombatMotor>();
            bool isCombatBot = motor != null && motor.Behavior == AvatarCombatMotor.AvatarBehavior.CombatBot;

            Color32 eyeWhite = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
            Color32 pupilBlack = new Color32(0x12, 0x12, 0x12, 0xFF);
            Color32 highlightWhite = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
            Color32 browBlack = new Color32(0x30, 0x30, 0x30, 0xFF);
            Color32 mouthColor = new Color32(0x3A, 0x3A, 0x3A, 0xFF);

            // HeadNode localScale 各轴
            const float SX = 0.62f, SY = 0.54f, SZ = 0.58f;
            // 大间距豆豆眼：世界 x 偏移 ±0.085, y +0.03, z 露出表面 0.305
            Vector3 leftEyeLocal  = new Vector3(-0.085f / SX, 0.03f / SY, 0.305f / SZ);
            Vector3 rightEyeLocal = new Vector3( 0.085f / SX, 0.03f / SY, 0.305f / SZ);

            BuildSingleEye("EyeL", leftEyeLocal, eyeWhite, pupilBlack, highlightWhite);
            BuildSingleEye("EyeR", rightEyeLocal, eyeWhite, pupilBlack, highlightWhite);

            // 两侧粉嫩腮红（大圆形腮红，比眼睛还大一圈）
            BuildBlush("BlushL", new Vector3(-0.16f / SX, -0.02f / SY, 0.295f / SZ), blushPink);
            BuildBlush("BlushR", new Vector3( 0.16f / SX, -0.02f / SY, 0.295f / SZ), blushPink);

            if (isCombatBot)
            {
                // AI 奶凶感：两道短短的小斜眉（不像旧版粗眉毛 + 护目镜）
                BuildBrow("BrowL", new Vector3(-0.075f / SX, 0.105f / SY, 0.308f / SZ), -18f, browBlack);
                BuildBrow("BrowR", new Vector3( 0.075f / SX, 0.105f / SY, 0.308f / SZ), +18f, browBlack);
            }

            // 小呆 o 嘴（比 AI 的嘴更圆更大一点）
            BuildMouth("Mouth", mouthColor);
        }

        private void BuildSingleEye(string name, Vector3 localPos, Color32 eyeWhite, Color32 pupilBlack, Color32 highlightWhite)
        {
            // HeadNode localScale = (0.62, 0.54, 0.58) → 各轴除以对应值
            const float SX = 0.62f, SY = 0.54f, SZ = 0.58f;

            // 眼白：压扁球，世界大小 (0.11, 0.095, 0.065)m
            var sclera = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sclera.name = name + "_Sclera";
            sclera.transform.SetParent(HeadNode, false);
            sclera.transform.localPosition = localPos;
            sclera.transform.localScale = new Vector3(0.11f / SX, 0.095f / SY, 0.065f / SZ);
            var sr = sclera.GetComponent<MeshRenderer>();
            AssignMaterial(sr, _litMat);
            SetRendererColor(sr, eyeWhite);
            Destroy(sclera.GetComponent<Collider>());

            // 瞳孔：直接挂 HeadNode（不嵌套 sclera），世界大小 0.052m
            var pupil = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            pupil.name = name + "_Pupil";
            pupil.transform.SetParent(HeadNode, false);
            pupil.transform.localPosition = localPos + new Vector3(0f, 0f, 0.028f / SZ);
            pupil.transform.localScale = Vector3.one * (0.052f / SZ); // 瞳孔世界半径 0.026
            var pr = pupil.GetComponent<MeshRenderer>();
            AssignMaterial(pr, _litMat);
            SetRendererColor(pr, pupilBlack);
            Destroy(pupil.GetComponent<Collider>());

            // 高光白点：直接挂 HeadNode，世界大小 0.016m
            var glint = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            glint.name = name + "_Glint";
            glint.transform.SetParent(HeadNode, false);
            glint.transform.localPosition = localPos + new Vector3(-0.01f / SX, 0.014f / SY, 0.02f / SZ);
            glint.transform.localScale = Vector3.one * (0.016f / SZ);
            var gr = glint.GetComponent<MeshRenderer>();
            AssignMaterial(gr, _litMat);
            SetRendererColor(gr, highlightWhite);
            Destroy(glint.GetComponent<Collider>());
        }

        private void BuildBlush(string name, Vector3 localPos, Color32 blushPink)
        {
            // 粉嫩腮红：挂 HeadNode，世界大小 (0.07, 0.05, 0.03)m，扁圆
            const float SX = 0.62f, SY = 0.54f, SZ = 0.58f;
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            s.name = name;
            s.transform.SetParent(HeadNode, false);
            s.transform.localPosition = localPos;
            s.transform.localScale = new Vector3(0.07f / SX, 0.05f / SY, 0.03f / SZ);
            var r = s.GetComponent<MeshRenderer>();
            AssignMaterial(r, _litMat);
            SetRendererColor(r, blushPink);
            Destroy(s.GetComponent<Collider>());
        }

        private void BuildBrow(string name, Vector3 localPos, float localYRot, Color32 color)
        {
            // 奶凶小斜眉：短扁 Cube，挂 HeadNode
            const float SX = 0.62f, SY = 0.54f, SZ = 0.58f;
            var brow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            brow.name = name;
            brow.transform.SetParent(HeadNode, false);
            brow.transform.localPosition = localPos;
            brow.transform.localRotation = Quaternion.Euler(0f, 0f, localYRot);
            brow.transform.localScale = new Vector3(0.055f / SX, 0.012f / SY, 0.018f / SZ);
            var r = brow.GetComponent<MeshRenderer>();
            AssignMaterial(r, _litMat);
            SetRendererColor(r, color);
            Destroy(brow.GetComponent<Collider>());
        }

        private void BuildMouth(string name, Color32 color)
        {
            // 小呆 o 嘴：挂 HeadNode，扁圆 Sphere，世界位置 (0, -0.07, z表面外)
            const float SX = 0.62f, SY = 0.54f, SZ = 0.58f;
            var mouth = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            mouth.name = name;
            mouth.transform.SetParent(HeadNode, false);
            mouth.transform.localPosition = new Vector3(0f, -0.075f / SY, 0.30f / SZ);
            mouth.transform.localScale = new Vector3(0.048f / SX, 0.03f / SY, 0.022f / SZ);
            var r = mouth.GetComponent<MeshRenderer>();
            AssignMaterial(r, _litMat);
            SetRendererColor(r, color);
            Destroy(mouth.GetComponent<Collider>());
        }

        private IEnumerator RespawnRoutine(float delay)
        {
            IsAlive = false;

            // 倒地：身体旋转 90° 躺倒，y 微调避免穿地
            Quaternion preRot = transform.rotation;
            Vector3 prePos = transform.position;
            transform.rotation = preRot * Quaternion.Euler(90f, 0f, 0f);
            Vector3 down = prePos; down.y -= 0.5f; transform.position = down;

            // 关键修复：死亡时禁用全部子 Collider 和 CharacterController，
            // 防止倒地后还能被 PaintProjectile 命中（CapsuleCollider 只禁用了根节点那个）
            DisableAllColliders();
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            yield return new WaitForSeconds(delay);

            // ★ 动态安全传送（不再固定在倒地位置站起，防止卡墙/卡掩体）
            Vector3 safePos = RoundFlowController.GetSafeRespawnPosition();

            // 站起复活
            transform.rotation = preRot;
            transform.position = safePos;

            // 复活重新启用所有 Collider 和 CharacterController
            EnableAllColliders();
            if (cc != null) cc.enabled = true;

            CurrentHealth = MaxHealth;
            IsAlive = true;
            RefreshHealthBar();
            SetBodyPaint(new Color32(0xFF, 0xFF, 0xFF, 0xFF)); // 洗掉颜料
            if (_expressionCtrl != null) _expressionCtrl.ResetVisualState();
            _respawnRoutine = null;

            // 通知 AvatarCombatMotor 清空击退/速度
            var motor = GetComponent<AvatarCombatMotor>();
            if (motor != null) motor.ResetAllVelocities();
        }

        private void DisableAllColliders()
        {
            // 根节点 CapsuleCollider
            var cap = GetComponent<CapsuleCollider>();
            if (cap != null) cap.enabled = false;
            // 所有子节点（手臂 PrimitiveType.Cube / 腿 PrimitiveType.Capsule 自带 Collider）
            var colls = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colls.Length; i++)
            {
                if (colls[i] != null) colls[i].enabled = false;
            }
        }

        private void EnableAllColliders()
        {
            var colls = GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colls.Length; i++)
            {
                if (colls[i] != null) colls[i].enabled = true;
            }
        }

        // ──── 材质工厂（缓存，不实例化） ────
        private Material GetOrCreateLitMat()
        {
            if (_litMat == null)
            {
                // 安全工厂：Shader 找不到时返回 null，绝不 new Material(null) 抛 ArgumentNullException
                _litMat = SafeMaterialFactory.CreateLitMaterial("AvatarLit");
            }

            return _litMat;
        }

        private Material GetOrCreateUnlitMat()
        {
            if (_unlitMat == null)
            {
                _unlitMat = SafeMaterialFactory.CreateTransparentMaterial("AvatarUnlit");
            }

            return _unlitMat;
        }

        /// <summary>给 Renderer 套材质（材质为空则保留默认材质，避免整只角色不可见）。</summary>
        private static void AssignMaterial(Renderer renderer, Material material)
        {
            if (renderer == null || material == null)
            {
                return;
            }

            renderer.sharedMaterial = material;
        }
    }
}
