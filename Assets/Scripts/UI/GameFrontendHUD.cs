using System;
using UnityEngine;
using UnityEngine.UI;
using PaintBlast.Combat;
using PaintBlast.Config;
using PaintBlast.Core;

namespace PaintBlast.UI
{
    /// <summary>
    /// 前端界面总控：封面 + 涂鸦贴纸风战斗 HUD + ESC 暂停菜单。
    ///
    /// 拆分为 7 个 partial class 文件（单文件 < 400 行）：
    ///   - GameFrontendHUD.cs           主生命周期 + Update + 核心字段
    ///   - GameFrontendHUD.Builder.cs    构建工具 + Sprite 工厂 + Canvas/EventSystem
    ///   - GameFrontendHUD.Cover.cs      封面面板
    ///   - GameFrontendHUD.CombatHUD.cs  战斗 HUD（准星/血条/武器卡/KillFeed/KillBadge + 全部字段声明）
    ///   - GameFrontendHUD.RoundEnd.cs   单局结算面板
    ///   - GameFrontendHUD.Pause.cs      ESC 暂停菜单
    ///   - GameFrontendHUD.Events.cs     静态触发入口 + 事件回调
    /// </summary>
    public partial class GameFrontendHUD : MonoBehaviour
    {
        #region 文案常量（色彩派对 CHROMA PARTY）

        private const string CoverTitle = "色彩派对";
        private const string CoverTitleEn = "CHROMA PARTY";
        private const string CoverSubtitle = "画一把离谱彩枪，把对手轰出安全区！";
        private const string StartLabel = "加入派对！";
        private const string PauseTitle = "派对暂停";
        private const string PauseResume = "继续派对";
        private const string PauseRedraw = "回去画枪";
        private const string PauseQuit = "溜之大吉";
        private const string MiniCapsuleTab = "Tab 画枪";
        private const string MiniCapsuleEsc = "ESC 暂停";
        private const string SlotLabel1 = "彩枪";
        private const string SlotLabel2 = "美工刀";
        private const string SlotLabel3 = "颜料雷";

        // 三步卡片（封面）
        private const string StepCard01 = "01 随手画枪";
        private const string StepCard01Desc = "涂鸦即武器";
        private const string StepCard02 = "02 彩弹推人";
        private const string StepCard02Desc = "把团子轰出界";
        private const string StepCard03 = "03 安全区求生";
        private const string StepCard03Desc = "缩圈与地形整活";

        // 阶段胶囊
        private const string PhaseReady = "准备";
        private const string PhaseDrawing = "画枪";
        private const string PhaseShowcase = "亮相";
        private const string PhaseCombat = "推人派对";
        private const string PhaseRoundEnd = "派对颁奖";

        private static string KillBadgeTitle(int streak)
        {
            switch (streak)
            {
                case 1: return "出界啦!";
                case 2: return "双飞派对!!";
                case 3: return "全场乱飞!!!";
                default: return "派对之王!!!!";
            }
        }

        private static Color32 KillBadgeColor(int streak)
        {
            switch (streak)
            {
                case 1: return UiStyleKit.Crimson;
                case 2: return UiStyleKit.Cobalt;
                case 3: return UiStyleKit.Lemon;
                default: return UiStyleKit.Charcoal;
            }
        }

        #endregion

        #region 核心状态字段（所有 partial 共享）

        private static GameFrontendHUD _instance;
        public static GameFrontendHUD Instance { get { return _instance; } }
        public static bool IsCoverOpen { get { return _instance != null && _instance._coverRoot != null && _instance._coverRoot.activeSelf; } }
        public bool IsBattleMode { get { return _battleMode; } }

        [Header("字体（WebGL 中文显示；留空则自动读 Resources/Fonts/PreviewChinese）")]
        [SerializeField] private Font _previewFont;

        // Canvas / 程序化 Sprite（全模块共享，Builder.cs 在 Awake 初始化）
        private UnityEngine.Canvas _canvas;
        private Sprite _solidSprite;
        private Sprite _roundedSprite;
        private Sprite _circleSprite;
        private Sprite _triangleSprite;
        private Sprite _diagonalSprite;
        private Sprite _starBurstSprite;
        private Sprite _splashBlobSprite;
        private Font _font;

        private bool _pauseOpen;
        private bool _battleMode;
        private bool _pointerWasLocked;
        private int _badgeState = -1;

        // ★ 统一状态机：封面 → 画枪 → 战斗 → 暂停 → 结算
        public enum HUDPhase { Cover, Drawing, Combat, Paused, RoundEnd }
        private HUDPhase _phase = HUDPhase.Cover;
        public HUDPhase Phase { get { return _phase; } }

        // ★ 封面输入冷却：返回封面后 0.35s 内不吃任何输入，防止"返回封面那次点击立刻触发开局"
        private float _coverInputLock = 0f;

        // 玩家引用（血量 / 本地击杀识别）
        private FirstPersonPlayerController _playerController;
        private Camera _mainCam;

        #endregion

        #region Unity 生命周期

        private void Awake()
        {
            _instance = this;

            _font = UIFontResolver.Resolve(_previewFont);
            _solidSprite = CreateSolidSprite();
            _roundedSprite = CreateRoundedSprite(64, 16, 16f);
            _circleSprite = CreateRoundedSprite(48, 24, 0f);
            _triangleSprite = CreateTriangleSprite();
            _diagonalSprite = CreateDiagonalLabelSprite();
            _starBurstSprite = CreateStarBurstSprite(64, 8);
            _splashBlobSprite = CreateSplashBlobSprite(64);

            EnsureEventSystem();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildCanvas();
            BuildCover();
            BuildHud();
            BuildRoundEndPanel();
            BuildPauseMenu();

            _coverRoot.SetActive(true);
            _hudRoot.SetActive(false);
            _pauseRoot.SetActive(false);

            RefreshPhaseAccent();
            SimpleAvatarCharacter.OnAvatarKilled += OnAvatarKilledFeed;
            SimpleAvatarCharacter.OnAvatarFellOffArena += OnAvatarFellOffFeed;

            _mainCam = Camera.main;
            _playerController = FindObjectOfType<FirstPersonPlayerController>();
        }

        private void Start()
        {
            EnsureEventSystem();
            var rfc = RoundFlowController.Instance;
            if (rfc != null)
            {
                rfc.OnPhaseEnter += HandlePhaseEnter;
                rfc.OnPhaseTick += HandlePhaseTick;
            }
            // 开局进入商业级 3D 团子大厅，彻底隐藏背后画板
            var canvasUI = FindObjectOfType<PaintBlast.Canvas.PaintCanvasUI>(true);
            if (canvasUI != null) canvasUI.SetCanvasVisible(false);
            if (_coverRoot != null && _coverRoot.activeSelf)
            {
                LobbyStageController.EnsureAndShow();
            }
        }

        private void HandlePhaseEnter(RoundFlowController.Phase phase)
        {
            RefreshPhaseAccent();
            if (_phaseBadgeText != null)
            {
                string label = PhaseLabelFor(phase);
                _phaseBadgeText.text = label;
            }

            // ★ 进战斗阶段 → 先给玩家看一眼怎么操作（每局只显示一次）
            if (phase == RoundFlowController.Phase.Combat)
            {
                ResetCombatHint();
                ShowCombatHint();
            }

            // ★ 进 Drawing 阶段（重新开局）→ 重置开场提示
            if (phase == RoundFlowController.Phase.Drawing)
            {
                ResetCombatHint();
            }
        }

        private void HandlePhaseTick(float remaining)
        {
            if (_phaseBadgeText == null) return;
            var rfc = RoundFlowController.Instance;
            RoundFlowController.Phase cur = rfc != null ? rfc.CurrentPhase : RoundFlowController.Phase.RuleSelect;
            string label = PhaseLabelFor(cur);
            // ★ 倒计时格式：>= 60s 用 mm:ss（如 04:59），< 60s 用秒数（如 15s）
            int sec = Mathf.Max(0, Mathf.CeilToInt(remaining));
            string timeStr;
            if (sec >= 60)
            {
                int mm = sec / 60;
                int ss = sec % 60;
                timeStr = $"{mm:D2}:{ss:D2}";
            }
            else
            {
                timeStr = $"{sec}s";
            }
            _phaseBadgeText.text = label + " " + timeStr;
        }

        private static string PhaseLabelFor(RoundFlowController.Phase phase)
        {
            switch (phase)
            {
                case RoundFlowController.Phase.Drawing:   return PhaseDrawing;
                case RoundFlowController.Phase.Showcase: return PhaseShowcase;
                case RoundFlowController.Phase.Combat:    return PhaseCombat;
                case RoundFlowController.Phase.RoundEnd:  return PhaseRoundEnd;
                default:                                  return PhaseReady;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            SimpleAvatarCharacter.OnAvatarKilled -= OnAvatarKilledFeed;
            SimpleAvatarCharacter.OnAvatarFellOffArena -= OnAvatarFellOffFeed;
            GameModeSelectionState.OnModeChanged -= HandleModeChanged;  // ★ 退订命名回调，避免内存泄漏

            var rfc = RoundFlowController.Instance;
            if (rfc != null)
            {
                rfc.OnPhaseEnter -= HandlePhaseEnter;
                rfc.OnPhaseTick -= HandlePhaseTick;
            }

            DestroyProceduralSprite(ref _solidSprite);
            DestroyProceduralSprite(ref _roundedSprite);
            DestroyProceduralSprite(ref _circleSprite);
            DestroyProceduralSprite(ref _triangleSprite);
            DestroyProceduralSprite(ref _diagonalSprite);
            DestroyProceduralSprite(ref _starBurstSprite);
            DestroyProceduralSprite(ref _splashBlobSprite);
        }

        private static void DestroyProceduralSprite(ref Sprite sp)
        {
            if (sp == null) return;
            if (sp.texture != null) Destroy(sp.texture);
            Destroy(sp);
            sp = null;
        }

        #endregion

        #region Update（跨模块集中在主文件）

        private void Update()
        {
            float dt = Time.deltaTime;

            // ★ 动态 CanvasScaler 适配窄屏/宽屏（根治四角 HUD 裁切）
            UpdateCanvasScalerFit();

            // 封面呼吸脉冲（只在封面打开时生效）
            UpdateCoverAnimations(dt);

            // ★ 封面输入冷却递减（返回封面后 0.35s 内不吃输入）
            if (_coverInputLock > 0f) _coverInputLock -= dt;

            bool escapePressed = Input.GetKeyDown(KeyCode.Escape);
            bool pauseKeyPressed = Input.GetKeyDown(KeyCode.P);

            if (_coverRoot != null && _coverRoot.activeSelf)
            {
                // 大厅内左键留给按钮与 3D 团子旋转/点击互动，仅键盘 Enter 可快捷开局
                if (_coverInputLock <= 0f &&
                    (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
                {
                    OnStartClicked();
                }
                return;
            }

            if (escapePressed || pauseKeyPressed)
            {
                TogglePause();
                return;
            }

            if (_pauseOpen) return;

            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (_battleMode)
            {
                if (locked) _pointerWasLocked = true;
                else if (_pointerWasLocked)
                {
                    _pointerWasLocked = false;
                    OpenPause();
                    return;
                }
            }

            if (_battleMode && !locked && Input.GetMouseButtonDown(0))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (!_battleMode) return;

            dt = Time.deltaTime;
            UpdateCombatHudAnimations(dt);
            TickCombatHint(dt);  // ★ 开场操作提示 4s 后渐隐
            UpdateHudStatsAnimations(dt);  // 血条 + KillFeed + KillBadge 动画集中在 Events.cs

            // —— 缩圈横幅淡出（2s 后淡出） ——
            if (_shrinkBannerTimer > 0f && _shrinkBannerGroup != null)
            {
                _shrinkBannerTimer -= dt;
                if (_shrinkBannerTimer <= 0f) _shrinkBannerTimer = 0f;
                float a = Mathf.Clamp01(_shrinkBannerTimer / 2f);
                _shrinkBannerGroup.alpha = a;
            }

            // ★ Shift 飞扑冲撞冷却条（读 FirstPersonPlayerController.DiveCooldownPct）
            if (_diveCooldownFill != null && _diveCooldownBarRoot != null)
            {
                bool inCombat = _playerController != null;
                _diveCooldownBarRoot.gameObject.SetActive(inCombat);
                if (inCombat)
                {
                    float pct = _playerController.DiveCooldownPct;  // 0=刚用完 1=就绪
                    var anchorMax = _diveCooldownFill.rectTransform.anchorMax;
                    anchorMax.x = pct;
                    _diveCooldownFill.rectTransform.anchorMax = anchorMax;
                    // 颜色渐变：0→深灰冷却中，1→亮青就绪
                    _diveCooldownFill.color = Color.Lerp(
                        new Color(0.28f, 0.28f, 0.32f, 0.75f),   // 冷却中：深灰
                        new Color(0.20f, 0.85f, 0.95f, 0.95f),   // 就绪：亮青
                        pct);
                }
            }

            // ★ phaseBadge 下方小字：玩法模式名 · 你的积分 / 当前榜首
            if (_phaseModeInfoText != null)
            {
                var mode = GameModeSelectionState.SelectedMode;
                string modeName = mode != null ? mode.displayName ?? "经典派对" : "经典派对";
                _phaseModeInfoText.text = modeName;
            }

            // —— 玩家出圈检测（出圈时屏幕边缘红色脉冲警示） ——
            if (_outOfZoneGroup != null && _playerController != null)
            {
                var rfc = RoundFlowController.Instance;
                bool outOfZone = rfc != null && !rfc.IsInsideSafeZone(_playerController.transform.position)
                                 && rfc.CurrentPhase == RoundFlowController.Phase.Combat;
                if (outOfZone)
                {
                    _outOfZonePulseTimer += dt;
                    float pulse = 0.45f + 0.55f * (Mathf.Sin(_outOfZonePulseTimer * 6f) + 1f) * 0.5f;
                    _outOfZoneGroup.alpha = pulse;
                }
                else
                {
                    _outOfZonePulseTimer = 0f;
                    _outOfZoneGroup.alpha = Mathf.Lerp(_outOfZoneGroup.alpha, 0f, dt * 8f);
                }
            }

            // —— 顶部倒计时末 5s 脉动 ——
            if (_phaseBadgeText != null)
            {
                var rfc = RoundFlowController.Instance;
                if (rfc != null)
                {
                    float remain = Mathf.Max(0f, rfc.PhaseRemaining);
                    if (remain <= 5f && remain > 0f)
                    {
                        _phasePulseTimer += dt;
                        float pulse = (Mathf.Sin(_phasePulseTimer * 6f) + 1f) * 0.5f;
                        Color32 baseColor = UiStyleKit.Crimson;
                        _phaseBadgeText.color = new Color(
                            baseColor.r / 255f, baseColor.g / 255f, baseColor.b / 255f,
                            0.4f + 0.6f * pulse);
                    }
                    else
                    {
                        _phasePulseTimer = 0f;
                        _phaseBadgeText.color = Color.white;
                    }
                }
            }
        }

        private void UpdateCombatHudAnimations(float dt)
        {
            // 准星扩散
            float targetSpread = WeaponRecoilMotion.CurrentCrosshairSpread;
            _currentSpread = Mathf.SmoothDamp(_currentSpread, targetSpread, ref _spreadVel, 0.06f, 10f, dt);
            float outDist = 36f + _currentSpread * 54f;
            if (_crosshairTop != null)    _crosshairTop.anchoredPosition    = new Vector2(0f, outDist);
            if (_crosshairBottom != null) _crosshairBottom.anchoredPosition = new Vector2(0f, -outDist);
            if (_crosshairLeft != null)   _crosshairLeft.anchoredPosition   = new Vector2(-outDist, 0f);
            if (_crosshairRight != null)  _crosshairRight.anchoredPosition  = new Vector2(outDist, 0f);

            // 准星微弹
            if (_crosshairRecoilPulse)
            {
                _crosshairRecoilTimer -= dt;
                float t = Mathf.Clamp01(1f - _crosshairRecoilTimer / 0.12f);
                float scale;
                if (t < 0.45f) scale = 1f + 0.3f * (t / 0.45f);
                else scale = 1.3f - 0.3f * ((t - 0.45f) / 0.55f);
                scale = Mathf.Max(1f, scale);
                var crosshairRoot = _crosshairTop.parent as RectTransform;
                if (crosshairRoot != null) crosshairRoot.localScale = _crosshairRecoilBaseScale * scale;
                if (_crosshairRecoilTimer <= 0f)
                {
                    _crosshairRecoilPulse = false;
                    if (crosshairRoot != null) crosshairRoot.localScale = _crosshairRecoilBaseScale;
                }
            }

            // Hitmarker 普通
            if (_hmNormalTimer > 0f)
            {
                _hmNormalTimer -= dt;
                float a = Mathf.Clamp01(_hmNormalTimer / _hmNormalDuration);
                float scale = 0.3f + 0.7f * a;
                if (_hmNormalGroup != null) _hmNormalGroup.alpha = a;
                if (_hmNormalX1 != null) { _hmNormalX1.localScale = Vector3.one * scale; _hmNormalX2.localScale = Vector3.one * scale; }
            }

            // Hitmarker 致命
            if (_hmLethalTimer > 0f)
            {
                _hmLethalTimer -= dt;
                float a = Mathf.Clamp01(_hmLethalTimer / _hmLethalDuration);
                float scale = 0.5f + 0.5f * a;
                if (_hmLethalGroup != null) _hmLethalGroup.alpha = a;
                if (_hmLethalX1 != null) { _hmLethalX1.localScale = Vector3.one * scale; _hmLethalX2.localScale = Vector3.one * scale; }
            }

            // HurtFlash
            if (_hurtFlashTimer > 0f)
            {
                _hurtFlashTimer -= dt;
                float a = Mathf.Clamp01(_hurtFlashTimer / HurtFlashDuration);
                if (_hurtFlashGroup != null) _hurtFlashGroup.alpha = a;
            }

            // 受击方向箭头
            if (_dirArrowTimer > 0f && _dirArrowGroup != null)
            {
                _dirArrowTimer -= dt;
                _dirArrowGroup.alpha = Mathf.Clamp01(_dirArrowTimer / DirArrowFadeDur);
            }
        }

        private static Color HpRatioColor(float ratio)
        {
            if (ratio > 0.5f)
                return new Color(UiStyleKit.AcidGreen.r / 255f, UiStyleKit.AcidGreen.g / 255f, UiStyleKit.AcidGreen.b / 255f, 1f);
            if (ratio > 0.25f)
                return Color.Lerp(
                    new Color(UiStyleKit.AcidGreen.r / 255f, UiStyleKit.AcidGreen.g / 255f, UiStyleKit.AcidGreen.b / 255f, 1f),
                    new Color(UiStyleKit.Lemon.r / 255f, UiStyleKit.Lemon.g / 255f, UiStyleKit.Lemon.b / 255f, 1f),
                    (0.5f - ratio) / 0.25f);
            return new Color(UiStyleKit.Crimson.r / 255f, UiStyleKit.Crimson.g / 255f, UiStyleKit.Crimson.b / 255f, 1f);
        }

        #endregion
    }
}
