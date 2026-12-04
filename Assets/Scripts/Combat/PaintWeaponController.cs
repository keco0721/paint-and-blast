using UnityEngine;
using PaintBlast.Audio;
using PaintBlast.Canvas;
using PaintBlast.Config;
using PaintBlast.Core;
using PaintBlast.UI;
using PaintBlast.Weapon;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 武器控制器：把玩家画的 2D 画变成一把拿在手里的 3D 体素枪，并负责开火闭环。
    ///
    /// 交互：
    /// - 画板模式下画完（回车 / 点「就这把！」）→ 自动生成 3D 枪并切进战斗模式（锁鼠标）；
    /// - Tab 键在「画板」与「战斗」之间来回切换；
    /// - 战斗模式按住左键按射速开火：发射 <see cref="PaintProjectile"/>，
    ///   同时给玩家施加反向后坐力（巨型红炮能把自己崩飞）；
    /// - 每开一枪随机让枪身边缘剥落 1~2 个像素并刷新模型；
    /// - 易断枪耐久归零 → 调用 <see cref="WeaponFractureHandler.FractureWeapon"/> 震断枪管；
    /// - R 键把枪恢复成刚画完的样子（满像素 + 满耐久），方便反复测试。
    ///
    /// 数值口径：武器系数来自 PaintsConfig.json，后坐力 / 击退来自 CombatConfig.json。
    ///
    /// 性能：Update 内零 GC —— 弹丸走对象池，组件引用全部在 Awake / Start 缓存。
    /// </summary>
    public class PaintWeaponController : MonoBehaviour
    {
        #region 序列化字段

        [Header("引用")]
        [SerializeField] private PaintCanvasUI _canvasUI;
        [SerializeField] private FirstPersonPlayerController _playerController;
        [SerializeField] private Transform _weaponHolder;
        [SerializeField] private MeshFilter _weaponMeshFilter;
        [SerializeField] private MeshRenderer _weaponMeshRenderer;
        [SerializeField] private Material _weaponMaterial;
        [SerializeField] private Camera _aimCamera;
        [SerializeField] private Material _projectileMaterial;

        [Header("弹丸池")]
        [SerializeField] private int _projectilePoolSize = 24;
        [SerializeField] private float _minFireInterval = 0.05f;

        // ★ 配件系统：3D 可视化挂点
        private Transform _attachmentsRoot;

        #endregion

        #region 运行时状态

        /// <summary>当前是否处于战斗模式（对外只读，供 UI / 音频层判断输入语义）。</summary>
        public bool IsBattleMode
        {
            get { return _mode == WeaponMode.Battle; }
        }

        /// <summary>
        /// 配件切换时由 PaintCanvasUI 调用：重新计算 WeaponStats 并刷新 3D 配件可视化。
        /// （不改 Mesh——像素不变，只按新配件属性乘算 + 换 AttachmentsRoot 下的 3D 配件物体）
        /// </summary>
        public void ForceRecalculateStats()
        {
            if (_paintsConfig == null || _currentPixels == null) return;
            _stats = WeaponStatsCalculator.Calculate(_currentPixels, _paintsConfig);
            if (_playerController != null) _playerController.SetMoveSpeedMultiplier(_stats.MoveSpeedMultiplier);
            RebuildAttachmentVisuals();
        }

        private enum WeaponMode
        {
            Drawing,
            Battle
        }

        private const int GridSize = PaintCanvasData.GridSize;
        private const int PixelCount = PaintCanvasData.PixelCount;

        private WeaponMode _mode = WeaponMode.Drawing;

        private byte[] _originalPixels;
        private byte[] _currentPixels;
        private byte[] _backupPixels;
        private int[] _erodibleBuffer;

        private WeaponStats _stats;
        private Mesh _currentMesh;

        private PaintsConfig _paintsConfig;
        private CombatConfig _combatConfig;

        private float _nextFireTime;
        private int _currentDurability;

        private PaintProjectile[] _projectilePool;
        private int _projectileCount;
        private Collider[] _playerColliders;

        private WeaponRecoilMotion _recoilMotion;

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            _paintsConfig = PaintsConfig.Instance;
            _combatConfig = CombatConfig.Instance;
            _backupPixels = new byte[PixelCount];
            _erodibleBuffer = new int[PixelCount];

            if (_weaponHolder == null)
            {
                _weaponHolder = transform;
            }

            _recoilMotion = GetComponentInParent<WeaponRecoilMotion>();
            if (_recoilMotion == null) _recoilMotion = gameObject.AddComponent<WeaponRecoilMotion>();
        }

        private void Start()
        {
            _playerColliders = GetComponentsInChildren<Collider>();

            // 暂停菜单「重新进入画板」→ 切回画板模式（否则点了没反应）
            GameFrontendHUD hud = GameFrontendHUD.Instance;
            if (hud != null)
            {
                hud.OnReenterDrawingRequested += HandleReenterDrawing;
            }

            SwitchMode(WeaponMode.Drawing);
        }

        private void HandleReenterDrawing()
        {
            SwitchMode(WeaponMode.Drawing);
        }

        private void OnEnable()
        {
            if (_canvasUI == null)
            {
                Debug.LogWarning("[PaintWeaponController] 未绑定 PaintCanvasUI，画完不会自动生成武器。", this);
                return;
            }

            _canvasUI.OnWeaponConfirmed += HandleWeaponConfirmed;
        }

        private void OnDisable()
        {
            if (_canvasUI != null)
            {
                _canvasUI.OnWeaponConfirmed -= HandleWeaponConfirmed;
            }
        }

        private void OnDestroy()
        {
            GameFrontendHUD hud = GameFrontendHUD.Instance;
            if (hud != null)
            {
                hud.OnReenterDrawingRequested -= HandleReenterDrawing;
            }

            if (_currentMesh != null)
            {
                Destroy(_currentMesh);
                _currentMesh = null;
            }
        }

        private void Update()
        {
            HandleModeToggle();
            HandleRestore();

            if (_mode == WeaponMode.Battle)
            {
                HandleFiring();
            }
        }

        #endregion

        #region 输入

        /// <summary>Tab 键在「画板」与「战斗」之间切换（封面 / 暂停菜单打开时不响应）。</summary>
        private void HandleModeToggle()
        {
            if (GameFrontendHUD.IsPauseOpen || GameFrontendHUD.IsCoverOpen)
            {
                return;
            }

            if (!Input.GetKeyDown(KeyCode.Tab))
            {
                return;
            }

            if (_mode == WeaponMode.Battle)
            {
                SwitchMode(WeaponMode.Drawing);
                return;
            }

            if (_currentPixels != null)
            {
                SwitchMode(WeaponMode.Battle);
            }
        }

        /// <summary>R 键恢复满像素与满耐久，方便反复测试。</summary>
        private void HandleRestore()
        {
            // 封面 / 暂停 / 玩家输入关闭时都禁止 R
            if (GameFrontendHUD.IsPauseOpen || GameFrontendHUD.IsCoverOpen) return;
            if (_playerController != null && !_playerController.InputEnabled) return;

            if (!Input.GetKeyDown(KeyCode.R))
            {
                return;
            }

            RestoreFullWeapon();
        }

        /// <summary>按住左键按射速开火。</summary>
        private void HandleFiring()
        {
            // 封面 / 暂停 / 玩家输入关闭时禁止开火
            if (GameFrontendHUD.IsPauseOpen || GameFrontendHUD.IsCoverOpen) return;
            if (_playerController != null && !_playerController.InputEnabled) return;

            if (_currentPixels == null || _stats.ValidPixelCount <= 0)
            {
                return;
            }

            if (!Input.GetMouseButton(0))
            {
                return;
            }

            float interval = _stats.FireInterval > 0f ? _stats.FireInterval : _minFireInterval;
            if (Time.time < _nextFireTime)
            {
                return;
            }

            _nextFireTime = Time.time + interval;
            Fire();
        }

        #endregion

        #region 开火

        private void Fire()
        {
            // 事件触发枪声：由真实开火动作调，不再 Update 轮询左键猜测意图
            SimpleAudioBootstrap.PlayShoot();

            Transform muzzleTransform = _weaponMeshFilter != null ? _weaponMeshFilter.transform : _weaponHolder;
            Vector3 muzzlePosition = muzzleTransform != null
                ? muzzleTransform.TransformPoint(_stats.MuzzleLocalPos)
                : transform.position + transform.forward;

            Vector3 aimDirection = GetAimDirection();

            // ★ 鸭嘴喷嘴等配件：PelletCount 循环发射扇形霰弹
            int pelCount = _stats.PelletCount > 0 ? _stats.PelletCount : 1;
            for (int i = 0; i < pelCount; i++)
            {
                Vector3 fireDirection;
                if (pelCount > 1)
                {
                    // 扇形等角散布（规整霰弹）+ 轻微垂直随机
                    float halfSpread = _stats.SpreadDegrees * 0.5f;
                    float t = pelCount == 1 ? 0.5f : (float)i / (pelCount - 1);
                    float yaw = Mathf.Lerp(-halfSpread, halfSpread, t);
                    float pitch = Random.Range(-1f, 1f) * Mathf.Min(halfSpread, 3f);
                    fireDirection = Quaternion.Euler(pitch, yaw, 0f) * aimDirection;
                }
                else
                {
                    fireDirection = ApplySpread(aimDirection, _stats.SpreadDegrees);
                }
                SpawnProjectile(muzzlePosition, fireDirection);
            }

            // 枪身视觉后坐（弹簧 + 镜头上抬 + Sway/Bob 已在 WeaponRecoilMotion.Update 内处理）
            if (_recoilMotion != null) _recoilMotion.TriggerFireRecoil(_stats.RecoilForce * 0.1f);

            // ★ 火箭跳喷口：反向后坐力 × SelfRecoilMultiplier（MiniThruster = 1.8f）
            ApplySelfRecoil(aimDirection);

            // 每枪随机崩掉 1~2 个边缘像素，并刷新模型
            ErodeAndRebuild();

            HandleDurability();
        }

        /// <summary>生成 / 复用一颗弹丸并按当前武器属性初始化。</summary>
        private void SpawnProjectile(Vector3 position, Vector3 direction)
        {
            PaintProjectile projectile = AcquireProjectile();
            if (projectile == null)
            {
                return;
            }

            projectile.transform.position = position;
            projectile.transform.rotation = Quaternion.LookRotation(direction);

            Color32 color = _paintsConfig != null
                ? _paintsConfig.GetColor32ById(_stats.DominantPaintId)
                : new Color32(255, 255, 255, 255);

            PaintDef paintDef = _paintsConfig != null ? _paintsConfig.GetPaintById(_stats.DominantPaintId) : null;

            PaintEffectDef effects = _combatConfig != null ? _combatConfig.paintEffects : null;
            if (effects != null)
            {
                projectile.Configure(effects.projectileMaxLifetimeSeconds, effects.projectileGravity, 0f);
            }

            projectile.Initialize(direction * _stats.ProjectileSpeed, color, paintDef, _stats.Damage);
            // 攻击者名字透传给 SimpleAvatarCharacter.ApplyDamage 做击杀播报
            projectile.AttackerName = "Player";
            projectile.SetIgnoredColliders(_playerColliders);
            // ★ 配件系统：弹跳塞给弹丸加反弹次数（PaintDef 无 bounces 时兜底）
            if (_stats.MaxBounces > 0) projectile.SetMaxBounces(_stats.MaxBounces);
        }

        /// <summary>
        /// 反向后坐力：默认禁用；火箭跳喷口（MiniThruster）时启用，反向推开玩家
        /// 实现空中"反推起飞"战术。系数从 WeaponStats.SelfRecoilMultiplier 读取。
        /// </summary>
        private void ApplySelfRecoil(Vector3 aimDirection)
        {
            float mul = _stats.SelfRecoilMultiplier > 1f ? _stats.SelfRecoilMultiplier : 1f;
            // 只有火箭跳喷口（Mul > 1.1）才真正施加物理推力
            if (mul > 1.1f && _playerController != null)
            {
                float baseForce = _stats.RecoilForce * 0.6f * 0.18f;  // 基础推力系数
                Vector3 backDir = -aimDirection;
                Vector3 thrust = backDir * baseForce * mul;
                _playerController.AddExternalVelocity(thrust);
            }
        }

        /// <summary>随机让枪边缘剥落 1~2 个像素并刷新模型。</summary>
        private void ErodeAndRebuild()
        {
            // GDD §2.3：每次开火剥落 1 + (N >= 60 ? 1 : 0) 个像素
            int currentN = CountCurrentPixels();
            int target = 1 + (currentN >= 60 ? 1 : 0);
            int removed = ErodeEdgePixels(target);
            if (removed > 0)
            {
                RebuildWeaponMesh();
            }

            // GDD §2.3：有效像素 < 5 → 武器退化为裸管（伤害保底 5f，不退零）
            if (CountCurrentPixels() < 5)
            {
                // ★ 不要 Damage 清零！保底 Mathf.Max(5f, 原 Damage * 0.35f)
                _stats.Damage = Mathf.Max(5f, _stats.Damage * 0.35f);
                _stats.RecoilForce *= 0.3f;
                _stats.FireInterval = 0.8f;
            }
        }

        private int CountCurrentPixels()
        {
            // 倒计时归零 / AutoEquipBlueprint 未生成像素时 _currentPixels 仍为 null，
            // 此处必须先判空，否则 NullReferenceException 卡死状态机。
            if (_currentPixels == null) return 0;
            int count = 0;
            for (int i = 0; i < PixelCount; i++)
            {
                if (_currentPixels[i] != 0) count++;
            }
            return count;
        }

        /// <summary>当前武器剩余有效像素数（RoundFlowController DrawingPhase 兜底判断用）。</summary>
        public int CurrentPixelCount { get { return CountCurrentPixels(); } }

        /// <summary>
        /// 剥落边缘像素：从远离握把的最外沿开始剥离（GDD §2.3 要求"枪自然缩短"效果）。
        /// 握把点及其四邻格受保护，保证枪不会从手里消失。
        /// 距离判定：切比雪夫距离 Chebyshev(x,y) = max(|x-hx|, |y-hy|)。
        /// </summary>
        private int ErodeEdgePixels(int targetCount)
        {
            if (_currentPixels == null || targetCount <= 0)
            {
                return 0;
            }

            int candidateCount = CollectErodiblePixels();
            if (candidateCount == 0) return 0;

            // 按到握把的切比雪夫距离降序排列候选 → 最远的先剥
            int handleX = PaintCanvasData.HandleOrigin.x;
            int handleY = PaintCanvasData.HandleOrigin.y;
            // 朴素排序：候选数不会太大（最多 1000），直接插入排序或 Linq 都行
            // 但我们要零 GC，所以用简单的 selection sort（选最远的 N 次）
            int removed = 0;
            while (removed < targetCount && candidateCount > 0)
            {
                // 在剩余候选中找"距离握把最远"的索引
                int farthestIdx = -1;
                int farthestDist = -1;
                for (int i = 0; i < candidateCount; i++)
                {
                    int index = _erodibleBuffer[i];
                    int px = index % GridSize;
                    int py = index / GridSize;
                    int dist = Mathf.Max(Mathf.Abs(px - handleX), Mathf.Abs(py - handleY));
                    if (dist > farthestDist)
                    {
                        farthestDist = dist;
                        farthestIdx = i;
                    }
                }

                if (farthestIdx < 0) break;

                int targetPixelIdx = _erodibleBuffer[farthestIdx];
                _currentPixels[targetPixelIdx] = 0;
                removed++;

                // swap-remove
                candidateCount--;
                _erodibleBuffer[farthestIdx] = _erodibleBuffer[candidateCount];
            }

            return removed;
        }

        /// <summary>扫描全画布，把可剥落的边缘像素索引写进预分配缓冲，返回数量。</summary>
        private int CollectErodiblePixels()
        {
            int count = 0;

            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    if (IsErodiblePixel(x, y))
                    {
                        _erodibleBuffer[count] = y * GridSize + x;
                        count++;
                    }
                }
            }

            return count;
        }

        /// <summary>该像素是否可以剥落（非空、不是握把保护区、且位于边缘）。</summary>
        private bool IsErodiblePixel(int x, int y)
        {
            if (_currentPixels[y * GridSize + x] == 0)
            {
                return false;
            }

            int handleX = PaintCanvasData.HandleOrigin.x;
            int handleY = PaintCanvasData.HandleOrigin.y;
            if (Mathf.Abs(x - handleX) <= 1 && Mathf.Abs(y - handleY) <= 1)
            {
                return false;
            }

            // 边缘像素：四邻里至少有一个是空的
            return !IsSolid(x + 1, y) || !IsSolid(x - 1, y) || !IsSolid(x, y + 1) || !IsSolid(x, y - 1);
        }

        /// <summary>相邻格是否有颜料（越界视为空）。</summary>
        private bool IsSolid(int x, int y)
        {
            if (x < 0 || x >= GridSize || y < 0 || y >= GridSize)
            {
                return false;
            }

            return _currentPixels[y * GridSize + x] != 0;
        }

        /// <summary>易断枪扣耐久，归零则震断枪管并重建左半边断枪。</summary>
        private void HandleDurability()
        {
            if (!_stats.IsFragile)
            {
                return;
            }

            _currentDurability--;
            if (_currentDurability > 0)
            {
                return;
            }

            FractureWeapon();
        }

        /// <summary>震断枪管：右半边飞出，左手边（握把）留枪继续战斗。</summary>
        private void FractureWeapon()
        {
            if (_currentPixels == null)
            {
                return;
            }

            Transform weaponTransform = _weaponMeshFilter != null ? _weaponMeshFilter.transform : _weaponHolder;
            Vector3 launchDirection = GetAimDirection();

            byte[] leftPixels = WeaponFractureHandler.FractureWeapon(
                _currentPixels, _stats.BreakColumnX, weaponTransform, _weaponMaterial, _paintsConfig, launchDirection);

            if (leftPixels == null)
            {
                return;
            }

            _currentPixels = leftPixels;
            if (RebuildWeaponMesh())
            {
                _currentDurability = _stats.IsFragile ? _stats.MaxDurability : 0;
                Debug.Log("[PaintWeaponController] 枪管断了！剩余耐久已重置为 " + _currentDurability);
            }
        }

        #endregion

        #region 武器生成与恢复

        /// <summary>玩家确认画作 → 生成 3D 枪并切进战斗模式。</summary>
        private void HandleWeaponConfirmed(byte[] pixels)
        {
            if (pixels == null || pixels.Length != PixelCount)
            {
                Debug.LogError("[PaintWeaponController] 画作数据非法，已忽略。", this);
                return;
            }

            _originalPixels = new byte[PixelCount];
            System.Array.Copy(pixels, _originalPixels, PixelCount);

            _currentPixels = new byte[PixelCount];
            System.Array.Copy(pixels, _currentPixels, PixelCount);

            if (!RebuildWeaponMesh())
            {
                return;
            }

            _currentDurability = _stats.MaxDurability;
            SwitchMode(WeaponMode.Battle);

            Debug.Log("[PaintWeaponController] 已生成武器：像素 " + _stats.ValidPixelCount
                      + "，伤害 " + _stats.Damage + "，后坐力 " + _stats.RecoilForce
                      + "，射速 " + _stats.FireRatePerSecond + "，易断 " + _stats.IsFragile);
        }

        /// <summary>重建枪的 Mesh 与属性。失败时回滚像素并保留上一把枪。</summary>
        private bool RebuildWeaponMesh()
        {
            if (_currentPixels == null || _paintsConfig == null || _paintsConfig.globalFormulas == null)
            {
                return false;
            }

            GlobalFormulas formulas = _paintsConfig.globalFormulas;

            // 零 GC 优化：复用 _currentMesh（如果存在），而不是每次 new + Destroy
            Mesh mesh = _currentMesh;
            if (mesh == null)
            {
                mesh = new Mesh();
                mesh.name = "PaintGunMesh";
            }

            bool ok = VoxelWeaponMesher.BuildMeshInto(mesh, _currentPixels, _paintsConfig,
                formulas.voxelSize, formulas.extrudeDepth);

            if (!ok)
            {
                if (_backupPixels != null)
                {
                    System.Array.Copy(_backupPixels, _currentPixels, PixelCount);
                }
                return false;
            }

            if (_backupPixels != null)
            {
                System.Array.Copy(_currentPixels, _backupPixels, PixelCount);
            }

            _currentMesh = mesh;

            if (_weaponMeshFilter != null)
            {
                _weaponMeshFilter.sharedMesh = mesh;
            }

            if (_weaponMeshRenderer != null && _weaponMaterial != null)
            {
                _weaponMeshRenderer.sharedMaterial = _weaponMaterial;
            }

            _stats = WeaponStatsCalculator.Calculate(_currentPixels, _paintsConfig);

            if (_playerController != null)
            {
                _playerController.SetMoveSpeedMultiplier(_stats.MoveSpeedMultiplier);
            }

            // ★ 配件系统：每次重建武器 Mesh 后，同步刷新 3D 配件可视化
            RebuildAttachmentVisuals();

            return true;
        }

        /// <summary>R 键：把枪恢复成刚画完的样子。</summary>
        private void RestoreFullWeapon()
        {
            if (_originalPixels == null || _currentPixels == null)
            {
                return;
            }

            System.Array.Copy(_originalPixels, _currentPixels, PixelCount);
            if (RebuildWeaponMesh())
            {
                _currentDurability = _stats.MaxDurability;
                Debug.Log("[PaintWeaponController] 已恢复满颜料与满耐久。");
            }
        }

        #endregion

        #region 模式切换

        private void SwitchMode(WeaponMode mode)
        {
            _mode = mode;

            if (mode == WeaponMode.Battle)
            {
                if (_canvasUI != null)
                {
                    _canvasUI.SetCanvasVisible(false);
                }

                if (_playerController != null)
                {
                    _playerController.SetInputEnabled(true);
                }
            }
            else
            {
                if (_canvasUI != null)
                {
                    _canvasUI.SetCanvasVisible(true);
                }

                if (_playerController != null)
                {
                    _playerController.SetInputEnabled(false);
                }
            }

            // 通知前端总控：战斗态显示 HUD、画板态隐藏 HUD，并同步封面 / 暂停菜单状态
            GameFrontendHUD hud = GameFrontendHUD.Instance;
            if (hud != null)
            {
                hud.SetBattleMode(mode == WeaponMode.Battle);
            }
        }

        #endregion

        #region 弹丸池

        /// <summary>取一颗可用的弹丸（优先复用池子里的，超出上限才新建）。</summary>
        private PaintProjectile AcquireProjectile()
        {
            if (_projectilePool == null)
            {
                int size = _projectilePoolSize > 0 ? _projectilePoolSize : 1;
                _projectilePool = new PaintProjectile[size];
                _projectileCount = 0;
            }

            for (int i = 0; i < _projectileCount; i++)
            {
                PaintProjectile cached = _projectilePool[i];
                if (cached == null)
                {
                    continue;
                }

                if (!cached.gameObject.activeSelf)
                {
                    cached.gameObject.SetActive(true);
                    return cached;
                }
            }

            if (_projectileCount < _projectilePool.Length)
            {
                PaintProjectile created = CreateProjectile();
                if (created == null)
                {
                    return null;
                }

                _projectilePool[_projectileCount] = created;
                _projectileCount++;
                created.gameObject.SetActive(true);
                return created;
            }

            // 池子全满：临时扩容，避免密集射击时无弹可用
            PaintProjectile[] bigger = new PaintProjectile[_projectilePool.Length * 2];
            System.Array.Copy(_projectilePool, bigger, _projectilePool.Length);
            _projectilePool = bigger;

            PaintProjectile grown = CreateProjectile();
            if (grown == null)
            {
                return null;
            }

            _projectilePool[_projectileCount] = grown;
            _projectileCount++;
            grown.gameObject.SetActive(true);
            return grown;
        }

        /// <summary>新建一颗球形弹丸（直径 0.34m，远处可辨）。</summary>
        private PaintProjectile CreateProjectile()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            if (go == null)
            {
                return null;
            }

            go.name = "PaintProjectile";

            // ★ 放大弹丸到直径 0.34m（远处可辨，配合 Sprites/Default trail）
            go.transform.localScale = Vector3.one * 0.34f;

            MeshRenderer renderer = go.GetComponent<MeshRenderer>();
            // ★ 改用 Unlit（WebGL 下 Lit/Standard 不适合子弹）
            Material material = SafeMaterialFactory.CreateUnlitMaterial("PaintProjectileUnlit");
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
            }

            go.SetActive(false);

            PaintProjectile projectile = go.AddComponent<PaintProjectile>();
            if (projectile != null)
            {
                projectile.SetPooled(true);
            }

            return projectile;
        }

        /// <summary>弹丸半径（来自 CombatConfig.json）。</summary>
        private float GetProjectileRadius()
        {
            PaintEffectDef effects = _combatConfig != null ? _combatConfig.paintEffects : null;
            if (effects != null && effects.projectileRadius > 0f)
            {
                return effects.projectileRadius;
            }

            return 0.08f;
        }

        /// <summary>弹丸材质：优先用 Inspector 指定的，否则走安全工厂兜底建一个（绝不用 null Shader 造材质）。</summary>
        private Material GetOrCreateProjectileMaterial()
        {
            if (_projectileMaterial != null)
            {
                return _projectileMaterial;
            }

            _projectileMaterial = SafeMaterialFactory.CreateLitMaterial("PaintProjectileMaterial");
            return _projectileMaterial;
        }

        #endregion

        #region 内部工具

        /// <summary>瞄准方向（相机朝向优先）。</summary>
        private Vector3 GetAimDirection()
        {
            if (_aimCamera != null)
            {
                return _aimCamera.transform.forward;
            }

            if (_playerController != null)
            {
                return _playerController.transform.forward;
            }

            return transform.forward;
        }

        /// <summary>按散布角随机偏一点准星。</summary>
        private Vector3 ApplySpread(Vector3 direction, float spreadDegrees)
        {
            if (spreadDegrees <= 0f)
            {
                return direction;
            }

            float half = spreadDegrees * 0.5f;
            float yaw = Random.Range(-half, half);
            float pitch = Random.Range(-half, half);
            return Quaternion.Euler(pitch, yaw, 0f) * direction;
        }

        // ============ ★ 3D 配件可视化拼装 ============

        /// <summary>
        /// 每次重建武器 Mesh 后调用：清理 AttachmentsRoot 旧子节点 → 程序化拼装当前选中的配件。
        /// （永远不做"已有则跳过"短路，确保配件切换/画完/R键修复 100% 同步）
        /// </summary>
        private void RebuildAttachmentVisuals()
        {
            if (_weaponMeshFilter == null) return;

            // 1) 确保 AttachmentsRoot 存在（挂在武器 MeshFilter 下）
            if (_attachmentsRoot == null || !_attachmentsRoot.gameObject.activeInHierarchy)
            {
                var go = new GameObject("AttachmentsRoot");
                _attachmentsRoot = go.transform;
                _attachmentsRoot.SetParent(_weaponMeshFilter.transform, false);
            }

            // 2) 销毁所有旧子节点（只清子，不销毁 AttachmentsRoot 本身）
            for (int i = _attachmentsRoot.childCount - 1; i >= 0; i--)
            {
                var child = _attachmentsRoot.GetChild(i);
                if (child != null) Object.Destroy(child.gameObject);
            }

            // 3) 装配枪口配件（挂在 MuzzleLocalPos 处）
            var muzzle = WeaponAttachments.CurrentMuzzle;
            if (muzzle != MuzzleAttachment.None)
            {
                Vector3 muzzleLocal = _stats != null
                    ? _stats.MuzzleLocalPos
                    : new Vector3(0f, 0f, 0.25f);
                Transform mt = CreateMuzzleAttachment(muzzle);
                if (mt != null)
                {
                    mt.SetParent(_attachmentsRoot, false);
                    mt.localPosition = muzzleLocal;
                    mt.localRotation = Quaternion.Euler(-90f, 0f, 0f);  // 枪口朝前
                }
            }

            // 4) 装配底部配件（挂在枪身中下部）
            var under = WeaponAttachments.CurrentUnder;
            if (under != UnderbarrelAttachment.None)
            {
                Vector3 underLocal = new Vector3(0.06f, -0.05f, 0f);
                Transform ut = CreateUnderbarrelAttachment(under);
                if (ut != null)
                {
                    ut.SetParent(_attachmentsRoot, false);
                    ut.localPosition = underLocal;
                    ut.localRotation = Quaternion.identity;
                }
            }
        }

        private Transform CreateMuzzleAttachment(MuzzleAttachment m)
        {
            switch (m)
            {
                case MuzzleAttachment.DuckbillShotgun:
                    return BuildDuckbill();
                case MuzzleAttachment.RicochetCap:
                    return BuildRicochetRing();
                case MuzzleAttachment.SpongeSuppressor:
                    return BuildSpongeTube();
                default: return null;
            }
        }

        private Transform CreateUnderbarrelAttachment(UnderbarrelAttachment u)
        {
            switch (u)
            {
                case UnderbarrelAttachment.ReinforcedSplint: return BuildReinforcedSplint();
                case UnderbarrelAttachment.SpringGrip:       return BuildSpringGrip();
                case UnderbarrelAttachment.MiniThruster:    return BuildMiniThruster();
                default: return null;
            }
        }

        // -------- 6 种配件的程序化体素拼装 --------

        private static Material _litMatCache;
        private static Material LitMat()
        {
            if (_litMatCache == null) _litMatCache = SafeMaterialFactory.CreateLitMaterial("_AttachLit");
            return _litMatCache;
        }

        private static Transform BuildDuckbill()
        {
            var root = new GameObject("Duckbill").transform;
            // 两个宽扁双翼（黄色）
            var wing1 = CreateCube("Wing_L", root, new Vector3(0.1f, 0.02f, 0.03f), new Vector3(-0.035f, 0f, 0.02f), new Color32(0xFF, 0xDD, 0x22, 0xFF));
            var wing2 = CreateCube("Wing_R", root, new Vector3(0.1f, 0.02f, 0.03f), new Vector3(0.035f, 0f, 0.02f), new Color32(0xFF, 0xDD, 0x22, 0xFF));
            // 中心套
            var collar = CreateCylinder("Collar", root, new Vector3(0.028f, 0.06f, 0.028f), new Vector3(0f, 0f, -0.02f), new Color32(0x88, 0x66, 0x11, 0xFF));
            return root;
        }

        private static Transform BuildRicochetRing()
        {
            var root = new GameObject("RicochetCap").transform;
            // 亮橙色加厚圆环
            var ring = CreateCylinder("Ring", root, new Vector3(0.05f, 0.025f, 0.05f), new Vector3(0f, 0f, 0.04f), new Color32(0xFF, 0x6A, 0x00, 0xFF));
            var sleeve = CreateCylinder("Sleeve", root, new Vector3(0.032f, 0.05f, 0.032f), new Vector3(0f, 0f, 0f), new Color32(0xDD, 0x44, 0x00, 0xFF));
            return root;
        }

        private static Transform BuildSpongeTube()
        {
            var root = new GameObject("SpongeSuppressor").transform;
            // 青蓝色细长海绵消音筒（多段）
            var tube1 = CreateCylinder("Tube1", root, new Vector3(0.022f, 0.05f, 0.022f), new Vector3(0f, 0f, 0.04f), new Color32(0x44, 0xCC, 0xFF, 0xFF));
            var tube2 = CreateCylinder("Tube2", root, new Vector3(0.022f, 0.06f, 0.022f), new Vector3(0f, 0f, 0.1f), new Color32(0x66, 0xDD, 0xFF, 0xFF));
            var cap = CreateCylinder("Cap", root, new Vector3(0.026f, 0.012f, 0.026f), new Vector3(0f, 0f, 0.14f), new Color32(0x33, 0xAA, 0xDD, 0xFF));
            return root;
        }

        private static Transform BuildReinforcedSplint()
        {
            var root = new GameObject("ReinforcedSplint").transform;
            // 银灰色金属侧条（长条 Cube × 2）
            var left = CreateCube("Splint_L", root, new Vector3(0.01f, 0.06f, 0.02f), new Vector3(-0.025f, 0f, 0f), new Color32(0xCC, 0xCC, 0xD6, 0xFF));
            var right = CreateCube("Splint_R", root, new Vector3(0.01f, 0.06f, 0.02f), new Vector3(0.025f, 0f, 0f), new Color32(0xCC, 0xCC, 0xD6, 0xFF));
            var band = CreateCube("Band", root, new Vector3(0.06f, 0.01f, 0.022f), new Vector3(0f, 0.025f, 0f), new Color32(0x88, 0x88, 0x99, 0xFF));
            return root;
        }

        private static Transform BuildSpringGrip()
        {
            var root = new GameObject("SpringGrip").transform;
            // 青绿色减震弹簧立柱（用多个小圆环近似弹簧）
            var coil1 = CreateCylinder("Coil1", root, new Vector3(0.018f, 0.008f, 0.018f), new Vector3(0f, -0.01f, 0f), new Color32(0x44, 0xDD, 0x88, 0xFF));
            var coil2 = CreateCylinder("Coil2", root, new Vector3(0.018f, 0.008f, 0.018f), new Vector3(0f, -0.03f, 0f), new Color32(0x44, 0xDD, 0x88, 0xFF));
            var coil3 = CreateCylinder("Coil3", root, new Vector3(0.018f, 0.008f, 0.018f), new Vector3(0f, -0.05f, 0f), new Color32(0x44, 0xDD, 0x88, 0xFF));
            var plate = CreateCube("Plate", root, new Vector3(0.06f, 0.005f, 0.03f), new Vector3(0f, -0.065f, 0f), new Color32(0x22, 0xAA, 0x66, 0xFF));
            return root;
        }

        private static Transform BuildMiniThruster()
        {
            var root = new GameObject("MiniThruster").transform;
            // 红橙色双尾焰迷你反推喷筒
            var body = CreateCube("Body", root, new Vector3(0.03f, 0.03f, 0.035f), new Vector3(0f, -0.025f, 0f), new Color32(0xFF, 0x44, 0x22, 0xFF));
            var tip = CreateCube("Tip", root, new Vector3(0.025f, 0.015f, 0.02f), new Vector3(0f, -0.05f, 0f), new Color32(0xFF, 0xAA, 0x22, 0xFF));
            // 双小喷口
            var nozzle1 = CreateCylinder("Nozzle_L", root, new Vector3(0.008f, 0.02f, 0.008f), new Vector3(-0.015f, -0.045f, -0.005f), new Color32(0xDD, 0x22, 0x00, 0xFF));
            var nozzle2 = CreateCylinder("Nozzle_R", root, new Vector3(0.008f, 0.02f, 0.008f), new Vector3(0.015f, -0.045f, -0.005f), new Color32(0xDD, 0x22, 0x00, 0xFF));
            return root;
        }

        // -------- 通用图元创建（去 Collider + Lit 材质） --------

        private static Transform CreateCube(string name, Transform parent, Vector3 size, Vector3 localPos, Color32 c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());  // ★ 绝对不能留 Collider 挡子弹
            go.transform.SetParent(parent, false);
            go.transform.localScale = size;
            go.transform.localPosition = localPos;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = LitMat();
            var pb = new MaterialPropertyBlock();
            pb.SetColor("_BaseColor", new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            pb.SetColor("_Color", new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            mr.SetPropertyBlock(pb);
            return go.transform;
        }

        private static Transform CreateCylinder(string name, Transform parent, Vector3 size, Vector3 localPos, Color32 c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());  // ★ 绝对不能留 Collider 挡子弹
            go.transform.SetParent(parent, false);
            go.transform.localScale = size;
            go.transform.localPosition = localPos;
            // 让 Cylinder 沿 Z 轴长度对齐（枪口朝前 = +Z）
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = LitMat();
            var pb = new MaterialPropertyBlock();
            pb.SetColor("_BaseColor", new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            pb.SetColor("_Color", new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f));
            mr.SetPropertyBlock(pb);
            return go.transform;
        }

        #endregion
    }
}
