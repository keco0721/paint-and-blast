using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PaintBlast.Core;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 颜料地面特效区域：冰面 / 蹦床垫 / 毒液贴花。
    /// 持续 7 秒后自动销毁。触发方式：PaintProjectile.ApplyEffect() 命中时 Spawn。
    /// 所有特效对玩家和 AI 小团子都生效。
    /// </summary>
    public class PaintZoneEffect : MonoBehaviour
    {
        public enum ZoneType { IceSurface, BouncePad, PoisonDecal }

        public ZoneType Type;
        public float Duration = 7f;
        public float Radius = 3f;
        public float BounceImpulse = 13.5f;
        public float IceFrictionMultiplier = 0.15f;   // 摩擦系数降到 15%（打滑刹不住）
        public float KnockbackMultiplierOnIce = 2.0f; // 冰面上受击击退翻倍
        public Color32 ZoneColor = new Color32(0, 180, 255, 180);

        private Transform _visualRoot;
        private MeshRenderer _floorCircleRenderer;
        private MeshRenderer _edgeRingRenderer;
        private Collider[] _cachedColliders;
        private float _pulseTimer;

        // —— 全局数量上限（防 WebGL 卡顿）——
        private const int MaxZones = 12;
        private static Queue<PaintZoneEffect> _activeZones = new Queue<PaintZoneEffect>();

        // —— 蹦床防抖：同一目标 0.35s 内只触发一次弹跳 ——
        private readonly Dictionary<int, float> _bounceCooldowns = new Dictionary<int, float>();
        private const float BounceDebounce = 0.35f;

        // —— 生成入口（PaintProjectile 命中时调用）——

        public static PaintZoneEffect Spawn(ZoneType type, Vector3 position, float radius, Color32 color)
        {
            var go = new GameObject("PaintZone_" + type);
            // ★ 修复：从 0.02f 抬高到 0.08f（厚度 0.08f 防被地板/地形纹理吞掉）
            go.transform.position = new Vector3(position.x, position.y + 0.08f, position.z);

            var zone = go.AddComponent<PaintZoneEffect>();
            zone.Type = type;
            zone.Radius = radius;
            zone.ZoneColor = color;

            // —— 全局数量上限管控 ——
            _activeZones.Enqueue(zone);
            while (_activeZones.Count > MaxZones)
            {
                var old = _activeZones.Dequeue();
                if (old != null && old.gameObject != null)
                {
                    Object.Destroy(old.gameObject);
                }
            }

            switch (type)
            {
                case ZoneType.IceSurface:
                    zone.Duration = 7f;
                    zone.BuildIceVisual(color);
                    break;
                case ZoneType.BouncePad:
                    zone.Duration = 7f;
                    zone.BuildBounceVisual(color);
                    break;
                case ZoneType.PoisonDecal:
                    zone.Duration = 7f;
                    zone.BuildPoisonVisual(color);
                    break;
            }

            return zone;
        }

        private void OnDestroy()
        {
            // —— 从全局队列中安全移除 ——
            if (_activeZones.Count == 0) return;
            var newQueue = new Queue<PaintZoneEffect>();
            foreach (var z in _activeZones)
            {
                if (z == this) continue;          // 跳过自己
                if (z != null && z.gameObject != null) newQueue.Enqueue(z);
            }
            _activeZones = newQueue;
        }

        // —— 生命周期 ——

        private void Update()
        {
            float dt = Time.deltaTime;

            // 脉冲动画（蹦床和冰面有）
            _pulseTimer += dt;
            if (_visualRoot != null && (Type == ZoneType.BouncePad || Type == ZoneType.IceSurface))
            {
                float pulse = 1f + 0.08f * Mathf.Sin(_pulseTimer * 6f);
                _visualRoot.localScale = new Vector3(pulse, 1f, pulse);
            }

            Duration -= dt;

            // —— 蹦床防抖：清理过期的冷却 ——
            if (Type == ZoneType.BouncePad && _bounceCooldowns.Count > 0)
            {
                var keys = new List<int>(_bounceCooldowns.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    int k = keys[i];
                    float rem = _bounceCooldowns[k] - dt;
                    if (rem <= 0f) _bounceCooldowns.Remove(k);
                    else _bounceCooldowns[k] = rem;
                }
            }

            if (Duration <= 0f) Destroy(gameObject);
        }

        private void OnTriggerEnter(Collider other)
        {
            ApplyTo(other, enter: true);
        }

        private void OnTriggerStay(Collider other)
        {
            // 冰面和毒区需要持续生效
            if (Type == ZoneType.IceSurface || Type == ZoneType.PoisonDecal)
                ApplyTo(other, enter: false);
        }

        // —— 特效逻辑 ——

        private void ApplyTo(Collider other, bool enter)
        {
            if (other == null) return;

            // 玩家
            var fpPlayer = other.GetComponentInParent<FirstPersonPlayerController>();
            if (fpPlayer != null && fpPlayer.IsAlive)
            {
                switch (Type)
                {
                    case ZoneType.IceSurface:
                        // ★ 计时器模式：每次 Stay 都刷新 0.15s，不再用 enter ? 0.15 : 1f 反复重置
                        fpPlayer.RefreshIceState(0.15f);
                        break;
                    case ZoneType.BouncePad:
                        TryBounceTarget(fpPlayer.GetInstanceID(), () => fpPlayer.AddImpulse(Vector3.up * BounceImpulse));
                        break;
                    case ZoneType.PoisonDecal:
                        // ★ 毒池扣血从 2f/s 提高到 10f/s（之前太弱等于没有）
                        fpPlayer.ApplyDamage(10f * Time.deltaTime, transform.position);
                        break;
                }
                return;
            }

            // AI 小团子
            var avatar = other.GetComponentInParent<SimpleAvatarCharacter>();
            if (avatar != null && avatar.IsAlive)
            {
                switch (Type)
                {
                    case ZoneType.IceSurface:
                        avatar.RefreshIceState(0.15f);
                        break;
                    case ZoneType.BouncePad:
                        var motor = avatar.GetComponent<AvatarCombatMotor>();
                        if (motor != null)
                            TryBounceTarget(avatar.GetInstanceID(), () => motor.ApplyKnockback(Vector3.up * BounceImpulse));
                        break;
                    case ZoneType.PoisonDecal:
                        // ★ AI 团子毒池同步 10f/s（之前太弱 2f/s）
                        avatar.ApplyDamage(10f * Time.deltaTime, ZoneColor, Vector3.zero, Type.ToString());
                        break;
                }
            }
        }

        // —— 蹦床防抖：同一 instanceID 0.35s 内只弹一次 ——
        private void TryBounceTarget(int id, System.Action bounceAction)
        {
            if (_bounceCooldowns.TryGetValue(id, out float cd) && cd > 0f) return;
            _bounceCooldowns[id] = BounceDebounce;
            bounceAction();
        }

        // —— 视觉构建 ——

        private void BuildIceVisual(Color32 color)
        {
            var root = new GameObject("IceVisuals");
            root.transform.SetParent(transform, false);
            _visualRoot = root.transform;

            // 冰面圆盘（半透明发光冰蓝）—— 纯视觉，移除 Collider
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            floor.name = "IceFloor";
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = Vector3.zero;
            floor.transform.localScale = new Vector3(Radius * 2f, 0.06f, Radius * 2f);
            ReplaceCylinderCollider(floor);

            var floorMr = floor.GetComponent<MeshRenderer>();
            var mat = SafeMaterialFactory.CreateTransparentMaterial("PaintZone_Ice");
            if (mat != null)
            {
                mat.SetColor("_BaseColor", new Color(color.r / 255f, color.g / 255f, color.b / 255f, 0.55f));
                floorMr.sharedMaterial = mat;
            }
            _floorCircleRenderer = floorMr;

            // —— ★ 触发器改挂在独立子物体 Trigger 上，localScale = Vector3.one ——
            var trigger = new GameObject("Trigger");
            trigger.transform.SetParent(root.transform, false);
            trigger.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            trigger.transform.localScale = Vector3.one;
            var sphereCol = trigger.AddComponent<SphereCollider>();
            sphereCol.isTrigger = true;
            sphereCol.radius = Radius;  // ★ 世界半径严格等于 Radius，不再被 localScale 放大
        }

        private void BuildBounceVisual(Color32 color)
        {
            var root = new GameObject("BounceVisuals");
            root.transform.SetParent(transform, false);
            _visualRoot = root.transform;

            // 蹦床垫圆盘（明黄色 + 明显边框）—— 纯视觉，移除 Collider
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pad.name = "BouncePad";
            pad.transform.SetParent(root.transform, false);
            pad.transform.localPosition = Vector3.zero;
            pad.transform.localScale = new Vector3(Radius * 2f, 0.12f, Radius * 2f);
            ReplaceCylinderCollider(pad);

            var padMr = pad.GetComponent<MeshRenderer>();
            var mat = SafeMaterialFactory.CreateLitMaterial("PaintZone_Bounce");
            if (mat != null)
            {
                mat.SetColor("_BaseColor", new Color(color.r / 255f, color.g / 255f, color.b / 255f, 1f));
                padMr.sharedMaterial = mat;
            }

            // 脉冲环（稍小一圈）—— 纯视觉
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "PulseRing";
            ring.transform.SetParent(root.transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.07f, 0f);
            ring.transform.localScale = new Vector3(Radius * 1.4f, 0.01f, Radius * 1.4f);
            ReplaceCylinderCollider(ring);
            var ringMr = ring.GetComponent<MeshRenderer>();
            var ringMat = SafeMaterialFactory.CreateTransparentMaterial("PaintZone_BounceRing");
            if (ringMat != null)
            {
                ringMat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.4f));
                ringMr.sharedMaterial = ringMat;
            }
            _edgeRingRenderer = ringMr;

            // —— ★ 触发器改挂在独立子物体 Trigger 上，localScale = Vector3.one ——
            var trigger = new GameObject("Trigger");
            trigger.transform.SetParent(root.transform, false);
            trigger.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            trigger.transform.localScale = Vector3.one;
            var sphereCol = trigger.AddComponent<SphereCollider>();
            sphereCol.isTrigger = true;
            sphereCol.radius = Radius;  // ★ 世界半径严格等于 Radius
        }

        private void BuildPoisonVisual(Color32 color)
        {
            var root = new GameObject("PoisonVisuals");
            root.transform.SetParent(transform, false);
            _visualRoot = root.transform;

            // 毒液贴花（半透明绿）—— 纯视觉，移除 Collider
            var decal = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            decal.name = "PoisonDecal";
            decal.transform.SetParent(root.transform, false);
            decal.transform.localPosition = Vector3.zero;
            decal.transform.localScale = new Vector3(Radius * 2f, 0.02f, Radius * 2f);
            ReplaceCylinderCollider(decal);

            var decalMr = decal.GetComponent<MeshRenderer>();
            var mat = SafeMaterialFactory.CreateTransparentMaterial("PaintZone_Poison");
            if (mat != null)
            {
                mat.SetColor("_BaseColor", new Color(color.r / 255f, color.g / 255f, color.b / 255f, 0.6f));
                decalMr.sharedMaterial = mat;
            }

            // —— ★ 触发器改挂在独立子物体 Trigger 上，localScale = Vector3.one ——
            var trigger = new GameObject("Trigger");
            trigger.transform.SetParent(root.transform, false);
            trigger.transform.localPosition = new Vector3(0f, 0.1f, 0f);
            trigger.transform.localScale = Vector3.one;
            var sphereCol = trigger.AddComponent<SphereCollider>();
            sphereCol.isTrigger = true;
            sphereCol.radius = Radius;  // ★ 世界半径严格等于 Radius
        }

        // —— 工具：换掉 Cylinder 自带的 CapsuleCollider ——

        private static void ReplaceCylinderCollider(GameObject go)
        {
            if (go == null) return;
            var capsule = go.GetComponent<CapsuleCollider>();
            if (capsule != null) Object.Destroy(capsule);
            var existingMC = go.GetComponent<MeshCollider>();
            if (existingMC != null) Object.Destroy(existingMC);
        }
    }
}
