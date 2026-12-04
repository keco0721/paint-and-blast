using UnityEngine;
using UnityEngine.UI;
using PaintBlast.Combat;

namespace PaintBlast.UI
{
    public partial class GameFrontendHUD
    {
        #region 战斗 HUD 字段（全部放在这里，清晰集中）

        private GameObject _hudRoot;
        private CanvasGroup _combatGroup;

        // 顶部阶段倒计时胶囊
        private RectTransform _phaseBadge;
        private Image _phaseBadgeBg;
        private Image _phaseAccentBar;
        private Text _phaseBadgeText;
        private Image _phaseBadgeShadow;
        private float _phasePulseTimer;

        // ★ phaseBadge 下方小字：当前玩法模式名 · 你的积分 / 当前榜首
        private Text _phaseModeInfoText;

        // ★ 左下血条上方：Shift 飞扑冲撞冷却条（就绪亮青色、冷却渐变充能）
        private RectTransform _diveCooldownBarRoot;
        private Image _diveCooldownBg;
        private Image _diveCooldownFill;
        private Text _diveCdLabel;  // ★ "空中 Shift 飞扑" 小标签，让玩家一眼知道这根条是什么

        // ★ 开场操作提示（首次进战斗显示 4s，告诉玩家怎么玩）
        private RectTransform _combatHintRoot;
        private CanvasGroup _combatHintGroup;
        private Text _combatHintText;
        private float _combatHintTimer;
        private bool _combatHintConsumed;  // 每局只显示一次

        // 左上 / 右上 极小号胶囊
        private RectTransform _miniCapsuleTab;
        private RectTransform _miniCapsuleEsc;

        // 十字准星
        private RectTransform _crosshairTop;
        private RectTransform _crosshairBottom;
        private RectTransform _crosshairLeft;
        private RectTransform _crosshairRight;
        private Image _crossDot;
        private float _currentSpread;
        private float _spreadVel;
        private bool _crosshairRecoilPulse;
        private float _crosshairRecoilTimer;
        private Vector3 _crosshairRecoilBaseScale;

        // Hitmarker 普通
        private CanvasGroup _hmNormalGroup;
        private RectTransform _hmNormalX1, _hmNormalX2;
        private float _hmNormalTimer;
        private float _hmNormalDuration = 0.10f;

        // Hitmarker 致命
        private CanvasGroup _hmLethalGroup;
        private RectTransform _hmLethalX1, _hmLethalX2;
        private float _hmLethalTimer;
        private float _hmLethalDuration = 0.18f;

        // HurtFlash
        private RectTransform _hurtFlashRoot;
        private Image _hurtFlashTL, _hurtFlashTR, _hurtFlashBL, _hurtFlashBR;
        private CanvasGroup _hurtFlashGroup;
        private float _hurtFlashTimer;
        private const float HurtFlashDuration = 0.25f;

        // 受击方向三角
        private RectTransform _dirArrow;
        private CanvasGroup _dirArrowGroup;
        private float _dirArrowTimer;
        private const float DirArrowFadeDur = 0.7f;
        private const float DirArrowRadiusPx = 110f;

        // 血条
        private RectTransform _hpCard;
        private Image _hpShadow;
        private Image _hpBg;
        private Image _hpFillSlot;
        private Image _hpFill;
        private Image _hpDelayFill;
        private Text _hpNumberText;
        private float _currentHealth = 100f;
        private float _maxHealth = 100f;
        private float _displaySmooth;
        private float _displayVel;
        private float _delayDisplay;
        private float _delayVel;
        private bool _hpBreathActive;
        private float _hpBreathTimer;

        // 武器颜料卡
        private RectTransform _weaponCard;
        private Image _wcShadow;
        private Image _wcBg;
        private Image _wcSlotBadge;
        private Text _wcSlotText;
        private RectTransform _wcPixelBarRoot;
        private Image _wcPixelBarFill;
        private Image[] _wcPaintDots;
        private RectTransform[] _wcPaintDotRects;
        private Image[] _wcPaintDotRings;
        private int _selectedPaintId;

        // Kill Feed（完整定义在 Events.cs，字段声明放在这里方便查阅）
        private const int KfCapacity = 3;
        private struct KillFeedEntry
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Image Shadow;
            public Image Bg;
            public Image ColorBar;
            public Text AttackText;
            public Text IconText;
            public Text VictimText;
            public float Timer;
            public float SlideTimer;
            public float SlideVel;
            public bool IsLocalHighlight;
        }
        private KillFeedEntry[] _killFeedEntries;

        // Kill Badge
        private RectTransform _killBadgeRoot;
        private CanvasGroup _killBadgeGroup;
        private Image _killBadgeHardShadow;
        private Image _killBadgeStar;
        private Image _killBadgeSplash;
        private Image _killBadgeBanner;
        private Text _killBadgeTitleText;
        private Text _killBadgeVictimTag;
        private float _killBadgeTimer;
        private float _killBadgeDuration = 1.75f;
        private float _killBadgePunchTimer;
        private float _killBadgeShakeX;
        private float _killBadgeShakeY;
        private Vector3 _killBadgeTargetScale;
        private Vector3 _killBadgeScaleVel;
        private Vector3 _killBadgeTargetPos;
        private Vector3 _killBadgePosVel;
        private Vector2 _killBadgeBasePos;
        private int _killStreak;
        private float _killStreakWindow;
        private const float KillStreakWindowTime = 2.0f;

        // ─── 缩圈横幅（安全区收缩提示） ───
        private RectTransform _shrinkBannerRoot;
        private CanvasGroup _shrinkBannerGroup;
        private Text _shrinkBannerText;
        private float _shrinkBannerTimer;

        // ─── 出圈警示框（玩家离开安全区时屏幕边缘警告） ───
        private RectTransform _outOfZoneRoot;
        private CanvasGroup _outOfZoneGroup;
        private Image _outOfZoneTL, _outOfZoneTR, _outOfZoneBL, _outOfZoneBR;
        private RectTransform _outOfZoneCenterTextRoot;
        private Text _outOfZoneCenterText;
        private float _outOfZonePulseTimer;

        #endregion

        #region 战斗 HUD 构建

        private void BuildHud()
        {
            RectTransform hud = CreateRect("HudRoot", _canvas.transform);
            SetRect(hud, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _hudRoot = hud.gameObject;

            _combatGroup = hud.gameObject.AddComponent<CanvasGroup>();
            _combatGroup.blocksRaycasts = false;  // ★ false！防止战斗 HUD 吞掉 WebGL 点击锁屏事件（左键点击时 HUD 不拦截）
            _combatGroup.interactable = true;

            // 顶部阶段倒计时胶囊
            _phaseBadge = CreateRect("PhaseBadge", hud);
            SetRect(_phaseBadge, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -32f), new Vector2(300f, 40f));
            _phaseBadge.localRotation = Quaternion.Euler(0f, 0f, 1.5f);

            _phaseBadgeShadow = CreateImage("PB_Shadow", _phaseBadge, _roundedSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.85f), true);
            SetRect(_phaseBadgeShadow.rectTransform, Vector2.zero, Vector2.one, Center,
                new Vector2(UiStyleKit.ShadowOffsetX, UiStyleKit.ShadowOffsetY), Vector2.zero);
            _phaseBadgeBg = CreateImage("PB_Bg", _phaseBadge, _roundedSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.9f), true);
            SetRect(_phaseBadgeBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(_phaseBadgeBg.gameObject, UiStyleKit.InkBlack, 3f);
            _phaseAccentBar = CreateImage("PB_Accent", _phaseBadge, _solidSprite, UiStyleKit.Lemon, false);
            _phaseAccentBar.rectTransform.anchorMin = new Vector2(0f, 0f); _phaseAccentBar.rectTransform.anchorMax = new Vector2(0f, 1f);
            _phaseAccentBar.rectTransform.pivot = new Vector2(0f, 0.5f); _phaseAccentBar.rectTransform.anchoredPosition = Vector2.zero;
            _phaseAccentBar.rectTransform.sizeDelta = new Vector2(18f, 0f);
            _phaseBadgeText = CreateText("PB_Text", _phaseBadge, "画枪 · —", 22, Color.white, TextAnchor.MiddleCenter);
            SetRect(_phaseBadgeText.rectTransform, Vector2.zero, Vector2.one, Center, new Vector2(12f, 0f), Vector2.zero);

            // ★ phaseBadge 下方小字：当前玩法模式名 · 你的积分 / 当前榜首
            _phaseModeInfoText = CreateText("PB_ModeInfo", hud, "", 14,
                new Color32(0x30, 0x30, 0x30, 0xC8), TextAnchor.MiddleCenter);
            _phaseModeInfoText.raycastTarget = false;
            SetRect(_phaseModeInfoText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(560f, 22f));

            // ★ 左上 Tab 胶囊 + 右上 ESC 胶囊（彻底错开，避免水平重叠）
            _miniCapsuleTab = CreateMiniCapsuleAt(hud, MiniCapsuleTab, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(120f, 28f), -2f);
            _miniCapsuleEsc = CreateMiniCapsuleAt(hud, MiniCapsuleEsc, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(110f, 28f), 2f);

            // 十字准星
            RectTransform crosshair = CreateRect("Crosshair", hud);
            SetRect(crosshair, Center, Center, Center, Vector2.zero, new Vector2(160f, 160f));
            crosshair.localScale = Vector3.one * 0.5f;
            _crosshairRecoilBaseScale = crosshair.localScale;
            _crosshairTop    = CreateDash(crosshair, "CrossTop",    new Vector2(0f, 36f),  new Vector2(8f, 40f), UiStyleKit.InkBlack);
            _crosshairBottom = CreateDash(crosshair, "CrossBottom", new Vector2(0f, -36f), new Vector2(8f, 40f), UiStyleKit.InkBlack);
            _crosshairLeft   = CreateDash(crosshair, "CrossLeft",   new Vector2(-36f, 0f), new Vector2(40f, 8f), UiStyleKit.InkBlack);
            _crosshairRight  = CreateDash(crosshair, "CrossRight",  new Vector2(36f, 0f),  new Vector2(40f, 8f), UiStyleKit.InkBlack);
            _crossDot = CreateImage("CrossDot", crosshair, _circleSprite, UiStyleKit.Crimson, false);
            SetRect(_crossDot.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(14f, 14f));

            // Hitmarker 普通
            RectTransform hmN = CreateRect("Hitmarker_Normal", hud);
            SetRect(hmN, Center, Center, Center, Vector2.zero, new Vector2(70f, 70f));
            _hmNormalGroup = hmN.gameObject.AddComponent<CanvasGroup>();
            _hmNormalGroup.alpha = 0f; _hmNormalGroup.blocksRaycasts = false; _hmNormalGroup.interactable = false;
            _hmNormalX1 = CreateImage("HN_X1", hmN, _solidSprite, UiStyleKit.PaperPure, false).rectTransform;
            SetupHitCross(_hmNormalX1, 40f, 5f, 45f); AddThickOutline(_hmNormalX1.gameObject, UiStyleKit.InkBlack, 2f);
            _hmNormalX2 = CreateImage("HN_X2", hmN, _solidSprite, UiStyleKit.PaperPure, false).rectTransform;
            SetupHitCross(_hmNormalX2, 40f, 5f, -45f); AddThickOutline(_hmNormalX2.gameObject, UiStyleKit.InkBlack, 2f);

            // Hitmarker 致命
            RectTransform hmL = CreateRect("Hitmarker_Lethal", hud);
            SetRect(hmL, Center, Center, Center, Vector2.zero, new Vector2(100f, 100f));
            _hmLethalGroup = hmL.gameObject.AddComponent<CanvasGroup>();
            _hmLethalGroup.alpha = 0f; _hmLethalGroup.blocksRaycasts = false; _hmLethalGroup.interactable = false;
            _hmLethalX1 = CreateImage("HL_X1", hmL, _solidSprite, UiStyleKit.Crimson, false).rectTransform;
            SetupHitCross(_hmLethalX1, 58f, 10f, 45f); AddThickOutline(_hmLethalX1.gameObject, UiStyleKit.InkBlack, 3f);
            _hmLethalX2 = CreateImage("HL_X2", hmL, _solidSprite, UiStyleKit.Crimson, false).rectTransform;
            SetupHitCross(_hmLethalX2, 58f, 10f, -45f); AddThickOutline(_hmLethalX2.gameObject, UiStyleKit.InkBlack, 3f);

            // HurtFlash 四角泼墨
            _hurtFlashRoot = CreateRect("HurtFlash", hud);
            SetRect(_hurtFlashRoot, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _hurtFlashGroup = _hurtFlashRoot.gameObject.AddComponent<CanvasGroup>();
            _hurtFlashGroup.alpha = 0f; _hurtFlashGroup.blocksRaycasts = false; _hurtFlashGroup.interactable = false;
            _hurtFlashTL = CreateFlashCorner(_hurtFlashRoot, "HF_TL", new Vector2(0f, 1f), new Vector2(0f, 1f), 220f, 180f);
            _hurtFlashTR = CreateFlashCorner(_hurtFlashRoot, "HF_TR", new Vector2(1f, 1f), new Vector2(1f, 1f), 220f, 180f);
            _hurtFlashBL = CreateFlashCorner(_hurtFlashRoot, "HF_BL", new Vector2(0f, 0f), new Vector2(0f, 0f), 220f, 180f);
            _hurtFlashBR = CreateFlashCorner(_hurtFlashRoot, "HF_BR", new Vector2(1f, 0f), new Vector2(1f, 0f), 220f, 180f);

            // 受击方向三角
            RectTransform dir = CreateRect("DirArrow", hud);
            SetRect(dir, Center, Center, Center, Vector2.zero, new Vector2(120f, 120f));
            _dirArrowGroup = dir.gameObject.AddComponent<CanvasGroup>();
            _dirArrowGroup.alpha = 0f; _dirArrowGroup.blocksRaycasts = false; _dirArrowGroup.interactable = false;
            _dirArrow = dir;
            Image dirImg = CreateImage("DirImg", dir, _triangleSprite, UiStyleKit.Crimson, false);
            SetRect(dirImg.rectTransform, Center, Center, Center, new Vector2(0f, DirArrowRadiusPx), new Vector2(48f, 56f));
            AddThickOutline(dirImg.gameObject, UiStyleKit.InkBlack, 4f);

            // 左下血条卡（紧凑端正，绝不裁切）
            _hpCard = CreateRect("HPCard", hud);
            SetRect(_hpCard, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 22f), new Vector2(310f, 68f));
            _hpShadow = CreateImage("HP_Shadow", _hpCard, _roundedSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.85f), true);
            SetRect(_hpShadow.rectTransform, Vector2.zero, Vector2.one, Center,
                new Vector2(UiStyleKit.ShadowOffsetX, UiStyleKit.ShadowOffsetY), Vector2.zero);
            _hpBg = CreateImage("HP_Bg", _hpCard, _roundedSprite,
                new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 1f), true);
            SetRect(_hpBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(_hpBg.gameObject, UiStyleKit.InkBlack, 3f);
            _hpNumberText = CreateText("HP_Num", _hpCard, "100", 36, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(_hpNumberText.rectTransform, new Vector2(0.02f, 0f), new Vector2(0.30f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            RectTransform barSlot = CreateRect("HP_BarSlot", _hpCard);
            barSlot.anchorMin = new Vector2(0.32f, 0.30f); barSlot.anchorMax = new Vector2(0.94f, 0.70f);
            barSlot.pivot = Center; barSlot.anchoredPosition = Vector2.zero; barSlot.sizeDelta = Vector2.zero;
            _hpFillSlot = CreateImage("HP_Slot", barSlot, _roundedSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.75f), true);
            SetRect(_hpFillSlot.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _hpFill = CreateImage("HP_Fill", barSlot, _roundedSprite, UiStyleKit.AcidGreen, true);
            _hpFill.rectTransform.anchorMin = new Vector2(0f, 0f); _hpFill.rectTransform.anchorMax = new Vector2(1f, 1f);
            _hpFill.rectTransform.pivot = new Vector2(0f, 0.5f); _hpFill.rectTransform.anchoredPosition = Vector2.zero;
            _hpFill.rectTransform.sizeDelta = Vector2.zero;
            _hpDelayFill = CreateImage("HP_DelayFill", barSlot, _roundedSprite, UiStyleKit.PaperPure, true);
            _hpDelayFill.rectTransform.anchorMin = new Vector2(0f, 0f); _hpDelayFill.rectTransform.anchorMax = new Vector2(1f, 1f);
            _hpDelayFill.rectTransform.pivot = new Vector2(0f, 0.5f); _hpDelayFill.rectTransform.anchoredPosition = Vector2.zero;
            _hpDelayFill.rectTransform.sizeDelta = Vector2.zero;
            _hpDelayFill.transform.SetAsFirstSibling();
            _displaySmooth = _currentHealth; _delayDisplay = _currentHealth;

            // ★ 左下血条上方：Shift 飞扑冲撞冷却条（紧凑 12px 高，就绪亮青色 / 冷却渐变充能）
            _diveCooldownBarRoot = CreateRect("DiveCdBar", hud);
            SetRect(_diveCooldownBarRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 96f), new Vector2(310f, 12f));
            _diveCooldownBg = CreateImage("DiveCdBg", _diveCooldownBarRoot, _roundedSprite,
                new Color(0.12f, 0.12f, 0.14f, 0.80f), true);
            SetRect(_diveCooldownBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _diveCooldownFill = CreateImage("DiveCdFill", _diveCooldownBarRoot, _roundedSprite,
                new Color(0.20f, 0.85f, 0.95f, 0.95f), true);  // 亮青色 = 就绪
            _diveCooldownFill.rectTransform.anchorMin = new Vector2(0f, 0f);
            _diveCooldownFill.rectTransform.anchorMax = new Vector2(0f, 1f);
            _diveCooldownFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            _diveCooldownFill.rectTransform.anchoredPosition = Vector2.zero;
            _diveCooldownFill.rectTransform.sizeDelta = Vector2.zero;
            AddThickOutline(_diveCooldownBarRoot.gameObject, UiStyleKit.InkBlack, 1.5f);

            // ★ 标签："空中 Shift 飞扑"（冷却条上方小字，让玩家一眼知道这根条是什么）
            _diveCdLabel = CreateText("DiveCdLabel", hud, "空中 Shift 飞扑", 12,
                new Color(0.20f, 0.85f, 0.95f, 0.95f), TextAnchor.MiddleLeft);
            _diveCdLabel.raycastTarget = false;
            SetRect(_diveCdLabel.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 110f), new Vector2(200f, 16f));

            // 右下武器颜料卡（紧凑端正，6 色圆点稳稳排在卡片内）
            _weaponCard = CreateRect("WeaponCard", hud);
            SetRect(_weaponCard, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 22f), new Vector2(340f, 108f));
            _wcShadow = CreateImage("WC_Shadow", _weaponCard, _roundedSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.85f), true);
            SetRect(_wcShadow.rectTransform, Vector2.zero, Vector2.one, Center,
                new Vector2(UiStyleKit.ShadowOffsetX, UiStyleKit.ShadowOffsetY), Vector2.zero);
            _wcBg = CreateImage("WC_Bg", _weaponCard, _roundedSprite,
                new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 1f), true);
            SetRect(_wcBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(_wcBg.gameObject, UiStyleKit.InkBlack, 3f);
            _wcSlotBadge = CreateImage("WC_SlotBadge", _weaponCard, _roundedSprite, UiStyleKit.Cobalt, true);
            SetRect(_wcSlotBadge.rectTransform, new Vector2(0.05f, 0.56f), new Vector2(0.30f, 0.88f), Center, Vector2.zero, Vector2.zero);
            AddThickOutline(_wcSlotBadge.gameObject, UiStyleKit.InkBlack, 2f);
            _wcSlotText = CreateText("WC_SlotText", _wcSlotBadge.rectTransform, SlotLabel1, 18, Color.white, TextAnchor.MiddleCenter);
            SetRect(_wcSlotText.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _wcPixelBarRoot = CreateRect("WC_PixelBar", _weaponCard);
            SetRect(_wcPixelBarRoot, new Vector2(0.34f, 0.62f), new Vector2(0.94f, 0.82f), Center, Vector2.zero, Vector2.zero);
            _wcPixelBarFill = CreateImage("PB_Fill", _wcPixelBarRoot, _roundedSprite, UiStyleKit.AcidGreen, true);
            _wcPixelBarFill.rectTransform.anchorMin = Vector2.zero; _wcPixelBarFill.rectTransform.anchorMax = Vector2.one;
            _wcPixelBarFill.rectTransform.pivot = Center; _wcPixelBarFill.rectTransform.anchoredPosition = Vector2.zero;
            _wcPixelBarFill.rectTransform.sizeDelta = Vector2.zero;

            Color32[] colors = GetPaintColors();
            _wcPaintDots = new Image[6]; _wcPaintDotRects = new RectTransform[6]; _wcPaintDotRings = new Image[6];
            for (int i = 0; i < 6; i++)
            {
                float x = Mathf.Lerp(0.12f, 0.88f, i / 5f);
                Image dot = CreateImage("WC_Dot" + (i + 1), _weaponCard, _circleSprite, colors[i], false);
                dot.rectTransform.anchorMin = new Vector2(x, 0.26f); dot.rectTransform.anchorMax = new Vector2(x, 0.26f);
                dot.rectTransform.pivot = Center; dot.rectTransform.anchoredPosition = Vector2.zero;
                dot.rectTransform.sizeDelta = new Vector2(26f, 26f);
                _wcPaintDots[i] = dot; _wcPaintDotRects[i] = dot.rectTransform;
                AddThickOutline(dot.gameObject, UiStyleKit.InkBlack, 2f);
                Image ring = CreateImage("WC_Ring" + (i + 1), _weaponCard, _circleSprite, UiStyleKit.PaperPure, false);
                ring.rectTransform.anchorMin = dot.rectTransform.anchorMin; ring.rectTransform.anchorMax = dot.rectTransform.anchorMax;
                ring.rectTransform.pivot = Center; ring.rectTransform.anchoredPosition = Vector2.zero;
                ring.rectTransform.sizeDelta = new Vector2(34f, 34f);
                ring.transform.SetAsLastSibling(); ring.gameObject.SetActive(false);
                _wcPaintDotRings[i] = ring;
            }

            BuildKillFeed(hud);   // 在 Events.cs
            BuildKillBadge(hud);  // 在 Events.cs
            BuildShrinkBanner(hud);
            BuildOutOfZoneWarning(hud);

            // ★ 开场操作提示（屏幕中下部，半透明，每局只显示一次 5.5s）
            _combatHintRoot = CreateRect("CombatHint", hud);
            SetRect(_combatHintRoot, Center, Center, Center, new Vector2(0f, -220f), new Vector2(780f, 80f));
            var hintBg = CreateImage("HintBg", _combatHintRoot, _roundedSprite,
                new Color(0x08f / 255f, 0x08f / 255f, 0x08f / 255f, 0.72f), true);
            SetRect(hintBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(hintBg.gameObject, UiStyleKit.InkBlack, 2f);
            _combatHintGroup = _combatHintRoot.gameObject.AddComponent<CanvasGroup>();
            _combatHintGroup.alpha = 0f;
            _combatHintGroup.blocksRaycasts = false;
            _combatHintGroup.interactable = false;
            _combatHintText = CreateText("HintText", _combatHintRoot,
                "WASD 移动 · 空格跳跃 · Shift 疾跑 / 空中 Shift 飞扑 · 左键开火 · 1/2/3 切武器 · ESC 暂停",
                18, Color.white, TextAnchor.MiddleCenter);
            SetRect(_combatHintText.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), Center, Vector2.zero, Vector2.zero);
            AddThickOutline(_combatHintText.gameObject, UiStyleKit.InkBlack, 2.5f);
        }

        private void BuildShrinkBanner(RectTransform hud)
        {
            _shrinkBannerRoot = CreateRect("ShrinkBanner", hud);
            SetRect(_shrinkBannerRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(760f, 88f));
            _shrinkBannerGroup = _shrinkBannerRoot.gameObject.AddComponent<CanvasGroup>();
            _shrinkBannerGroup.alpha = 0f;
            _shrinkBannerGroup.blocksRaycasts = false;
            _shrinkBannerGroup.interactable = false;

            // 半透明绯红波普横幅底
            var bg = CreateImage("BannerBg", _shrinkBannerRoot, _roundedSprite,
                new Color(0xFF / 255f, 0x3B / 255f, 0x30 / 255f, 0.92f), true);
            SetRect(bg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(bg.gameObject, UiStyleKit.InkBlack, 3f);

            // 横幅里的文字
            _shrinkBannerText = CreateText("BannerText", _shrinkBannerRoot, "⚠ 安全区正在收缩！", 36,
                UiStyleKit.PaperPure, TextAnchor.MiddleCenter);
            SetRect(_shrinkBannerText.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(_shrinkBannerText.gameObject, UiStyleKit.InkBlack, 3f);
        }

        private void BuildOutOfZoneWarning(RectTransform hud)
        {
            _outOfZoneRoot = CreateRect("OutOfZone", hud);
            SetRect(_outOfZoneRoot, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _outOfZoneGroup = _outOfZoneRoot.gameObject.AddComponent<CanvasGroup>();
            _outOfZoneGroup.alpha = 0f;
            _outOfZoneGroup.blocksRaycasts = false;
            _outOfZoneGroup.interactable = false;

            // 屏幕四角红色警示脉冲框（像 HurtFlash 但永久显示 + 脉冲）
            _outOfZoneTL = CreateImage("OZ_TL", _outOfZoneRoot, _solidSprite, UiStyleKit.Crimson, false);
            SetupOZCorner(_outOfZoneTL.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -140f), new Vector2(420f, 140f));

            _outOfZoneTR = CreateImage("OZ_TR", _outOfZoneRoot, _solidSprite, UiStyleKit.Crimson, false);
            SetupOZCorner(_outOfZoneTR.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -140f), new Vector2(420f, 140f));

            _outOfZoneBL = CreateImage("OZ_BL", _outOfZoneRoot, _solidSprite, UiStyleKit.Crimson, false);
            SetupOZCorner(_outOfZoneBL.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero,
                new Vector2(0f, 140f), new Vector2(420f, 140f));

            _outOfZoneBR = CreateImage("OZ_BR", _outOfZoneRoot, _solidSprite, UiStyleKit.Crimson, false);
            // ★ 右下角：anchor=(1,0) 右底 pivot=(1,0)，从右下角向左上延伸
            SetupOZCorner(_outOfZoneBR.rectTransform,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 140f), new Vector2(420f, 140f));

            // 中心提示文字
            _outOfZoneCenterTextRoot = CreateRect("OZ_CenterText", _outOfZoneRoot);
            SetRect(_outOfZoneCenterTextRoot, Center, Center, Center, new Vector2(0f, -120f), new Vector2(600f, 60f));
            _outOfZoneCenterText = CreateText("OZ_Text", _outOfZoneCenterTextRoot,
                "快回到安全区内！", 34, UiStyleKit.Crimson, TextAnchor.MiddleCenter);
            AddThickOutline(_outOfZoneCenterText.gameObject, UiStyleKit.InkBlack, 3f);
        }

        private static void SetupOZCorner(RectTransform rt, Vector2 am, Vector2 aM, Vector2 p, Vector2 ap, Vector2 sd)
        {
            rt.anchorMin = am; rt.anchorMax = aM; rt.pivot = p; rt.anchoredPosition = ap; rt.sizeDelta = sd;
        }

        #endregion

        #region 战斗模式控制

        public void ShowCombatHUD()
        {
            if (_coverRoot != null) _coverRoot.SetActive(false);
            if (_coverGroup != null) { _coverGroup.alpha = 0f; _coverGroup.blocksRaycasts = false; _coverGroup.interactable = false; }
            if (_combatGroup != null) _combatGroup.alpha = 1f;
            if (_roundEndGroup != null) _roundEndGroup.alpha = 0f;
            if (_roundEndPanelRoot != null) _roundEndPanelRoot.gameObject.SetActive(false);
            SetBattleMode(true);
        }

        /// <summary>缩圈横幅：RoundFlowController.Combat 阶段自动调用，2s 自动淡出。</summary>
        public void ShowShrinkBanner(string text)
        {
            if (_shrinkBannerText != null) _shrinkBannerText.text = text;
            _shrinkBannerTimer = 2f;
            if (_shrinkBannerGroup != null) _shrinkBannerGroup.alpha = 1f;
        }

        // ★ 空投/事件横幅（复用缩圈横幅底层）
        public void ShowAirdropBanner(string text) { ShowShrinkBanner(text); }
        public void ShowEventBanner(string text) { ShowShrinkBanner(text); }

        // ★ 开场操作提示（每局只显示一次）
        public void ShowCombatHint()
        {
            if (_combatHintConsumed) return;
            _combatHintConsumed = true;
            _combatHintTimer = 5.5f;  // ★ 5.5s 总计（前 4s 满透明 + 后 1.5s 淡出）
            if (_combatHintGroup != null) _combatHintGroup.alpha = 1f;
        }

        // ★ Update 内被 GameFrontendHUD 调用：开场提示 5.5s（前 4s 满透明，后 1.5s 淡出）
        public void TickCombatHint(float dt)
        {
            if (_combatHintTimer > 0f)
            {
                _combatHintTimer -= dt;
                if (_combatHintTimer < 0f) _combatHintTimer = 0f;
                if (_combatHintGroup != null)
                {
                    // 前 4s（Total=5.5s，剩下 > 1.5s）→ 满透明；后 1.5s → 渐隐
                    float remain = _combatHintTimer;
                    float fadeStart = 1.5f;
                    if (remain > fadeStart) _combatHintGroup.alpha = 1f;
                    else _combatHintGroup.alpha = remain / fadeStart;  // 1.5→0 线性
                }
            }
        }

        public void ResetCombatHint()
        {
            _combatHintConsumed = false;
            _combatHintTimer = 0f;
            if (_combatHintGroup != null) _combatHintGroup.alpha = 0f;
        }

        public void SetBattleMode(bool battle)
        {
            _battleMode = battle;
            _pointerWasLocked = false;
            if (_hudRoot != null) _hudRoot.SetActive(battle);
            if (battle) { Time.timeScale = 1f; DismissCover(); }
            else { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            RefreshPhaseAccent();
        }

        private void RefreshPhaseAccent()
        {
            var rfc = RoundFlowController.Instance;
            if (rfc == null || _phaseAccentBar == null) return;
            switch (rfc.CurrentPhase)
            {
                case RoundFlowController.Phase.Drawing:   _phaseAccentBar.color = UiStyleKit.Cobalt; break;
                case RoundFlowController.Phase.Combat:    _phaseAccentBar.color = UiStyleKit.Crimson; break;
                case RoundFlowController.Phase.Showcase:  _phaseAccentBar.color = UiStyleKit.Lemon; break;
                case RoundFlowController.Phase.RoundEnd:  _phaseAccentBar.color = UiStyleKit.Charcoal; break;
                default:                                   _phaseAccentBar.color = UiStyleKit.InkBlack; break;
            }
        }

        public static void SetSelectedPaintId(int id)
        {
            if (_instance == null) return;
            _instance._selectedPaintId = Mathf.Clamp(id, 1, 6);
            if (_instance._wcPaintDots == null) return;
            for (int i = 0; i < _instance._wcPaintDots.Length; i++)
            {
                if (_instance._wcPaintDotRects[i] == null) continue;
                bool sel = (i + 1) == _instance._selectedPaintId;
                _instance._wcPaintDotRects[i].sizeDelta = new Vector2(sel ? 46f : 24f, sel ? 46f : 24f);
                if (_instance._wcPaintDotRings[i] != null) _instance._wcPaintDotRings[i].gameObject.SetActive(sel);
            }
        }

        #endregion
    }
}
