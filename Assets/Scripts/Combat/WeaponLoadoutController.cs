using System.Collections;
using UnityEngine;
using PaintBlast.Audio;
using PaintBlast.Core;
using PaintBlast.Weapon;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PaintBlast.Combat
{
    /// <summary>
    /// 四槽位武器管理器 + 检视动画控制器（Legacy Input、零 GC 帧循环）：
    /// - Slot 1 Primary 主枪 / 2 AirBlower 空气炮 / 3 Melee 滚筒刷 / 4 Grenade 颜料雷；
    /// - Q 键快切上一个槽位，鼠标滚轮循环切换；
    /// - 切枪 0.22s 抬出回弹动画；
    /// - 空气炮：锥形气流 + 强力击退（240m 天空画城可直接吹下悬崖）；
    /// - 滚筒刷：+15% 移速、大范围横扫涂地 + 击退。
    /// </summary>
    public class WeaponLoadoutController : MonoBehaviour
    {
        public enum Slot { Primary = 1, AirBlower = 2, Melee = 3, Grenade = 4 }

        [Header("预制体（空则程序化生成占位）")]
        [SerializeField] private GameObject _customMeleePrefab;
        [SerializeField] private GameObject _customGrenadePrefab;

        [Header("引用（自动查找）")]
        [SerializeField] private Transform _weaponHolder;
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private FirstPersonPlayerController _playerController;
        [SerializeField] private PaintWeaponController _paintWeapon;
        [SerializeField] private Transform _primaryVisualRoot;
        [SerializeField] private Transform _airBlowerVisualRoot;   // ★ 新增
        [SerializeField] private Transform _meleeVisualRoot;       // Knife 改名为 Melee
        [SerializeField] private Transform _grenadeVisualRoot;

        // ── 运行时状态 ──
        private Slot _currentSlot;
        private Slot _prevSlot;
        private float _meleeCooldownEnd;
        private float _airBlowerCooldownEnd;   // ★ 新增：空气炮 1.1s 冷却

        // 切枪动画状态（零 GC 计时器驱动）
        private float _switchAnimTimer;
        private const float SwitchAnimDur = 0.22f;
        private bool _switchAnimActive => _switchAnimTimer > 0f;

        // 检视动画状态
        private enum InspectState { None, PrimaryRising, PrimaryFlipping, PrimaryReturning, MeleeSpin, MeleeFlip, MeleeReturn, GrenadePulse, GrenadeReturn }
        private InspectState _inspectState = InspectState.None;
        private float _inspectTimer;
        private float _inspectDuration;
        private Quaternion _inspectStartRot;
        private Vector3 _inspectStartPos;
        private Transform _inspectTarget;

        // 近战判定缓存
        private Collider[] _meleiOverlapBuf = new Collider[32];

        // ★ 空气炮击退碰撞缓存
        private Collider[] _blowerOverlapBuf = new Collider[64];

        // ── Unity 生命周期 ──
        private void Awake()
        {
            CacheRefs();
            EnsureProgrammaticPrefabs();
            ShowSlot(Slot.Primary);
        }

        private void CacheRefs()
        {
            if (_playerController == null) _playerController = GetComponentInParent<FirstPersonPlayerController>();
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
            if (_weaponHolder == null && _mainCamera != null)
            {
                Transform wh = _mainCamera.transform.Find("WeaponHolder");
                if (wh != null) _weaponHolder = wh;
            }
            if (_weaponHolder == null && _playerController != null)
            {
                Transform wh = _playerController.transform.Find("WeaponHolder");
                if (wh != null) _weaponHolder = wh;
            }
            if (_paintWeapon == null)
            {
                _paintWeapon = GetComponentInParent<PaintWeaponController>();
                if (_paintWeapon == null && _weaponHolder != null)
                {
                    _paintWeapon = _weaponHolder.GetComponentInParent<PaintWeaponController>();
                }
            }

            if (_primaryVisualRoot == null)
            {
                if (_paintWeapon != null)
                {
                    var mf = _paintWeapon.GetComponentInChildren<MeshFilter>();
                    if (mf != null) _primaryVisualRoot = mf.transform;
                }
                if (_primaryVisualRoot == null && _weaponHolder != null) _primaryVisualRoot = _weaponHolder;
            }

            if (_primaryVisualRoot == _weaponHolder && _weaponHolder != null)
            {
                var mfOnHolder = _weaponHolder.GetComponent<MeshFilter>();
                var mrOnHolder = _weaponHolder.GetComponent<MeshRenderer>();
                if ((mfOnHolder != null || mrOnHolder != null) && _weaponHolder.childCount > 0)
                {
                    var primarySlot = new GameObject("PrimarySlot").transform;
                    primarySlot.SetParent(_weaponHolder, false);
                    primarySlot.localPosition = Vector3.zero;
                    primarySlot.localRotation = Quaternion.identity;
                    primarySlot.localScale = Vector3.one;
                    if (mfOnHolder != null) { mfOnHolder.transform.SetParent(primarySlot, false); mfOnHolder.transform.localPosition = Vector3.zero; mfOnHolder.transform.localRotation = Quaternion.identity; }
                    if (mrOnHolder != null) { mrOnHolder.transform.SetParent(primarySlot, false); mrOnHolder.transform.localPosition = Vector3.zero; mrOnHolder.transform.localRotation = Quaternion.identity; }
                    _primaryVisualRoot = primarySlot;
                }
            }
        }

        private void EnsureProgrammaticPrefabs()
        {
            if (_weaponHolder == null) return;
            Transform root = _weaponHolder;

            // ★ 空气炮（喇叭口造型，2 槽）
            var blowerRoot = new GameObject("AirBlowerSlot").transform;
            blowerRoot.SetParent(root, false);
            blowerRoot.localPosition = new Vector3(0.03f, -0.05f, 0.02f);
            blowerRoot.localRotation = Quaternion.Euler(-8f, -5f, 0f);
            BuildDefaultAirBlower(blowerRoot.gameObject);
            _airBlowerVisualRoot = blowerRoot;
            _airBlowerVisualRoot.gameObject.SetActive(false);

            // ★ 滚筒刷（替代 Knife，3 槽）
            if (_customMeleePrefab == null)
            {
                var meleeRoot = new GameObject("MeleeSlot").transform;
                meleeRoot.SetParent(root, false);
                meleeRoot.localPosition = new Vector3(0.02f, -0.04f, 0.05f);
                meleeRoot.localRotation = Quaternion.Euler(30f, -15f, 0f);
                BuildDefaultMeleeBrush(meleeRoot.gameObject);
                _meleeVisualRoot = meleeRoot;
            }
            else
            {
                var inst = Instantiate(_customMeleePrefab, root);
                inst.name = "MeleeSlot";
                inst.transform.localPosition = new Vector3(0.02f, -0.04f, 0.05f);
                inst.transform.localRotation = Quaternion.Euler(30f, -15f, 0f);
                _meleeVisualRoot = inst.transform;
            }
            if (_meleeVisualRoot != null) _meleeVisualRoot.gameObject.SetActive(false);

            // 手雷（4 槽）
            if (_customGrenadePrefab == null)
            {
                var grRoot = new GameObject("GrenadeSlot").transform;
                grRoot.SetParent(root, false);
                grRoot.localPosition = new Vector3(0.06f, -0.06f, 0.04f);
                grRoot.localRotation = Quaternion.Euler(90f, 0f, 0f);
                BuildDefaultGrenade(grRoot.gameObject);
                _grenadeVisualRoot = grRoot;
            }
            else
            {
                var inst = Instantiate(_customGrenadePrefab, root);
                inst.name = "GrenadeSlot";
                inst.transform.localPosition = new Vector3(0.06f, -0.06f, 0.04f);
                inst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                _grenadeVisualRoot = inst.transform;
            }
            if (_grenadeVisualRoot != null) _grenadeVisualRoot.gameObject.SetActive(false);
        }

        // ── 程序化构建新武器 ──

        private static void BuildDefaultAirBlower(GameObject root)
        {
            var lit = GetLitMat();
            // 握把
            var grip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            grip.name = "Grip"; Destroy(grip.GetComponent<Collider>());
            grip.transform.SetParent(root.transform, false);
            grip.transform.localScale = new Vector3(0.025f, 0.1f, 0.025f);
            grip.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            SetColor(grip.GetComponent<MeshRenderer>(), new Color32(0x3A, 0x3A, 0x3A, 0xFF));
            // 喇叭口（截锥用两个 Cube 模拟）
            var neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            neck.name = "Neck"; Destroy(neck.GetComponent<Collider>());
            neck.transform.SetParent(root.transform, false);
            neck.transform.localScale = new Vector3(0.04f, 0.08f, 0.04f);
            neck.transform.localPosition = new Vector3(0f, 0f, 0f);
            SetColor(neck.GetComponent<MeshRenderer>(), new Color32(0xAA, 0xAA, 0xBB, 0xFF));
            var bell = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bell.name = "Bell"; Destroy(bell.GetComponent<Collider>());
            bell.transform.SetParent(root.transform, false);
            bell.transform.localScale = new Vector3(0.08f, 0.06f, 0.08f);
            bell.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            SetColor(bell.GetComponent<MeshRenderer>(), new Color32(0x66, 0xCC, 0xFF, 0xFF));
            ApplyMaterialToChildren(root, lit);
        }

        private static void BuildDefaultMeleeBrush(GameObject root)
        {
            var lit = GetLitMat();
            // 手柄
            var handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            handle.name = "Handle"; Destroy(handle.GetComponent<Collider>());
            handle.transform.SetParent(root.transform, false);
            handle.transform.localScale = new Vector3(0.02f, 0.02f, 0.22f);
            handle.transform.localPosition = new Vector3(0f, 0f, -0.1f);
            SetColor(handle.GetComponent<MeshRenderer>(), new Color32(0x8B, 0x5A, 0x2B, 0xFF));
            // 滚筒（圆柱）
            var roller = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            roller.name = "Roller"; Destroy(roller.GetComponent<Collider>());
            roller.transform.SetParent(root.transform, false);
            roller.transform.localScale = new Vector3(0.05f, 0.08f, 0.05f);
            roller.transform.localPosition = new Vector3(0f, 0f, 0.15f);
            SetColor(roller.GetComponent<MeshRenderer>(), new Color32(0xFF, 0x69, 0xB4, 0xFF));
            // 刷毛环
            var fur = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fur.name = "Fur"; Destroy(fur.GetComponent<Collider>());
            fur.transform.SetParent(root.transform, false);
            fur.transform.localScale = new Vector3(0.06f, 0.09f, 0.06f);
            fur.transform.localPosition = new Vector3(0f, 0f, 0.15f);
            SetColor(fur.GetComponent<MeshRenderer>(), new Color32(0xFF, 0x14, 0x55, 0xFF));
            ApplyMaterialToChildren(root, lit);
        }

        private static void BuildDefaultGrenade(GameObject root)
        {
            var lit = GetLitMat();
            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Body"; Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(0.06f, 0.1f, 0.06f);
            body.transform.localPosition = new Vector3(0f, 0f, 0f);
            SetColor(body.GetComponent<MeshRenderer>(), new Color32(0xFF, 0x3C, 0x8A, 0xFF));
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cap.name = "Cap"; Destroy(cap.GetComponent<Collider>());
            cap.transform.SetParent(root.transform, false);
            cap.transform.localScale = new Vector3(0.045f, 0.02f, 0.045f);
            cap.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            SetColor(cap.GetComponent<MeshRenderer>(), new Color32(0x11, 0x11, 0x11, 0xFF));
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Ring"; Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(root.transform, false);
            ring.transform.localScale = new Vector3(0.04f, 0.04f, 0.04f);
            ring.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            SetColor(ring.GetComponent<MeshRenderer>(), new Color32(0xDD, 0xDD, 0xDD, 0xFF));
            ApplyMaterialToChildren(root, lit);
        }

        private static void ApplyMaterialToChildren(GameObject root, Material material)
        {
            if (root == null || material == null) return;
            MeshRenderer[] renderers = root.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) renderers[i].sharedMaterial = material;
        }

        private static Material GetLitMat() => SafeMaterialFactory.CreateLitMaterial("_ProceduralMat");

        private static void SetColor(Renderer r, Color32 c)
        {
            if (r == null) return;
            var pb = new MaterialPropertyBlock();
            pb.SetColor("_BaseColor", new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            pb.SetColor("_Color", new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            r.SetPropertyBlock(pb);
        }

        // ── 主循环 ──
        private void Update()
        {
            if (!CanHandleCombatInput()) return;

            HandleSlotSwitch();
            HandleInspect();
            HandlePrimaryFireToggle();
            HandleAirBlower();   // ★ 新增
            HandleMeleeAttack();
            HandleGrenadeThrow();

            UpdateSwitchAnimation();   // ★ 新增：0.22s 抬出回弹
            UpdateInspectAnimation();
        }

        private bool CanHandleCombatInput()
        {
            if (_playerController != null) return _playerController.InputEnabled;
            return Cursor.lockState == CursorLockMode.Locked;
        }

        private void HandleSlotSwitch()
        {
            // Q 键快切上一个槽位
            if (Input.GetKeyDown(KeyCode.Q)) { ShowSlot(_prevSlot); return; }
            // 鼠标滚轮循环
            float scroll = Input.GetAxisRaw("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f)
            {
                int cur = (int)_currentSlot;
                int next = scroll > 0f ? cur + 1 : cur - 1;
                if (next < 1) next = 4;
                if (next > 4) next = 1;
                ShowSlot((Slot)next);
                return;
            }
            // 数字键 1-4
            if (Input.GetKeyDown(KeyCode.Alpha1)) ShowSlot(Slot.Primary);
            else if (Input.GetKeyDown(KeyCode.Alpha2)) ShowSlot(Slot.AirBlower);
            else if (Input.GetKeyDown(KeyCode.Alpha3)) ShowSlot(Slot.Melee);
            else if (Input.GetKeyDown(KeyCode.Alpha4) || Input.GetKeyDown(KeyCode.G)) ShowSlot(Slot.Grenade);
        }

        private void ShowSlot(Slot slot)
        {
            if (_currentSlot == slot) return;
            _prevSlot = _currentSlot;
            _currentSlot = slot;
            _inspectState = InspectState.None;
            _switchAnimTimer = SwitchAnimDur;  // 触发 0.22s 切枪动画

            if (_primaryVisualRoot != null) _primaryVisualRoot.gameObject.SetActive(false);
            if (_airBlowerVisualRoot != null) _airBlowerVisualRoot.gameObject.SetActive(false);
            if (_meleeVisualRoot != null) _meleeVisualRoot.gameObject.SetActive(false);
            if (_grenadeVisualRoot != null) _grenadeVisualRoot.gameObject.SetActive(false);

            // PaintWeaponController.enabled：只有 Primary 槽才开火
            if (_paintWeapon != null) _paintWeapon.enabled = (slot == Slot.Primary);

            switch (slot)
            {
                case Slot.Primary:
                    if (_primaryVisualRoot != null) _primaryVisualRoot.gameObject.SetActive(true);
                    {
                        float speedMul = 1f;
                        var stats = WeaponStatsCalculator.LatestWeaponStats;
                        if (stats != null && stats.MoveSpeedMultiplier > 0f) speedMul = Mathf.Max(0.2f, stats.MoveSpeedMultiplier);
                        if (_playerController != null) _playerController.SetMoveSpeedMultiplier(speedMul);
                    }
                    break;
                case Slot.AirBlower:
                    if (_airBlowerVisualRoot != null) _airBlowerVisualRoot.gameObject.SetActive(true);
                    if (_playerController != null) _playerController.SetMoveSpeedMultiplier(1f);  // 无移速惩罚
                    break;
                case Slot.Melee:
                    if (_meleeVisualRoot != null) _meleeVisualRoot.gameObject.SetActive(true);
                    if (_playerController != null) _playerController.SetMoveSpeedMultiplier(1.15f);  // ★ +15% 移速
                    break;
                case Slot.Grenade:
                    if (_grenadeVisualRoot != null) _grenadeVisualRoot.gameObject.SetActive(true);
                    if (_playerController != null) _playerController.SetMoveSpeedMultiplier(1f);
                    break;
            }
        }

        // ★ 切枪 0.22s 抬出回弹动画（只有 MeleeSlot 有视觉位置偏移）
        private void UpdateSwitchAnimation()
        {
            if (!_switchAnimActive || _meleeVisualRoot == null) return;
            _switchAnimTimer -= Time.deltaTime;
            float t = 1f - _switchAnimTimer / SwitchAnimDur;
            // 先向上抬出 0.08m，然后回弹 0.03m 再归位
            float y = Mathf.Sin(t * Mathf.PI) * 0.08f - Mathf.Sin(t * Mathf.PI * 2f) * 0.03f;
            Vector3 lp = _meleeVisualRoot.localPosition;
            lp.y += y * 0.3f;  // 轻柔幅度
            _meleeVisualRoot.localPosition = lp;
        }

        private void HandlePrimaryFireToggle() { /* PaintWeaponController 自己处理 */ }

        // ★ 空气炮：锥形击退
        private void HandleAirBlower()
        {
            if (_currentSlot != Slot.AirBlower) return;
            if (!Input.GetMouseButtonDown(0)) return;
            if (Time.time < _airBlowerCooldownEnd) return;

            _airBlowerCooldownEnd = Time.time + 1.1f;
            SimpleAudioBootstrap.PlayKnifeSlash();  // 临时用短音效
            // 锥形（90° 扇形 × 6m）OverlapSphere + 点积判断
            Vector3 origin = _mainCamera != null ? _mainCamera.transform.position : transform.position + Vector3.up * 0.6f;
            Vector3 dir = _mainCamera != null ? _mainCamera.transform.forward : transform.forward;
            int count = Physics.OverlapSphereNonAlloc(origin + dir * 3f, 6f, _blowerOverlapBuf);
            for (int i = 0; i < count; i++)
            {
                var c = _blowerOverlapBuf[i];
                if (c == null) continue;
                var avatar = c.GetComponentInParent<SimpleAvatarCharacter>();
                if (avatar == null) continue;
                Vector3 toTarget = (avatar.transform.position - origin).normalized;
                float dot = Vector3.Dot(toTarget, dir);
                if (dot > 0.25f)  // ~75° 扇形内
                {
                    Vector3 knock = dir * 14f + Vector3.up * 2.5f;  // 强力击退 + 轻微上抛
                    avatar.ApplyDamage(6f, new Color32(0xAA, 0xDD, 0xFF, 0xFF), knock, attackerName: "Player");
                }
            }
        }

        // ── 滚筒刷近战挥砍 ──
        private void HandleMeleeAttack()
        {
            if (_currentSlot != Slot.Melee) return;
            if (!Input.GetMouseButtonDown(0)) return;
            if (Time.time < _meleeCooldownEnd) return;

            _meleeCooldownEnd = Time.time + 0.45f;  // 滚筒刷冷却略长
            PlayMeleeBrushAnimation();
            DoMeleeDamage();
        }

        private void PlayMeleeBrushAnimation()
        {
            if (_meleeVisualRoot == null) return;
            _inspectTarget = _meleeVisualRoot;
            _inspectStartRot = _meleeVisualRoot.localRotation;
            _inspectStartPos = _meleeVisualRoot.localPosition;
            _inspectTimer = 0f;
            _inspectDuration = 0.45f;
            _inspectState = InspectState.MeleeSpin;
        }

        private void DoMeleeDamage()
        {
            SimpleAudioBootstrap.PlayKnifeSlash();
            Vector3 origin = transform.position + Vector3.up * 0.6f;
            Vector3 forward = transform.forward;
            Vector3 center = origin + forward * 1.2f;

            int hitCount = Physics.OverlapSphereNonAlloc(center, 2.6f, _meleiOverlapBuf);
            var hitSet = new System.Collections.Generic.HashSet<SimpleAvatarCharacter>();
            for (int i = 0; i < hitCount; i++)
            {
                var c = _meleiOverlapBuf[i];
                if (c == null) continue;
                var avatar = c.GetComponentInParent<SimpleAvatarCharacter>();
                if (avatar == null || !hitSet.Add(avatar)) continue;
                Vector3 dir = (avatar.transform.position - transform.position).normalized;
                Vector3 knockback = dir * 8f + Vector3.up * 3f;
                avatar.ApplyDamage(45f, new Color32(0xFF, 0x14, 0x55, 0xFF), knockback, attackerName: "Player");
            }
        }

        // ── 手雷投掷 ──
        private void HandleGrenadeThrow()
        {
            if (_currentSlot != Slot.Grenade) return;
            if (!Input.GetMouseButtonDown(0)) return;
            if (!PaintGrenadeProjectile.IsReady()) return;

            Vector3 origin = _mainCamera != null
                ? _mainCamera.transform.position + _mainCamera.transform.forward * 0.3f
                : transform.position + transform.forward * 0.5f;
            Vector3 dir = _mainCamera != null ? _mainCamera.transform.forward : transform.forward;

            PaintGrenadeProjectile.Throw(origin, dir, new Color32(0xFF, 0x3C, 0x8A, 0xFF), "Explosion");
            ShowSlot(Slot.Primary);
        }

        // ── 检视触发 ──
        private void HandleInspect()
        {
            if (_inspectState != InspectState.None) return;
            if (!Input.GetKeyDown(KeyCode.F)) return;

            switch (_currentSlot)
            {
                case Slot.Primary:
                    if (_primaryVisualRoot == null) return;
                    _inspectTarget = _primaryVisualRoot; _inspectStartRot = _primaryVisualRoot.localRotation;
                    _inspectStartPos = _primaryVisualRoot.localPosition; _inspectTimer = 0f; _inspectDuration = 2.0f;
                    _inspectState = InspectState.PrimaryRising; break;
                case Slot.Melee:
                    if (_meleeVisualRoot == null) return;
                    _inspectTarget = _meleeVisualRoot; _inspectStartRot = _meleeVisualRoot.localRotation;
                    _inspectStartPos = _meleeVisualRoot.localPosition; _inspectTimer = 0f; _inspectDuration = 1.2f;
                    _inspectState = InspectState.MeleeSpin; break;
                case Slot.Grenade:
                    if (_grenadeVisualRoot == null) return;
                    _inspectTarget = _grenadeVisualRoot; _inspectStartRot = _grenadeVisualRoot.localRotation;
                    _inspectStartPos = _grenadeVisualRoot.localPosition; _inspectTimer = 0f; _inspectDuration = 1.0f;
                    _inspectState = InspectState.GrenadePulse; break;
            }
        }

        // ── 检视动画驱动（Knife → Melee 重命名，逻辑完全保留） ──
        private void UpdateInspectAnimation()
        {
            if (_inspectState == InspectState.None || _inspectTarget == null) return;
            _inspectTimer += Time.deltaTime;
            float t = Mathf.Clamp01(_inspectTimer / _inspectDuration);
            float ease = EaseInOutSine(t);

            switch (_inspectState)
            {
                case InspectState.PrimaryRising:
                    if (t < 0.3f)
                    {
                        float u = t / 0.3f;
                        _inspectTarget.localPosition = _inspectStartPos + new Vector3(0f, 0.12f, 0.08f) * u;
                        _inspectTarget.localRotation = _inspectStartRot * Quaternion.Euler(-25f * u, 0f, 0f);
                    }
                    else { _inspectTimer = 0f; _inspectDuration = 1.2f; _inspectState = InspectState.PrimaryFlipping; }
                    break;
                case InspectState.PrimaryFlipping:
                    _inspectTarget.localRotation = _inspectStartRot * Quaternion.Euler(-25f, Mathf.Sin(t * Mathf.PI * 2f) * 35f, 0f);
                    _inspectTarget.localPosition = _inspectStartPos + new Vector3(0f, 0.12f, 0.08f);
                    if (t >= 1f) { _inspectTimer = 0f; _inspectDuration = 0.5f; _inspectState = InspectState.PrimaryReturning; }
                    break;
                case InspectState.PrimaryReturning:
                    _inspectTarget.localPosition = Vector3.Lerp(_inspectStartPos + new Vector3(0f, 0.12f, 0.08f), _inspectStartPos, ease);
                    _inspectTarget.localRotation = Quaternion.Lerp(_inspectStartRot * Quaternion.Euler(-25f, 0f, 0f), _inspectStartRot, ease);
                    if (t >= 1f) { _inspectState = InspectState.None; _inspectTarget.localPosition = _inspectStartPos; _inspectTarget.localRotation = _inspectStartRot; }
                    break;
                case InspectState.MeleeSpin:
                    if (t < 0.7f)
                    {
                        float u = t / 0.7f;
                        _inspectTarget.localRotation = _inspectStartRot * Quaternion.Euler(0f, 0f, 720f * u);
                        _inspectTarget.localPosition = _inspectStartPos + new Vector3(0.04f * Mathf.Sin(u * Mathf.PI), 0.06f * u, 0f);
                    }
                    else { _inspectTimer = 0f; _inspectDuration = 0.3f; _inspectState = InspectState.MeleeFlip; }
                    break;
                case InspectState.MeleeFlip:
                    _inspectTarget.localRotation = _inspectStartRot * Quaternion.Euler(180f * ease, 0f, 0f);
                    _inspectTarget.localPosition = _inspectStartPos + new Vector3(0.04f, 0.06f - 0.02f * ease, 0f);
                    if (t >= 1f) { _inspectTimer = 0f; _inspectDuration = 0.2f; _inspectState = InspectState.MeleeReturn; }
                    break;
                case InspectState.MeleeReturn:
                    _inspectTarget.localRotation = Quaternion.Lerp(_inspectStartRot * Quaternion.Euler(180f, 0f, 0f), _inspectStartRot, ease);
                    _inspectTarget.localPosition = Vector3.Lerp(_inspectStartPos + new Vector3(0.04f, 0.04f, 0f), _inspectStartPos, ease);
                    if (t >= 1f) { _inspectState = InspectState.None; _inspectTarget.localPosition = _inspectStartPos; _inspectTarget.localRotation = _inspectStartRot; }
                    break;
                case InspectState.GrenadePulse:
                    float sway = Mathf.Sin(t * Mathf.PI * 4f) * 8f;
                    _inspectTarget.localRotation = _inspectStartRot * Quaternion.Euler(sway, sway * 0.5f, 0f);
                    _inspectTarget.localPosition = _inspectStartPos + new Vector3(0f, Mathf.Sin(t * Mathf.PI * 4f) * 0.015f, 0f);
                    if (t >= 1f) { _inspectState = InspectState.None; _inspectTarget.localPosition = _inspectStartPos; _inspectTarget.localRotation = _inspectStartRot; }
                    break;
            }
        }

        private static float EaseInOutSine(float t) => -(Mathf.Cos(Mathf.PI * t) - 1f) * 0.5f;

#if UNITY_EDITOR
        [MenuItem("PaintBlast/Add Weapon Loadout & Inspect")]
        private static void AddToPlayer()
        {
            var player = FindObjectOfType<FirstPersonPlayerController>();
            if (player == null) { Debug.LogError("[WeaponLoadout] 场景里没有 FirstPersonPlayerController。"); return; }
            var comp = player.GetComponent<WeaponLoadoutController>();
            if (comp == null) comp = player.gameObject.AddComponent<WeaponLoadoutController>();
            Transform holder = null;
            Transform cam = player.transform.Find("Main Camera");
            if (cam == null) cam = player.transform.Find("MainCamera");
            if (cam != null) holder = cam.Find("WeaponHolder");
            if (holder == null) holder = player.transform.Find("WeaponHolder");
            var so = new SerializedObject(comp);
            so.FindProperty("_weaponHolder").objectReferenceValue = holder;
            so.FindProperty("_mainCamera").objectReferenceValue = cam != null ? cam.GetComponent<Camera>() : null;
            so.FindProperty("_playerController").objectReferenceValue = player;
            so.ApplyModifiedProperties();
            Selection.activeGameObject = player.gameObject;
            Debug.Log("[WeaponLoadout] 已挂载到 " + player.name);
        }
#endif
    }
}
