using System.Collections;
using UnityEngine;
using PaintBlast.Config;
using PaintBlast.Core;
using PaintBlast.UI;
using PaintBlast.VFX;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 颜料弹丸：沿枪口方向朝前飞，撞到带 Rigidbody 的目标时把它撞飞。
    ///
    /// 关键公开成员（联机层契约，不可单方面改名）：
    /// - <see cref="PaintId"/>：颜料编号（1~6，决定命中效果）；
    /// - <see cref="Direction"/>：飞行方向（单位向量）；
    /// - <see cref="Speed"/>：初速（米/秒）；
    /// - <see cref="ApplyEffect"/>：命中效果入口。
    ///
    /// 生命周期：命中目标或飞行超时后自我回收（Object.Destroy），
    /// 由武器控制器统一创建与池化。
    ///
    /// 性能：组件引用在 Awake 缓存；Update 内零 GC。
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public class PaintProjectile : MonoBehaviour
    {
        #region 序列化字段

        [Header("飞行参数（缺省值；运行时以 CombatConfig.json 为准）")]
        [SerializeField] private float _lifetime = 5f;
        [SerializeField] private float _gravity = 3f;
        [SerializeField] private float _knockbackForce = 10f;

        #endregion

        // ★ 静态预分配 Collider buffer（替代 Physics.OverlapSphere 的分配版，零 GC）
        private static readonly Collider[] _overlapBuf = new Collider[32];

        #region 联机契约成员

        /// <summary>颜料编号（1~6）。</summary>
        public byte PaintId;

        /// <summary>飞行方向（单位向量）。</summary>
        public Vector3 Direction = Vector3.forward;

        /// <summary>初速（米/秒）。</summary>
        public float Speed = 20f;

        /// <summary>单发伤害（命中时写入日志，Sprint 2 接入血量系统）。</summary>
        public float Damage = 1f;

        /// <summary>攻击者名字，透传给 SimpleAvatarCharacter.ApplyDamage 做击杀播报（防止"自己杀自己"）。</summary>
        public string AttackerName = "Player";

        /// <summary>★ 武器配件系统写入：覆盖 PaintDef 默认反弹次数（弹跳塞 = 2，其他保持原值）。</summary>
        public void SetMaxBounces(int n) { _remainingBounces = Mathf.Max(_remainingBounces, n); }

        /// <summary>当前弹丸颜色（只读；供 SimpleAvatarCharacter 等消费方取命中染色用）。</summary>
        public Color32 CurrentColor => _currentColor;

        #endregion

        #region 运行时状态

        private Rigidbody _body;
        private Collider _collider;
        private MeshRenderer _renderer;
        private MaterialPropertyBlock _propertyBlock;
        private TrailRenderer _trail;
        private PaintDef _paintDef;
        private Color32 _currentColor;

        private Vector3 _velocity;
        private float _age;
        private bool _expired;
        private bool _pooled;

        // ★ 6 色实装：明黄弹跳 + 炭黑穿透
        private int _remainingBounces;
        private int _remainingPierces;
        private readonly int[] _piercedIds = new int[4];
        private int _piercedCount;

        /// <summary>ApplyEffect 是否已处理过伤害（防止 SimpleAvatarCharacter.OnCollisionEnter 双重扣血）。</summary>
        public bool EffectApplied { get; private set; }

        private static DestructibleFloorGrid _gridCache;

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
            _renderer = GetComponent<MeshRenderer>();
            _propertyBlock = new MaterialPropertyBlock();

            if (_body != null)
            {
                _body.useGravity = false;
                _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                _body.interpolation = RigidbodyInterpolation.Interpolate;
            }

            if (_trail == null) _trail = GetComponent<TrailRenderer>();
            if (_trail == null)
            {
                _trail = gameObject.AddComponent<TrailRenderer>();
                _trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.24f), new Keyframe(1f, 0.03f));
                _trail.time = 0.22f;
                _trail.minVertexDistance = 0.03f;
                _trail.textureMode = LineTextureMode.Tile;
                _trail.sortingOrder = 5;
                // ★ WebGL 下 URP/Unlit 不渲染顶点色渐变 → 改用 Sprites/Default
                var mat = new Material(Shader.Find("Sprites/Default"));
                mat.SetFloat("_Mode", 3f); mat.SetInt("_SrcBlend", 5); mat.SetInt("_DstBlend", 10); mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON"); mat.EnableKeyword("_ALPHABLEND_ON"); mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3000;
                _trail.sharedMaterial = mat;
            }
            _trail.emitting = false;
        }

        private void Update()
        {
            if (_expired)
            {
                return;
            }

            _age += Time.deltaTime;
            if (_age >= _lifetime)
            {
                Expire();
            }
        }

        private void FixedUpdate()
        {
            if (_expired || _body == null)
            {
                return;
            }

            // 轻微下坠，弹道更像"甩出去的颜料"（重力系数来自配置）
            if (_gravity != 0f)
            {
                _velocity += Vector3.down * (_gravity * Time.fixedDeltaTime);
                _body.velocity = _velocity;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_expired)
            {
                return;
            }

            // —— ★ 实装炭黑 HeavyKnockback 穿透逻辑 ——
            if (_paintDef != null && _paintDef.effectType == "HeavyKnockback")
            {
                var hitAvatar = collision.collider.GetComponentInParent<SimpleAvatarCharacter>();
                var hitPlayer = collision.collider.GetComponentInParent<FirstPersonPlayerController>();

                if (hitAvatar != null || hitPlayer != null)
                {
                    // 用目标根节点 instanceID 去重
                    var root = hitAvatar != null ? (Component)hitAvatar : hitPlayer;
                    int id = root.GetInstanceID();

                    // 已穿透过 → 直接跳过（不重复扣血不重复推）
                    for (int i = 0; i < _piercedCount; i++)
                        if (_piercedIds[i] == id) return;

                    // 记录已穿透
                    if (_piercedCount < _piercedIds.Length)
                        _piercedIds[_piercedCount++] = id;

                    PaintBlast.Audio.SimpleAudioBootstrap.PlayImpact();
                    ApplyHeavyKnockback(
                        collision.contacts[0].point,
                        collision.collider,
                        _paintDef.effectRadius);

                    // 还有剩余穿透次数 → 忽略该 Collider，继续飞
                    if (_remainingPierces > 0)
                    {
                        _remainingPierces--;
                        Physics.IgnoreCollision(_collider, collision.collider, true);
                        // 恢复速度继续飞行（不 Expire）
                        if (_body != null) _body.velocity = _velocity;
                        return;
                    }

                    // 穿透用尽 → 正常 Expire
                    Expire();
                    return;
                }
                // 撞墙/地面 → 穿透结束，正常结算
            }

            // —— ★ 实装明黄 BouncePad 弹跳逻辑 ——
            if (_paintDef != null && _paintDef.effectType == "BouncePad" && _remainingBounces > 0)
            {
                var hitAvatar = collision.collider.GetComponentInParent<SimpleAvatarCharacter>();
                var hitPlayer = collision.collider.GetComponentInParent<FirstPersonPlayerController>();

                // 撞到角色 → 直接生成蹦床 + 结算（不反弹）
                if (hitAvatar != null || hitPlayer != null)
                {
                    // 走下面的 ApplyEffect + Expire
                }
                else
                {
                    // 撞墙/地面 → 反弹
                    Vector3 n = collision.contacts[0].normal;
                    if (n.sqrMagnitude > 1e-6f) n.Normalize();
                    Vector3 reflected = Vector3.Reflect(_velocity, n) * 0.85f;
                    if (reflected.magnitude < 12f) reflected = reflected.normalized * 12f; // 保底速度
                    _velocity = reflected;
                    Direction = _velocity.normalized;
                    _remainingBounces--;
                    transform.position += n * 0.06f; // 防卡墙
                    PaintBlast.Audio.SimpleAudioBootstrap.PlayImpact();
                    if (_body != null) _body.velocity = _velocity;
                    return; // 不 Expire，不提前生成蹦床
                }
            }

            // —— 正常结算 ——
            PaintBlast.Audio.SimpleAudioBootstrap.PlayImpact();
            ApplyEffect(collision);
            Expire();
        }

        #endregion

        #region 公开接口

        /// <summary>
        /// 初始化弹丸。速度、颜色、颜料与伤害一次性注入。
        /// </summary>
        /// <param name="velocity">初速度向量（方向 + 速度）。</param>
        /// <param name="color">弹丸颜色（取自主颜料色板）。</param>
        /// <param name="paintDef">主颜料定义（决定命中效果与击退力）；可为 null。</param>
        /// <param name="damage">单发伤害。</param>
        public void Initialize(Vector3 velocity, Color32 color, PaintDef paintDef, float damage)
        {
            _age = 0f;
            _expired = false;
            EffectApplied = false;
            Damage = damage;

            float magnitude = velocity.magnitude;
            if (magnitude > 1e-6f)
            {
                Speed = magnitude;
                Direction = velocity / magnitude;
            }
            else
            {
                Speed = 0f;
                Direction = Vector3.forward;
            }

            _velocity = velocity;

            if (paintDef != null)
            {
                PaintId = (byte)paintDef.id;
                _knockbackForce = paintDef.knockbackForce;
                _paintDef = paintDef;
            }
            else
            {
                _paintDef = null;
            }

            _currentColor = color;

            // ★ 重置弹跳 / 穿透状态（从 PaintDef 读取，防对象池复用残留）
            _remainingBounces = 0;
            _remainingPierces = 0;
            _piercedCount = 0;
            for (int i = 0; i < _piercedIds.Length; i++) _piercedIds[i] = 0;
            if (_paintDef != null)
            {
                _remainingBounces = _paintDef.bounceCount;
                _remainingPierces = _paintDef.pierceCount;
            }

            if (_body != null)
            {
                _body.velocity = velocity;
                _body.angularVelocity = Vector3.zero;
            }

            ApplyColor(color);

            if (_trail != null)
            {
                _trail.Clear();
                _trail.emitting = true;
                // ★ 每次发射用当前子弹 color 刷新 colorGradient（头端 alpha=0.95 亮色 → 尾端 alpha=0）
                Color tc = new Color(color.r / 255f, color.g / 255f, color.b / 255f, 1f);
                Color head = new Color(tc.r, tc.g, tc.b, 0.95f);
                Color tail = new Color(tc.r, tc.g, tc.b, 0f);
                var grad = new Gradient();
                grad.SetKeys(
                    new[] { new GradientColorKey(head, 0f), new GradientColorKey(tail, 1f) },
                    new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.0f, 1f) }
                );
                _trail.colorGradient = grad;
            }
        }

        /// <summary>
        /// 用配置覆盖飞行参数（寿命 / 重力 / 击退力）。
        /// </summary>
        public void Configure(float lifetime, float gravity, float knockbackForce)
        {
            if (lifetime > 0f)
            {
                _lifetime = lifetime;
            }

            if (gravity >= 0f)
            {
                _gravity = gravity;
            }

            if (knockbackForce >= 0f)
            {
                _knockbackForce = knockbackForce;
            }
        }

        /// <summary>
        /// 设为池化模式：回收时只隐藏自身，不销毁（由武器控制器复用）。
        /// </summary>
        public void SetPooled(bool pooled)
        {
            _pooled = pooled;
        }

        /// <summary>
        /// 忽略与指定碰撞体的碰撞（用来避免子弹打到自己）。
        /// </summary>
        public void SetIgnoredColliders(Collider[] colliders)
        {
            if (_collider == null || colliders == null)
            {
                return;
            }

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider other = colliders[i];
                if (other != null && other != _collider)
                {
                    Physics.IgnoreCollision(_collider, other, true);
                }
            }
        }

        /// <summary>
        /// 刷新 _collider 缓存（在 Destroy 旧 Collider + AddComponent 新 Collider 后调用）。
        /// </summary>
        public void RefreshCachedCollider()
        {
            _collider = GetComponent<Collider>();
        }

        /// <summary>
        /// 命中效果入口：根据 _paintDef.effectType 真正执行 6 种颜料玩法。
        /// </summary>
        /// <param name="hitPoint">命中点。</param>
        /// <param name="hitNormal">命中法线。</param>
        /// <param name="hitCollider">被命中的碰撞体。</param>
        public void ApplyEffect(Vector3 hitPoint, Vector3 hitNormal, Collider hitCollider)
        {
            if (hitCollider == null)
            {
                return;
            }

            // 标记：已经由 PaintProjectile 处理过伤害，SimpleAvatarCharacter.OnCollisionEnter 需跳过
            EffectApplied = true;

            float radius = _paintDef != null ? _paintDef.effectRadius : 0f;

            // —— 先判断是否真正命中了存活的 SimpleAvatarCharacter（用于条件化 hitmarker）——
            bool hitAliveAvatar = false;
            var hitAvatar = hitCollider.GetComponentInParent<SimpleAvatarCharacter>();
            if (hitAvatar != null && hitAvatar.IsAlive)
            {
                hitAliveAvatar = true;
            }

            // —— ★ 统一直伤结算：消除蓝/黄/绿/白哑弹 ——
            // Explosion / HeavyKnockback 有专属伤害计算，这里跳过；其他 4 种统一走一次 ApplyDamage
            string effectType = _paintDef != null ? _paintDef.effectType : null;
            if (hitAliveAvatar && effectType != "Explosion" && effectType != "HeavyKnockback")
            {
                // 方向：子弹 Direction 或 hitNormal 反方向，给一个合理的击退向量
                Vector3 basicPush = Direction.sqrMagnitude > 1e-6f ? Direction * (_knockbackForce * 2.2f)
                    : -hitNormal * (_knockbackForce * 2.2f);
                basicPush += Vector3.up * (_knockbackForce * 0.9f);

                hitAvatar.ApplyDamage(
                    Damage,
                    _currentColor,
                    basicPush,
                    string.IsNullOrEmpty(AttackerName) ? "Player" : AttackerName);
            }

            // —— 基础击退（所有颜料都有的击退，子弹飞行方向）——
            Rigidbody targetRb = hitCollider.GetComponent<Rigidbody>();
            if (targetRb != null && !targetRb.isKinematic)
            {
                Vector3 pushDirection = Direction.sqrMagnitude > 1e-6f ? Direction : -hitNormal;
                // 派对强化！击退 + 更猛上抛（让对手飞起来）
                Vector3 push = pushDirection * (_knockbackForce * 2.2f) + Vector3.up * (_knockbackForce * 0.9f);
                targetRb.AddForce(push, ForceMode.Impulse);
                PaintBlast.Audio.SimpleAudioBootstrap.PlayKnockback();
            }

            // —— 玩家受击：直接给 FirstPersonPlayerController 扣血 ——
            var hitPlayer = hitCollider.GetComponentInParent<FirstPersonPlayerController>();
            if (hitPlayer != null)
            {
                hitPlayer.ApplyDamage(Damage, transform.position);
            }

            // —— 6 种颜料玩法（effectType 已在上面声明）——
            switch (effectType)
            {
                case "Explosion":
                    ApplyExplosion(hitPoint, radius, hitPlayer != null);
                    break;

                case "IceSurface":
                    ApplyIceSurface(hitPoint, radius, hitPlayer);
                    break;

                case "BouncePad":
                    ApplyBouncePad(hitPoint, radius, hitPlayer);
                    break;

                case "CorrosionDot":
                    ApplyCorrosionDot(hitPoint, radius, hitPlayer);
                    break;

                case "HeavyKnockback":
                    ApplyHeavyKnockback(hitPoint, hitCollider, radius);
                    break;

                case "EraseFloorTile":
                    ApplyEraseFloorTile(hitPoint, radius);
                    break;
            }

            // HUD 命中反馈：只有真正命中存活的 SimpleAvatarCharacter 时才闪红叉
            // （打墙、打地板、打自己都不触发）
            if (hitAliveAvatar)
            {
                GameFrontendHUD.TriggerHitmarker();
            }
            // 注意：命中日志已移除 —— 高射速下每次命中的字符串拼接会产生 GC 尖刺，
            // 开发期如需调试可在 PaintVfxManager 里观察 PlayImpactBurst 触发。
        }

        // —— 爆炸：范围伤害 + 派对级击退 ——
        private void ApplyExplosion(Vector3 hitPoint, float radius, bool hitPlayer)
        {
            if (radius <= 0f) return;

            int hitCount = Physics.OverlapSphereNonAlloc(hitPoint, radius, _overlapBuf);
            for (int i = 0; i < hitCount; i++)
            {
                var c = _overlapBuf[i];
                if (c == null) continue;

                var avatar = c.GetComponentInParent<SimpleAvatarCharacter>();
                if (avatar != null && avatar.IsAlive)
                {
                    float dist = Vector3.Distance(hitPoint, avatar.transform.position);
                    float t = Mathf.Clamp01(dist / radius);
                    float dmg = Damage * (1f - t);
                    // 派对强化！击退翻 3 倍 + 更猛上抛（3~8m 弹飞效果）
                    float kbMag = (_knockbackForce * 3f + 12f) * (1f - t * 0.4f);
                    Vector3 kb = (avatar.transform.position - hitPoint).normalized * kbMag
                                 + Vector3.up * (kbMag * 0.85f); // 高抛，让对手飞出去
                    avatar.ApplyDamage(dmg, _currentColor, kb, string.IsNullOrEmpty(AttackerName) ? "Player" : AttackerName);
                }

                var fpPlayer = c.GetComponentInParent<FirstPersonPlayerController>();
                if (fpPlayer != null && fpPlayer.IsAlive)
                {
                    float dist = Vector3.Distance(hitPoint, fpPlayer.transform.position);
                    float t = Mathf.Clamp01(dist / radius);
                    float dmg = Damage * (1f - t);
                    fpPlayer.ApplyDamage(dmg, hitPoint);
                    // 派对强化玩家也被飞起来（但玩家自身后坐力保持极稳，所以只给 AddImpulse，不给 recoil）
                    fpPlayer.AddImpulse((fpPlayer.transform.position - hitPoint).normalized * 22f + Vector3.up * 16f);
                }

                Rigidbody rb = c.GetComponentInParent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddExplosionForce(60f, hitPoint, radius, 1.5f, ForceMode.Impulse);
                }
            }
        }

        // —— 钴蓝冰面：生成持续 7 秒发光冰蓝色滑冰区 ——
        private void ApplyIceSurface(Vector3 hitPoint, float radius, FirstPersonPlayerController hitPlayer)
        {
            // ★ 生成持续 7 秒的冰面区域（直径 5.5m，半透明发光冰蓝）
            float zoneRadius = Mathf.Max(radius * 1.8f, 2.75f);
            Color32 iceColor = new Color32(0, 180, 255, 200);
            PaintZoneEffect.Spawn(PaintZoneEffect.ZoneType.IceSurface, hitPoint, zoneRadius, iceColor);

            // 即时：玩家被直接命中时立即降低摩擦
            if (hitPlayer != null)
            {
                hitPlayer.SetGroundFriction(0.15f);
            }

            // 范围内 AI 立刻打滑减速（0.8s 后恢复由 Zone 维持）
            int iceCount = Physics.OverlapSphereNonAlloc(hitPoint, zoneRadius, _overlapBuf);
            for (int i = 0; i < iceCount; i++)
            {
                var col = _overlapBuf[i];
                var ai = col.GetComponentInParent<SimpleAvatarCharacter>();
                if (ai != null && ai.IsAlive)
                {
                    ai.ApplyCorrosionSlow(0.4f, 0.8f); // 0.8 秒临时减速，让玩家感受瞬间打滑
                }
            }
        }

        // —— 明黄蹦床：生成持续 7 秒发光黄色临时蹦床垫 ——
        private void ApplyBouncePad(Vector3 hitPoint, float radius, FirstPersonPlayerController hitPlayer)
        {
            // ★ 生成持续 7 秒的临时蹦床（直径 3.2m，明黄 + 脉冲圆环视觉）
            float zoneRadius = Mathf.Max(radius * 1.6f, 1.6f);
            Color32 bounceColor = new Color32(0xFF, 0xCC, 0x00, 0xFF);
            PaintZoneEffect.Spawn(PaintZoneEffect.ZoneType.BouncePad, hitPoint, zoneRadius, bounceColor);

            // 即时：范围内玩家/AI 立刻被弹飞（也作为"直接命中"的手感反馈）
            int bncCount = Physics.OverlapSphereNonAlloc(hitPoint, zoneRadius + 0.5f, _overlapBuf);
            for (int i = 0; i < bncCount; i++)
            {
                var col = _overlapBuf[i];
                var fp = col.GetComponentInParent<FirstPersonPlayerController>();
                if (fp != null && fp.IsAlive)
                {
                    fp.AddImpulse(Vector3.up * 13.5f);
                    continue;
                }
                var ai = col.GetComponentInParent<SimpleAvatarCharacter>();
                if (ai != null && ai.IsAlive)
                {
                    var motor = ai.GetComponent<AvatarCombatMotor>();
                    if (motor != null) motor.ApplyKnockback(Vector3.up * 13.5f);
                }
            }
        }

        // —— 翠绿腐蚀：命中后 DoT 协程 + 减速 + 地面留毒贴花（协程挂在受击目标自身，不挂弹丸）——
        private void ApplyCorrosionDot(Vector3 hitPoint, float radius, FirstPersonPlayerController hitPlayer)
        {
            // ★ 地面留毒贴花（持续 7 秒）
            Color32 poisonColor = new Color32(80, 200, 60, 180);
            PaintZoneEffect.Spawn(PaintZoneEffect.ZoneType.PoisonDecal, hitPoint, Mathf.Max(radius * 1.5f, 2f), poisonColor);

            // 即时伤害
            if (hitPlayer != null)
            {
                hitPlayer.ApplyDamage(Damage * 0.6f, gameObject);
                hitPlayer.ApplyTempSlow(0.7f, 2.5f);
                // DoT 协程挂在玩家自身（不要挂在即将 SetActive(false) 的弹丸上）
                hitPlayer.StartCorrosionDot(2f, 0.5f, 2.5f);
            }

            // 范围腐蚀 AI 假人
            int corCount = Physics.OverlapSphereNonAlloc(hitPoint, radius * 1.2f, _overlapBuf);
            for (int i = 0; i < corCount; i++)
            {
                var col = _overlapBuf[i];
                var ai = col.GetComponentInParent<SimpleAvatarCharacter>();
                if (ai != null && ai.IsAlive)
                {
                    ai.ApplyCorrosionSlow(0.5f, 2.5f);  // 减速效果真正传递到 AI 移动
                    ai.StartCorrosionDot(2f, 0.6f, 3f);  // DoT 协程挂在 AI 自身
                }
            }
        }

        // —— 炭黑重击：派对级直线推飞（方向 = 子弹飞行 Direction）——
        private void ApplyHeavyKnockback(Vector3 hitPoint, Collider hitCollider, float radius)
        {
            Vector3 kbDir = Direction.sqrMagnitude > 1e-6f ? Direction : -hitCollider.transform.forward;
            // 派对强化！直线推飞冲量 * 2.5 + 更高上抛（让对手直接飞擂台边缘）
            Vector3 impulse = kbDir * ((_knockbackForce + 20f) * 2.5f) + Vector3.up * ((_knockbackForce + 20f) * 0.9f);

            var avatar = hitCollider.GetComponentInParent<SimpleAvatarCharacter>();
            if (avatar != null)
            {
                avatar.ApplyDamage(Damage * 1.5f, _currentColor, impulse, string.IsNullOrEmpty(AttackerName) ? "Player" : AttackerName);
            }

            var fpPlayer = hitCollider.GetComponentInParent<FirstPersonPlayerController>();
            if (fpPlayer != null)
            {
                fpPlayer.AddImpulse(impulse);
            }

            Rigidbody rb = hitCollider.GetComponentInParent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.AddForce(impulse * 1.5f, ForceMode.Impulse);
            }
        }

        // —— 纯白橡皮擦：擦除可破坏地板 + 敌方地面特效（冰面/蹦床/毒池）——
        private void ApplyEraseFloorTile(Vector3 hitPoint, float radius)
        {
            // ★ 地板擦除半径取 max(radius, 2.6f)，确保实际效果更明显
            float eraseRadius = Mathf.Max(radius, 2.6f);

            if (_gridCache == null)
            {
                _gridCache = FindObjectOfType<DestructibleFloorGrid>();
            }

            if (_gridCache != null)
            {
                _gridCache.EraseTilesInRadius(hitPoint, eraseRadius);
            }

            // ★ 同时擦除范围内所有 PaintZoneEffect（蓝冰面 / 黄蹦床 / 绿毒池）
            float zoneEraseRadius = Mathf.Max(radius, 3.0f);
            int zoneCount = Physics.OverlapSphereNonAlloc(hitPoint, zoneEraseRadius, _overlapBuf);
            for (int i = 0; i < zoneCount; i++)
            {
                var col = _overlapBuf[i];
                if (col == null) continue;
                var zone = col.GetComponentInParent<PaintZoneEffect>();
                if (zone != null)
                {
                    Destroy(zone.gameObject);
                }
            }
        }

        /// <summary>
        /// 命中效果（Collision 入口）。
        /// </summary>
        public void ApplyEffect(Collision collision)
        {
            if (collision == null)
            {
                return;
            }

            Vector3 hitPoint = transform.position;
            Vector3 hitNormal = Vector3.up;
            if (collision.contacts != null && collision.contacts.Length > 0)
            {
                hitPoint = collision.contacts[0].point;
                hitNormal = collision.contacts[0].normal;
            }

            ApplyEffect(hitPoint, hitNormal, collision.collider);

            if (_trail != null) _trail.emitting = false;

            var mgr = PaintVfxManager.Instance;
            if (mgr != null)
            {
                string effectType = _paintDef != null ? _paintDef.effectType : null;
                mgr.PlayImpactBurst(hitPoint, hitNormal, _currentColor, effectType);
                mgr.SpawnSplatterDecal(hitPoint, hitNormal, _currentColor, _paintDef != null ? _paintDef.effectRadius * 0.1f : 0.18f);
            }
        }

        #endregion

        #region 内部工具

        /// <summary>给弹丸上色（用 MaterialPropertyBlock，避免实例化材质产生垃圾）。</summary>
        private void ApplyColor(Color32 color)
        {
            if (_renderer == null || _propertyBlock == null)
            {
                return;
            }

            Color linear = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            _propertyBlock.Clear();
            _propertyBlock.SetColor("_BaseColor", linear);
            _propertyBlock.SetColor("_Color", linear);
            _renderer.SetPropertyBlock(_propertyBlock);
        }

        /// <summary>寿命到 / 命中后回收自身。</summary>
        private void Expire()
        {
            if (_expired)
            {
                return;
            }

            _expired = true;

            if (_body != null)
            {
                _body.velocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }

            if (_pooled)
            {
                gameObject.SetActive(false);
                return;
            }

            Destroy(gameObject);
        }

        #endregion
    }
}
