using System.Collections.Generic;
using UnityEngine;
using PaintBlast.Core;
using PaintBlast.VFX;
using PaintBlast.UI;
using PaintBlast.Audio;

namespace PaintBlast.Combat
{
    public class PaintGrenadeProjectile : MonoBehaviour
    {
        const int PoolSize = 6;
        const float ExplodeDelay = 1.3f;
        const float ExplosionRadius = 4.5f;
        const float MaxDamage = 65f;
        const float ThrowSpeed = 16f;
        const float UpwardAngle = 10f;
        const float CooldownSeconds = 5f;

        static PaintGrenadeProjectile[] _pool;
        static int _poolCursor;
        static PhysicMaterial _bouncyMat;
        static Collider[] _overlapBuf = new Collider[16];
        static float _cooldownEnd;

        float _spawnTime;
        bool _armed;
        Color32 _paintColor;

        public static bool IsReady() => Time.time >= _cooldownEnd;

        public static void Throw(Vector3 origin, Vector3 direction, Color32 paintColor, string effectType, GameObject customPrefab = null)
        {
            if (!IsReady()) return;
            _cooldownEnd = Time.time + CooldownSeconds;

            SimpleAudioBootstrap.PlayGrenadeThrow();

            EnsurePool(customPrefab);
            var instance = TakeFromPool();
            if (instance == null) return;

            instance.transform.SetPositionAndRotation(origin, Quaternion.identity);
            instance.gameObject.SetActive(true);

            Rigidbody rb = instance.GetComponent<Rigidbody>();
            Vector3 dir = direction.normalized;
            // Unity 左手坐标：绕 +X 正角度让 forward 向上抬（-X 会把手雷砸向脚下）
            dir = Quaternion.Euler(UpwardAngle, 0f, 0f) * dir;
            rb.velocity = dir * ThrowSpeed;
            rb.AddTorque(Random.onUnitSphere * 3f, ForceMode.Impulse);

            var trail = instance.GetComponentInChildren<TrailRenderer>();
            if (trail != null) trail.Clear();

            instance._paintColor = paintColor;
            instance._spawnTime = Time.time;
            instance._armed = true;
        }

        static void EnsurePool(GameObject customPrefab)
        {
            // 切场景 / 退出时 _pool 数组里的 GameObject 可能被 Destroy 变成 fake null，
            // 下次 Throw 访问 _pool[idx].gameObject 会 MissingReferenceException。
            // 扫一遍 pool，有任何失效就整体重建。
            if (_pool != null)
            {
                bool valid = true;
                for (int i = 0; i < PoolSize; i++)
                {
                    if (_pool[i] == null || _pool[i].gameObject == null) { valid = false; break; }
                }
                if (valid) return;
            }

            // 清理旧 pool 残留（fake null 比较不会抛，显式 Destroy 防止幽灵引用）
            if (_pool != null)
            {
                for (int i = 0; i < PoolSize; i++)
                {
                    if (_pool[i] != null && _pool[i].gameObject != null)
                        Object.Destroy(_pool[i].gameObject);
                }
            }

            if (_bouncyMat == null)
            {
                _bouncyMat = new PhysicMaterial("PaintGrenadeBouncy")
                {
                    bounciness = 0.55f,
                    dynamicFriction = 0.4f,
                    staticFriction = 0.4f,
                    bounceCombine = PhysicMaterialCombine.Average
                };
            }
            _pool = new PaintGrenadeProjectile[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                GameObject go = customPrefab != null ? Instantiate(customPrefab) : BuildDefault();
                go.name = "PaintGrenade_Pool_" + i;
                go.SetActive(false);
                _pool[i] = go.GetComponent<PaintGrenadeProjectile>() ?? go.AddComponent<PaintGrenadeProjectile>();
            }
        }

        static PaintGrenadeProjectile TakeFromPool()
        {
            EnsurePool(null); // 确保 pool 有效
            for (int i = 0; i < PoolSize; i++)
            {
                int idx = (_poolCursor + i) % PoolSize;
                // Unity fake null：Destroy 后的对象 == null 会返回 true，不会抛 MissingReferenceException
                if (_pool[idx] != null && _pool[idx].gameObject != null && !_pool[idx].gameObject.activeSelf)
                {
                    _poolCursor = (idx + 1) % PoolSize;
                    return _pool[idx];
                }
            }
            // 兜底：pool 全被占，取最早那个强制复用
            int fbIdx = _poolCursor;
            _poolCursor = (_poolCursor + 1) % PoolSize;
            if (_pool[fbIdx] == null) EnsurePool(null); // 保险
            return _pool[fbIdx];
        }

        static GameObject BuildDefault()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = Vector3.one * 0.12f;

            // 安全工厂：Shader 找不到时返回 null，绝不 new Material(null) 抛 ArgumentNullException
            var mat = SafeMaterialFactory.CreateLitMaterial("GrenadeBody");
            if (mat != null)
            {
                SafeMaterialFactory.ApplyColor(mat, new Color32(0xFF, 0x3C, 0x8A, 0xFF));
                var bodyRenderer = go.GetComponent<MeshRenderer>();
                if (bodyRenderer != null) bodyRenderer.sharedMaterial = mat;
            }

            var sc = go.AddComponent<SphereCollider>();
            sc.radius = 0.12f;
            sc.material = _bouncyMat;

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.useGravity = true;
            rb.drag = 0.02f;
            rb.angularDrag = 0.05f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            var trailGo = new GameObject("Trail");
            trailGo.transform.SetParent(go.transform, false);
            var tr = trailGo.AddComponent<TrailRenderer>();
            tr.time = 0.4f;
            tr.widthCurve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(1f, 0f));
            var tc = new Gradient();
            tc.SetKeys(
                new GradientColorKey[]
                {
                    new GradientColorKey(new Color(1f, 0.24f, 0.54f, 1f), 0f),
                    new GradientColorKey(new Color(1f, 0.24f, 0.54f, 0f), 1f),
                },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.7f, 0f),
                    new GradientAlphaKey(0f, 1f),
                });
            tr.colorGradient = tc;
            if (mat != null) tr.sharedMaterial = mat;
            tr.sortingOrder = 15;

            go.AddComponent<PaintGrenadeProjectile>();
            return go;
        }

        void Update()
        {
            if (!_armed) return;
            if (Time.time - _spawnTime >= ExplodeDelay) Explode();
        }

        void Explode()
        {
            _armed = false;
            Vector3 pos = transform.position;
            bool hitAny = false;

            // 按角色去重：一个 SimpleAvatarCharacter 有 Head/Body/Arm/Leg 7 个子 Collider，
            // 直接遍历会让同一目标吃 7 次伤害。HashSet 保证每个角色只吃一次。
            var hitAvatars = new HashSet<SimpleAvatarCharacter>();
            var hitPlayers = new HashSet<FirstPersonPlayerController>();

            int count = Physics.OverlapSphereNonAlloc(pos, ExplosionRadius, _overlapBuf);
            for (int i = 0; i < count; i++)
            {
                var c = _overlapBuf[i];
                if (c == null) continue;

                var avatar = c.GetComponentInParent<SimpleAvatarCharacter>();
                if (avatar != null && avatar.IsAlive && hitAvatars.Add(avatar))
                {
                    Vector3 toTarget = avatar.transform.position - pos;
                    float dist = toTarget.magnitude;
                    float t = Mathf.Clamp01(dist / ExplosionRadius);
                    float dmg = MaxDamage * (1f - t);
                    Vector3 kb = toTarget.normalized * 12f + Vector3.up * 6f;
                    avatar.ApplyDamage(dmg, _paintColor, kb, attackerName: "Player");
                    hitAny = true;
                    continue;
                }

                var player = c.GetComponentInParent<FirstPersonPlayerController>();
                if (player != null && player.IsAlive && hitPlayers.Add(player))
                {
                    Vector3 toTarget = player.transform.position - pos;
                    float dist = toTarget.magnitude;
                    float t = Mathf.Clamp01(dist / ExplosionRadius);
                    float dmg = MaxDamage * (1f - t) * 0.7f; // 对自己/队友减伤 30%
                    player.ApplyDamage(dmg, pos);
                    player.AddImpulse(toTarget.normalized * 8f + Vector3.up * 4f);
                    hitAny = true;
                    continue;
                }

                var rb = c.GetComponentInParent<Rigidbody>();
                if (rb != null) rb.AddExplosionForce(25f, pos, ExplosionRadius, 0.5f, ForceMode.Impulse);
            }

            if (PaintVfxManager.Instance != null)
            {
                PaintVfxManager.Instance.PlayImpactBurst(pos, Vector3.up, _paintColor, "Explosion");
                SpawnAroundDecals(pos, _paintColor);
            }

            if (hitAny) GameFrontendHUD.TriggerHitmarker();
            SimpleAudioBootstrap.PlayShoot();

            var trail = GetComponentInChildren<TrailRenderer>();
            if (trail != null) trail.Clear();
            gameObject.SetActive(false);
        }

        static void SpawnAroundDecals(Vector3 center, Color32 color)
        {
            Vector3[] dirs =
            {
                Vector3.forward, Vector3.back, Vector3.left, Vector3.right,
                Vector3.up, Vector3.down
            };
            int spawned = 0;
            for (int i = 0; i < dirs.Length && spawned < 3; i++)
            {
                if (Physics.Raycast(center + dirs[i] * 0.2f, dirs[i], out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
                {
                    PaintVfxManager.Instance.SpawnSplatterDecal(hit.point, hit.normal, color, 1.5f);
                    spawned++;
                }
            }
        }
    }
}
