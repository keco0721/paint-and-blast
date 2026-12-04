using UnityEngine;
using PaintBlast.Core;

namespace PaintBlast.Combat
{
    [RequireComponent(typeof(SimpleAvatarCharacter))]
    [RequireComponent(typeof(CharacterController))]
    public class AvatarCombatMotor : MonoBehaviour
    {
        public enum AvatarBehavior { PatrolTarget, CombatBot }

        [Header("行为")]
        public AvatarBehavior Behavior = AvatarBehavior.PatrolTarget;
        public float MoveSpeed = 2.5f;
        public float StrafeSpeed = 2.0f;
        public float PatrolRange = 3f;
        public float FireInterval = 1.5f;
        public float FireDamage = 15f;
        public float BulletSpeed = 20f;

        private SimpleAvatarCharacter _avatar;
        private CharacterController _cc;
        private Transform _player;
        private Vector3 _origin;
        private Vector3 _velocity;
        private Vector3 _knockback;
        private float _nextFireTime;
        private float _hitFlashTimer;
        private Color _origBodyColor = Color.white;
        private MaterialPropertyBlock _bodyProp;
        private float _limbPhase;
        private float _moveSpeedMultiplier = 1f;

        // Start 缓存四肢 Transform —— UpdateLimbAnim 不再每帧 transform.Find 递归查找
        private Transform _bodyTransform;
        private Transform _leftFoot, _rightFoot, _leftHand, _rightHand;

        private static Material _s_BulletMat;
        private static Material _s_BulletTrailMat;
        private static MaterialPropertyBlock _s_BulletPb;

        private Coroutine _tempSlowRoutine;

        // —— 冰面状态计时器（PaintZoneEffect → SimpleAvatarCharacter → 这里）——
        private float _iceTimer;
        public bool IsOnIce => _iceTimer > 0f;
        public void RefreshIceState(float duration) { if (duration > _iceTimer) _iceTimer = duration; }

        private void Awake()
        {
            _avatar = GetComponent<SimpleAvatarCharacter>();
            _cc = GetComponent<CharacterController>();
            if (_cc == null) _cc = gameObject.AddComponent<CharacterController>();
            // 2 头身糯米团子：CharacterController 匹配 Collider
            _cc.height = 1.5f;
            _cc.radius = 0.4f;
            _cc.center = new Vector3(0f, 0.75f, 0f);
            _cc.stepOffset = 0.3f;
            _origin = transform.position;
            _limbPhase = Random.value * Mathf.PI * 2f;
        }

        private void Start()
        {
            _player = GameObject.Find("Player") != null ? GameObject.Find("Player").transform : null;
            if (_player == null)
            {
                var fpc = FindObjectOfType<PaintBlast.Combat.FirstPersonPlayerController>();
                if (fpc != null) _player = fpc.transform;
            }

            // 一次性缓存四肢 Transform —— 现在角色都挂在 VisualRoot 下
            if (_avatar != null && _avatar.VisualRoot != null)
            {
                var vr = _avatar.VisualRoot;
                _bodyTransform = vr.Find("Body");
                _leftFoot = vr.Find("FootLeft");
                _rightFoot = vr.Find("FootRight");
                _leftHand = vr.Find("HandLeft");
                _rightHand = vr.Find("HandRight");
            }
        }

        private void Update()
        {
            // —— 冰面计时器递减 ——
            if (_iceTimer > 0f) _iceTimer -= Time.deltaTime;

            ApplyKnockbackDecay();

            if (!_avatar.IsAlive)
            {
                // 死亡门控：立刻停动停火，跳过动画
                _cc.Move(Vector3.zero);
                return;
            }

            float dt = Time.deltaTime;

            // 重力贴地
            if (_cc.isGrounded)
                _velocity.y = -2f;
            else
                _velocity.y -= 20f * dt;

            Vector3 move = Vector3.zero;
            Vector3 facing = transform.forward;

            if (Behavior == AvatarBehavior.PatrolTarget)
            {
                PatrolLogic(ref move, ref facing);
            }
            else
            {
                CombatBotLogic(ref move, ref facing);
                TryFire();
            }

            // —— 出圈惩罚：站在安全区外 → 持续向外推 + 持续掉血 ——
            ApplySafeZonePenalty();

            // 合成：移动意图 + 击退外力
            Vector3 finalMove = (move + _knockback) * dt + Vector3.up * _velocity.y * dt;
            _cc.Move(finalMove);

            if (move.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(facing);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, 10f * dt);
            }

            // 跑步动画（正弦摆动）
            _limbPhase += dt * 8f;
            UpdateLimbAnim(move.sqrMagnitude > 0.1f);

            // 同步果冻形变状态给 VisualRoot（走路企鹅摇摆、挨打形变、呼吸都在 SimpleAvatarCharacter.UpdateVisualJelly）
            if (_avatar != null) _avatar.SetJellyState(move.sqrMagnitude > 0.1f, _cc.isGrounded);

            // ★ 程序化骨骼驱动：每帧同步归一化移速 + 贴地 + 垂直速度
            if (_avatar != null)
            {
                float maxSpeed = 6.0f;
                float normSpd = Mathf.Clamp01(move.magnitude / maxSpeed);
                _avatar.SetLocomotionState(normSpd, _cc.isGrounded, _velocity.y);
            }

            // 闪白
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                ApplyBodyFlash(_hitFlashTimer > 0f);
            }

            // ★ 掉出场地（深渊判定 y<-14f）
            if (_avatar != null && transform.position.y < -14f)
            {
                // 归因判定：4 秒内 LastAttackerName 有效 → 归击退；否则归自己掉出
                bool recentAttack = !string.IsNullOrEmpty(_avatar.LastAttackerName)
                    && (Time.time - _avatar.LastHitTime) < 4f;
                SimpleAvatarCharacter.FellOffReason reason = recentAttack
                    ? SimpleAvatarCharacter.FellOffReason.KnockbackAttributed
                    : SimpleAvatarCharacter.FellOffReason.FallOff;
                string attacker = recentAttack ? _avatar.LastAttackerName : null;
                SimpleAvatarCharacter.RaiseFellOffArena(_avatar.PlayerName, attacker, reason);
                RespawnAtOrigin();
            }
        }

        private void RespawnAtOrigin()
        {
            // ★ 统一安全区动态空降复活（RoundFlowController.GetSafeRespawnPosition 会：
            //   取当前安全区半径 → 中心内环随机选点 → Raycast 确认稳固地面 → 返回 hit.point+up*1.2f）
            Vector3 respawnPos = RoundFlowController.GetSafeRespawnPosition();

            _cc.enabled = false;
            transform.position = respawnPos;
            ResetAllVelocities();
            _cc.enabled = true;
            _hitFlashTimer = 0f;
            ApplyBodyFlash(false);
            _outOfZoneDamageTimer = 0f;

            // 强制复活（SimpleAvatarCharacter 可能正在 RespawnRoutine 里躺着）
            if (_avatar != null && !_avatar.IsAlive)
            {
                _avatar.enabled = true; // 让 RespawnRoutine 继续跑；如果已经没 Coroutine 了也算兜底
            }
        }

        /// <summary>
        /// ★ 公共入口：清空 AI 所有速度分量（击退 / 重力 / 外力），供 SimpleAvatarCharacter.RespawnRoutine 复活后调用。
        /// </summary>
        public void ResetAllVelocities()
        {
            _velocity = Vector3.zero;
            _knockback = Vector3.zero;
        }

        private void PatrolLogic(ref Vector3 move, ref Vector3 facing)
        {
            float t = Time.time * 0.5f;
            float xOff = Mathf.Sin(t) * PatrolRange;
            Vector3 targetX = _origin + Vector3.right * xOff;
            Vector3 to = targetX - transform.position;
            to.y = 0f;

            if (to.sqrMagnitude > 0.05f)
            {
                facing = Mathf.Sin(t) >= 0f ? Vector3.right : Vector3.left;
                move = facing * MoveSpeed * _moveSpeedMultiplier;
            }

            // 防穿墙：移动后若被挡住则反向
            if (_cc.collisionFlags.HasFlag(CollisionFlags.Sides))
            {
                facing = -facing;
                move = facing * MoveSpeed * _moveSpeedMultiplier;
                _origin = new Vector3(transform.position.x, _origin.y, _origin.z);
            }
        }

        private void CombatBotLogic(ref Vector3 move, ref Vector3 facing)
        {
            if (_player == null) { PatrolLogic(ref move, ref facing); return; }

            Vector3 toPlayer = _player.position - transform.position;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude < 0.001f) return;

            facing = toPlayer.normalized;

            // 面向玩家做左右拉枪横移
            float strafe = Mathf.Sin(Time.time * 1.5f);
            Vector3 right = Vector3.Cross(Vector3.up, facing);
            move = right * strafe * StrafeSpeed * _moveSpeedMultiplier;

            // 防穿墙
            if (_cc.collisionFlags.HasFlag(CollisionFlags.Sides))
            {
                move = -move;
            }
        }

        private void TryFire()
        {
            if (_player == null || Time.time < _nextFireTime) return;

            Vector3 muzzle = transform.position + Vector3.up * 1.2f;
            Vector3 toPlayer = _player.position + Vector3.up * 1.4f - muzzle;
            if (toPlayer.sqrMagnitude < 0.5f) return;

            Vector3 dir = toPlayer.normalized;
            // ★ 关键修复：射线起点前移 0.9m 出自身胶囊体（胶囊半径 ~0.45m），避免首下命中自己
            Vector3 rayStart = muzzle + dir * 0.9f;
            float rayDist = Mathf.Max(0.1f, toPlayer.magnitude - 0.9f);

            // 视线检测：无墙体遮挡才开枪（同时过滤自身子物体）
            bool blocked = false;
            RaycastHit hit;
            if (Physics.Raycast(rayStart, dir, out hit, rayDist))
            {
                // ★ 忽略所有自己身上的碰撞体（自身胶囊 + HeadNode + 武器挂点等）
                if (hit.collider != null && hit.collider.transform.IsChildOf(transform))
                {
                    // 跳过自身：视为空遮挡，继续
                }
                else
                {
                    // 命中玩家 → 允许开火
                    var hitPlayer = hit.collider.GetComponentInParent<FirstPersonPlayerController>();
                    if (hitPlayer != null)
                    {
                        // 看见玩家 → 允许开火
                    }
                    else
                    {
                        // 命中友方队友 → 不开火
                        var hitAvatar = hit.collider.GetComponentInParent<SimpleAvatarCharacter>();
                        if (hitAvatar != null && hitAvatar.TeamId == _avatar.TeamId)
                        {
                            blocked = true;
                        }
                        else
                        {
                            // 墙体或其他遮挡
                            blocked = true;
                        }
                    }
                }
            }

            if (blocked)
            {
                _nextFireTime = Time.time + 0.2f;
                return;
            }

            float yaw = Random.Range(-5f, 5f);
            float pitch = Random.Range(-3f, 3f);
            dir = Quaternion.Euler(pitch, yaw, 0f) * dir;

            // ★ 生成点同样前移 0.9m（与射线起点一致）
            Vector3 spawnPos = muzzle + dir * 0.9f;
            SpawnBullet(spawnPos, dir);

            // ── 开火瞬间：咬牙开火表情 + 枪口闪光球 ──
            if (_avatar != null)
            {
                _avatar.SetExpression(AnimeExpressionType.Fire, 0.25f);
                // ★ 程序化骨骼角色同步叠加 0.18s 上半身后坐力后仰（不影响下半身跑动）
                _avatar.TriggerFireRecoil();
            }
            SpawnMuzzleFlash(spawnPos);

            _nextFireTime = Time.time + FireInterval + Random.Range(-0.2f, 0.2f);
        }

        private void SpawnBullet(Vector3 muzzle, Vector3 dir)
        {
            if (_s_BulletMat == null)
            {
                // Unlit 发光子弹：保证 100m 外也能一眼看清（不会被阴影/光照吃掉）
                _s_BulletMat = SafeMaterialFactory.CreateUnlitMaterial("MotorBulletUnlit");
            }
            if (_s_BulletPb == null)
            {
                _s_BulletPb = new MaterialPropertyBlock();
            }

            var teamColor = _avatar.TeamId == 2
                ? new Color32(0x00, 0x7A, 0xFF, 0xFF)
                : new Color32(0xFF, 0x3B, 0x30, 0xFF);
            Color bulletColor = new Color(teamColor.r / 255f, teamColor.g / 255f, teamColor.b / 255f, 1f);

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "AvatarBullet";
            go.transform.position = muzzle;
            go.transform.localScale = Vector3.one * 0.36f;

            // ★ 修复：TrailRenderer 用 Sprites/Default（WebGL URP/Unlit 不渲染顶点色渐变）
            // 并按队色设置 colorGradient：头端亮色 → 尾端透明
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.22f;
            trail.minVertexDistance = 0.03f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.24f), new Keyframe(1f, 0.03f));
            trail.textureMode = LineTextureMode.Tile;
            trail.sortingOrder = 6;
            var trailMat = new Material(Shader.Find("Sprites/Default"));
            trailMat.SetFloat("_Mode", 3f); trailMat.SetInt("_SrcBlend", 5); trailMat.SetInt("_DstBlend", 10); trailMat.SetInt("_ZWrite", 0);
            trailMat.DisableKeyword("_ALPHATEST_ON"); trailMat.EnableKeyword("_ALPHABLEND_ON"); trailMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            trailMat.renderQueue = 3000;
            trail.sharedMaterial = trailMat;
            // 红队红渐变 / 蓝队蓝渐变（亮色 → 透明）
            Color trailHead = new Color(bulletColor.r, bulletColor.g, bulletColor.b, 0.95f);
            Color trailTail = new Color(bulletColor.r, bulletColor.g, bulletColor.b, 0f);
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(trailHead, 0f), new GradientColorKey(trailTail, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.0f, 1f) }
            );
            trail.colorGradient = grad;
            trail.emitting = true;

            var proj = go.AddComponent<PaintBlast.Combat.PaintProjectile>();
            proj.Initialize(dir * BulletSpeed, teamColor, null, FireDamage);
            proj.AttackerName = _avatar.PlayerName;

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && _s_BulletMat != null)
            {
                mr.sharedMaterial = _s_BulletMat;
            }
            _s_BulletPb.Clear();
            _s_BulletPb.SetColor("_BaseColor", bulletColor);
            _s_BulletPb.SetColor("_Color", bulletColor);
            mr.SetPropertyBlock(_s_BulletPb);

            // ★ 关键修复：不再 Destroy+AddComponent（Destroy 延迟生效会拿错旧 Collider）
            // 直接复用球体自带的 SphereCollider
            var sphereCol = go.GetComponent<SphereCollider>();
            if (sphereCol != null)
            {
                sphereCol.isTrigger = false;
                proj.RefreshCachedCollider();

                var selfCols = _avatar.GetComponentsInChildren<Collider>();
                if (selfCols != null && selfCols.Length > 0)
                    proj.SetIgnoredColliders(selfCols);
            }
        }

        /// <summary>枪口开火闪光球（0.55m 亮黄/队色 Unlit 球，0.08s 内自动缩小销毁）。</summary>
        private void SpawnMuzzleFlash(Vector3 muzzle)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "AvatarMuzzleFlash";
            go.transform.position = muzzle;
            go.transform.localScale = Vector3.one * 0.55f;

            var cols = go.GetComponents<Collider>();
            for (int i = 0; i < cols.Length; i++) if (cols[i] != null) Destroy(cols[i]);

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                var mat = SafeMaterialFactory.CreateUnlitMaterial("MuzzleFlashUnlit");
                if (mat != null)
                {
                    mr.sharedMaterial = mat;
                    var pb = new MaterialPropertyBlock();
                    Color fc = _avatar != null && _avatar.TeamId == 2
                        ? new Color32(0x00, 0x7A, 0xFF, 0xFF)
                        : new Color32(0xFF, 0xDD, 0x55, 0xFF);
                    pb.SetColor("_BaseColor", new Color(fc.r / 255f, fc.g / 255f, fc.b / 255f, 1f));
                    pb.SetColor("_Color", new Color(fc.r / 255f, fc.g / 255f, fc.b / 255f, 1f));
                    mr.SetPropertyBlock(pb);
                }
            }
            StartCoroutine(MuzzleFlashRoutine(go));
        }

        private System.Collections.IEnumerator MuzzleFlashRoutine(GameObject flash)
        {
            float t = 0f;
            float dur = 0.08f;
            var start = Vector3.one * 0.55f;
            while (t < dur && flash != null)
            {
                t += Time.deltaTime;
                float k = 1f - t / dur;
                flash.transform.localScale = start * k;
                yield return null;
            }
            if (flash != null) Destroy(flash);
        }

        public void ApplyKnockback(Vector3 impulse)
        {
            if (!_avatar.IsAlive) return;

            // ★ 冰面击退放大：水平分量乘 1.8f，让 AI 在冰面上被击中更容易滑飞出去
            if (IsOnIce)
            {
                impulse.x *= 1.8f;
                impulse.z *= 1.8f;
            }

            _knockback += impulse;
            _hitFlashTimer = 0.08f;
            ApplyBodyFlash(true);

            // 挨打触发 Q 弹果冻形变
            _avatar.TriggerBeatJelly();
        }

        /// <summary>蹦床垫 / 机关专用：给一个纯上抛冲量（不混入击退衰减，不闪白，不触发挨打果冻形变）。</summary>
        public void ApplyVerticalLaunch(float upSpeed)
        {
            if (!_avatar.IsAlive) return;
            _velocity.y = upSpeed;
        }

        /// <summary>临时减速：slowFactor ∈ (0,1) 表示减速比例，duration 秒后自动还原。</summary>
        public void ApplyTempSlow(float slowFactor, float duration)
        {
            if (!_avatar.IsAlive) return;
            if (_tempSlowRoutine != null) StopCoroutine(_tempSlowRoutine);
            _tempSlowRoutine = StartCoroutine(TempSlowRoutine(slowFactor, duration));
        }

        private System.Collections.IEnumerator TempSlowRoutine(float slowFactor, float duration)
        {
            float original = _moveSpeedMultiplier;
            _moveSpeedMultiplier *= slowFactor;
            yield return new WaitForSeconds(duration);
            _moveSpeedMultiplier = original;
            _tempSlowRoutine = null;
        }

        private void ApplyKnockbackDecay()
        {
            // 派对娱乐感：击退衰减变慢（2.5f 替代旧 6f），让团子被推出去后能滑得更远
            _knockback = Vector3.Lerp(_knockback, Vector3.zero, Time.deltaTime * 2.5f);
            if (_knockback.sqrMagnitude < 0.01f) _knockback = Vector3.zero;
        }

        // —— 安全区出圈惩罚：站在圈外 → 被向外推 + 快速掉血 ——
        private float _outOfZoneDamageTimer;
        private void ApplySafeZonePenalty()
        {
            var rfc = RoundFlowController.Instance;
            if (rfc == null) return;
            // 圈内不受惩罚（直接返回）
            if (rfc.IsInsideSafeZone(transform.position)) return;

            // 出圈距离越远惩罚越猛（线性放大）
            Vector3 posXZ = new Vector3(transform.position.x, 0f, transform.position.z);
            float distFromCenter = posXZ.magnitude;
            float radius = rfc.CurrentSafeZoneRadius;
            float excess = Mathf.Max(0f, distFromCenter - radius); // 超出距离

            if (excess < 0.01f) return;

            // 向外推力（推飞方向），力度随超出距离增加
            Vector3 outwardDir = posXZ.normalized;
            float pushStrength = 25f + excess * 8f; // 基础 25 N + 每米超距 +8 N
            _knockback += outwardDir * pushStrength * Time.deltaTime;

            // 掉血：站在圈外每秒扣 15HP（超出越多掉越快，最多 40/s）
            if (_avatar != null)
            {
                _outOfZoneDamageTimer += Time.deltaTime;
                float dps = Mathf.Min(40f, 15f + excess * 3f);
                if (_outOfZoneDamageTimer >= 0.25f) // 每 0.25s 扣一次
                {
                    float dmg = dps * _outOfZoneDamageTimer;
                    _outOfZoneDamageTimer = 0f;
                    _avatar.CurrentHealth = Mathf.Max(0f, _avatar.CurrentHealth - dmg);
                    _avatar.RefreshHealthBarPublic(); // 刷新血条
                    if (_avatar.CurrentHealth <= 0f && _avatar.IsAlive)
                    {
                        // ★ 缩圈安全区外掉血致死 → 归 SafeZoneOutside
                        SimpleAvatarCharacter.RaiseFellOffArena(_avatar.PlayerName, "安全区", SimpleAvatarCharacter.FellOffReason.SafeZoneOutside);
                    }
                }
            }
        }

        private void ApplyBodyFlash(bool flashing)
        {
            if (_bodyTransform == null) return;
            var mr = _bodyTransform.GetComponent<MeshRenderer>();
            if (mr == null) return;
            if (_bodyProp == null) _bodyProp = new MaterialPropertyBlock();
            mr.GetPropertyBlock(_bodyProp);
            Color c = flashing ? Color.white : _origBodyColor;
            _bodyProp.SetColor("_BaseColor", c);
            _bodyProp.SetColor("_Color", c);
            mr.SetPropertyBlock(_bodyProp);
        }

        private void UpdateLimbAnim(bool moving)
        {
            if (_avatar == null) return;

            // 用 Start 缓存的四肢 Transform —— 不再每帧 Find 或 FindDeepChild 递归
            Transform leftFoot = _leftFoot;
            Transform rightFoot = _rightFoot;
            Transform leftHand = _leftHand;
            Transform rightHand = _rightHand;

            if (moving)
            {
                float s = Mathf.Sin(_limbPhase);
                float c = Mathf.Cos(_limbPhase);
                if (leftFoot != null) leftFoot.localRotation = Quaternion.Euler(0f, 0f, s * 20f);
                if (rightFoot != null) rightFoot.localRotation = Quaternion.Euler(0f, 0f, -s * 20f);
                if (leftHand != null) leftHand.localRotation = Quaternion.Euler(c * 22f, 0f, 0f);
                if (rightHand != null) rightHand.localRotation = Quaternion.Euler(-c * 22f, 0f, 0f);
            }
            else
            {
                if (leftFoot != null) leftFoot.localRotation = Quaternion.identity;
                if (rightFoot != null) rightFoot.localRotation = Quaternion.identity;
                if (leftHand != null) leftHand.localRotation = Quaternion.identity;
                if (rightHand != null) rightHand.localRotation = Quaternion.identity;
            }
        }

        private static Transform FindDeepChild(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (c.name == name) return c;
                var r = FindDeepChild(c, name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
