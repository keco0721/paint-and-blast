using System;
using UnityEngine;
using UnityEngine.UI;
using PaintBlast.Combat;
using PaintBlast.Config;

namespace PaintBlast.UI
{
    public partial class GameFrontendHUD
    {
        // ★ 静态缓存 UI 资源 —— 避免每次 BuildCover 都 Resources.Load
        private static Texture2D _cachedLogoTex;

        #region 封面字段

        private GameObject _coverRoot;
        private CanvasGroup _coverGroup;

        // 呼吸脉冲（开始按钮）与 Logo 轻柔漂浮
        private RectTransform _startButtonRT;
        private float _startButtonPulseTimer;
        private RectTransform _logoFloatRT;
        private float _logoBaseY;
        private float _logoFloatTimer;

        public void UpdateCoverAnimations(float dt)
        {
            if (_coverRoot == null || !_coverRoot.activeSelf) return;
            if (_startButtonRT != null)
            {
                _startButtonPulseTimer += dt;
                float pulse = 1f + 0.025f * (Mathf.Sin(_startButtonPulseTimer * 3f) + 1f) * 0.5f;
                _startButtonRT.localScale = Vector3.one * pulse;
            }
            if (_logoFloatRT != null)
            {
                _logoFloatTimer += dt;
                var pos = _logoFloatRT.anchoredPosition;
                pos.y = _logoBaseY + Mathf.Sin(_logoFloatTimer * 2.2f) * 4f;
                _logoFloatRT.anchoredPosition = pos;
            }
        }

        #endregion

        #region 封面构建

        private void BuildCover()
        {
            RectTransform cover = CreateRect("CoverRoot", _canvas.transform);
            SetRect(cover, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _coverRoot = cover.gameObject;
            _coverGroup = cover.gameObject.AddComponent<CanvasGroup>();
            _coverGroup.blocksRaycasts = true;
            _coverGroup.interactable = true;

            // 第一区：左上角真·商业 3D 艺术字 Logo（100% 透明底，静态缓存避免重复 Resources.Load）
            if (_cachedLogoTex == null) _cachedLogoTex = Resources.Load<Texture2D>("UI/ChromaParty_Logo");
            Texture2D logoTex = _cachedLogoTex;
            if (logoTex != null)
            {
                var logoRT = CreateRect("LobbyLogo", cover);
                logoRT.anchorMin = new Vector2(0f, 1f);
                logoRT.anchorMax = new Vector2(0f, 1f);
                logoRT.pivot = new Vector2(0f, 1f);
                logoRT.anchoredPosition = new Vector2(36f, -22f);
                float logoW = 390f;
                float ratio = (float)logoTex.height / Mathf.Max(1, logoTex.width);
                logoRT.sizeDelta = new Vector2(logoW, logoW * ratio);
                var raw = logoRT.gameObject.AddComponent<UnityEngine.UI.RawImage>();
                raw.texture = logoTex;
                raw.raycastTarget = false;
                raw.color = Color.white;
                _logoFloatRT = logoRT;
                _logoBaseY = -22f;
            }
            else
            {
                Text fallbackTitle = CreateText("FallbackTitle", cover, "色彩派对", 56, Color.white, TextAnchor.UpperLeft);
                SetRect(fallbackTitle.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(36f, -28f), new Vector2(380f, 70f));
                AddThickOutline(fallbackTitle.gameObject, UiStyleKit.InkBlack, 3f);
            }

            // 第二区：左下角极简互动提示胶囊
            RectTransform hint = CreateRect("HintCapsule", cover);
            SetRect(hint, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(36f, 24f), new Vector2(290f, 36f));
            var hintBg = CreateImage("HintBg", hint, _roundedSprite, new Color(0.10f, 0.10f, 0.10f, 0.58f), true);
            SetRect(hintBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            var hintTxt = CreateText("HintTxt", hint, "左右拖动旋转团子 · 点击互动", 14, Color.white, TextAnchor.MiddleCenter);
            SetRect(hintTxt.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            // 第三区：右上角清爽顶栏（最高积分 + 音效开关）
            RectTransform topBar = CreateRect("TopBar", cover);
            SetRect(topBar, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-32f, -24f), new Vector2(328f, 44f));

            RectTransform scoreChip = CreateRect("ScoreChip", topBar);
            SetRect(scoreChip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(190f, 44f));
            var scBg = CreateImage("ScoreBg", scoreChip, _roundedSprite, new Color(1f, 1f, 1f, 0.92f), true);
            SetRect(scBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(scBg.gameObject, UiStyleKit.InkBlack, 2f);
            var scTxt = CreateText("ScoreTxt", scoreChip, "最高积分: 0", 16, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(scTxt.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _bestScoreText = scTxt;   // ★ 存引用，ShowCover() 时读 PlayerPrefs

            Button muteTopBtn = CreateButton("MuteTopBtn", topBar, "音效: 开",
                UiStyleKit.Cobalt, Color.white, 124f, 44f, 16);
            _muteTopBtn = muteTopBtn;  // ★ 存引用
            var mrt = muteTopBtn.GetComponent<RectTransform>();
            SetRect(mrt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(0f, 0f), new Vector2(124f, 44f));
            AddThickOutline(muteTopBtn.gameObject, UiStyleKit.InkBlack, 2f);
            muteTopBtn.gameObject.AddComponent<JuicyButton>();
            muteTopBtn.onClick.AddListener(() =>
            {
                AudioListener.pause = !AudioListener.pause;
                var lbl = muteTopBtn.GetComponentInChildren<Text>();
                if (lbl != null) lbl.text = AudioListener.pause ? "音效: 关" : "音效: 开";
            });
            _muteTopLabel = muteTopBtn.GetComponentInChildren<Text>();

            // 第四区：右侧功能磁贴区（严格从上到下排列，零重叠！）
            RectTransform rightPanel = CreateRect("RightPanel", cover);
            SetRect(rightPanel, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-36f, -24f), new Vector2(340f, 390f));

            // ★ 主控件组（ModeCard / WeaponBtn / SkinBtn / BtnShadow / StartButton 都包在这个里）
            // 抽屉展开时整个组 SetActive(false)，保证左侧 65% 的 3D 舞台角色完全不被 UI 遮挡
            RectTransform rightMainGroup = CreateRect("RightMainGroup", rightPanel);
            SetRect(rightMainGroup, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _rightMainGroup = rightMainGroup.gameObject;

            // 1) 模式展示卡（★ 可点击轮换玩法模式，数据驱动 GameModesConfigData；高 164f 避免描述与底部箭头重叠）
            RectTransform shadow = CreateRect("ModeCardShadow", rightMainGroup);
            SetRect(shadow, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(5f, -5f), new Vector2(340f, 164f));
            var shImg = CreateImage("SImg", shadow, _roundedSprite, new Color(0.10f, 0.10f, 0.10f, 0.30f), true);
            SetRect(shImg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            RectTransform modeCard = CreateRect("ModeCard", rightMainGroup);
            SetRect(modeCard, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, 0f), new Vector2(340f, 164f));
            Image modeBg = CreateImage("ModeBg", modeCard, _roundedSprite,
                new Color(0.98f, 0.97f, 0.94f, 0.95f), true);
            SetRect(modeBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(modeBg.gameObject, UiStyleKit.InkBlack, 3f);

            RectTransform tag = CreateRect("ModeTag", modeCard);
            SetRect(tag, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -16f), new Vector2(92f, 26f));
            var tagBg = CreateImage("TagBg", tag, _roundedSprite, UiStyleKit.Cobalt, true);
            SetRect(tagBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            var tagTxt = CreateText("TagTxt", tag, "当前模式", 13, Color.white, TextAnchor.MiddleCenter);
            SetRect(tagTxt.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            // ★ 模式名 + 副标题 + 描述（Text 组件存引用，切模式时 SetText）
            // ★ 模式名（粗体大）
            Text modeTitle = CreateText("ModeTitle", modeCard, "...", 26, UiStyleKit.InkBlack, TextAnchor.MiddleLeft);
            SetRect(modeTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -48f), new Vector2(-36f, 30f));
            modeTitle.horizontalOverflow = HorizontalWrapMode.Wrap;

            // ★ 一句话目标（副标题换行，告诉玩家这一局赢什么）
            Text modeSubtitle = CreateText("ModeSubtitle", modeCard, "...", 14,
                new Color(0.25f, 0.25f, 0.30f, 1f), TextAnchor.UpperLeft);
            SetRect(modeSubtitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -82f), new Vector2(-36f, 32f));
            modeSubtitle.horizontalOverflow = HorizontalWrapMode.Wrap;
            modeSubtitle.verticalOverflow = VerticalWrapMode.Truncate;

            // ★ 时长 + 计分规则（小字独立行）
            Text modeDesc = CreateText("ModeDesc", modeCard, "...", 12,
                new Color(0.45f, 0.45f, 0.50f, 1f), TextAnchor.UpperLeft);
            SetRect(modeDesc.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -118f), new Vector2(-36f, 30f));
            modeDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
            modeDesc.verticalOverflow = VerticalWrapMode.Truncate;

            // ★ 左右小箭头按钮（◀ / ▶），点击轮换玩法模式，实时刷新卡片
            RectTransform arrowL = CreateRect("ArrowL", modeCard);
            SetRect(arrowL, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-52f, 14f), new Vector2(34f, 34f));
            var aLImg = CreateImage("ALImg", arrowL, _roundedSprite, new Color(1f,1f,1f,0.9f), true);
            SetRect(aLImg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(aLImg.gameObject, UiStyleKit.InkBlack, 2f);
            Button leftBtn = arrowL.gameObject.AddComponent<Button>();
            var aLTxt = CreateText("ALTxt", arrowL, "◀", 18, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(aLTxt.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            RectTransform arrowR = CreateRect("ArrowR", modeCard);
            SetRect(arrowR, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-14f, 14f), new Vector2(34f, 34f));
            var aRImg = CreateImage("ARImg", arrowR, _roundedSprite, new Color(1f,1f,1f,0.9f), true);
            SetRect(aRImg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(aRImg.gameObject, UiStyleKit.InkBlack, 2f);
            Button rightBtn = arrowR.gameObject.AddComponent<Button>();
            var aRTxt = CreateText("ARTxt", arrowR, "▶", 18, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(aRTxt.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            // ★ 帮助提示（左下小字，纯引导用）
            Text modeHintTxt = CreateText("ModeHint", modeCard, "点击左右切换模式", 11,
                new Color(0.5f, 0.5f, 0.55f, 0.8f), TextAnchor.LowerLeft);
            SetRect(modeHintTxt.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(18f, 12f), new Vector2(140f, 18f));

            // ★ 把 ModeCard 的 UI 组件存引用到字段，方便 RefreshModeCard() 切换时刷新
            _modeTitleRT = modeTitle.rectTransform;
            _modeSubtitleRT = modeSubtitle.rectTransform;
            _modeDescRT = modeDesc.rectTransform;
            _modeTagBgImage = tagBg;
            _modeCardImage = modeBg;
            _modeTitleTxt = modeTitle;
            _modeSubtitleTxt = modeSubtitle;
            _modeDescTxt = modeDesc;

            leftBtn.onClick.AddListener(() => { GameModeSelectionState.Cycle(-1); RefreshModeCard(); });
            rightBtn.onClick.AddListener(() => { GameModeSelectionState.Cycle(+1); RefreshModeCard(); });

            // ★ 注册 OnModeChanged 事件（命名方法 + OnDestroy 退订，避免内存泄漏）
            GameModeSelectionState.OnModeChanged += HandleModeChanged;
            RefreshModeCard();

            // 2) 并排两颗果冻次按钮（ModeCard 加高 16f → 从 -184 起）
            Button weaponBtn = CreateButton("WeaponBtn", rightMainGroup, "武器画坊",
                UiStyleKit.Lemon, UiStyleKit.InkBlack, 162f, 72f, 21);
            var wRT = weaponBtn.GetComponent<RectTransform>();
            SetRect(wRT, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(0f, -184f), new Vector2(162f, 72f));
            AddThickOutline(weaponBtn.gameObject, UiStyleKit.InkBlack, 2f);
            AddJellyHighlight(wRT, new Color(1f, 1f, 1f, 0.50f));
            weaponBtn.gameObject.AddComponent<JuicyButton>();
            weaponBtn.onClick.AddListener(() =>
            {
                // ★ 先隐藏 3D 团子大厅 + 关闭 CoverGroup.blocksRaycasts，否则大厅相机仍在前台拦截画板
                DismissCover();
                LobbyStageController.Hide();
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true; Time.timeScale = 1f;
                var rfc = RoundFlowController.Instance;
                if (rfc != null) rfc.StartMatch();
            });

            Button skinBtn = CreateButton("SkinBtn", rightMainGroup, "角色选择",
                UiStyleKit.AcidGreen, Color.white, 162f, 72f, 21);
            var sRT = skinBtn.GetComponent<RectTransform>();
            SetRect(sRT, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -184f), new Vector2(162f, 72f));
            AddThickOutline(skinBtn.gameObject, UiStyleKit.InkBlack, 2f);
            AddJellyHighlight(sRT, new Color(1f, 1f, 1f, 0.45f));
            skinBtn.gameObject.AddComponent<JuicyButton>();
            skinBtn.onClick.AddListener(ToggleSkinPalette);

            // ★ SkinPalette 抽屉（留在 rightPanel 下；展开时 SetActive(false) 主控件组，保证左侧 65% 的 3D 舞台完全不被遮挡）
            BuildSkinPalette(rightPanel, sRT);

            // 3) 黄金 C 位超大果冻主按钮（ModeCard 加高 → 从 -280 起）
            RectTransform btnShadow = CreateRect("BtnShadow", rightMainGroup);
            SetRect(btnShadow, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -288f), new Vector2(340f, 96f));
            var bsImg = CreateImage("BSImg", btnShadow, _roundedSprite, new Color(0.72f, 0.11f, 0.09f, 1f), true);
            SetRect(bsImg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            Button startButton = CreateButton("StartButton", rightMainGroup, "开始派对！",
                UiStyleKit.Crimson, Color.white, 340f, 96f, 34);
            _startButtonRT = startButton.GetComponent<RectTransform>();
            SetRect(_startButtonRT, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -280f), new Vector2(340f, 96f));
            AddThickOutline(startButton.gameObject, UiStyleKit.InkBlack, 3f);
            AddJellyHighlight(_startButtonRT, new Color(1f, 1f, 1f, 0.45f));
            Text startTxt = startButton.GetComponentInChildren<Text>();
            if (startTxt != null)
            {
                var tShadow = startTxt.gameObject.AddComponent<UnityEngine.UI.Shadow>();
                tShadow.effectColor = new Color(0.54f, 0.10f, 0.08f, 1f);
                tShadow.effectDistance = new Vector2(2f, -2f);
            }
            var juicy = startButton.gameObject.AddComponent<JuicyButton>();
            juicy.hoverScale = 1.05f; juicy.pressScale = 0.94f;
            startButton.onClick.AddListener(OnStartClicked);
        }

        /// <summary>按钮顶部果冻高光弧条（8% 高度处半透明白）。</summary>
        private void AddJellyHighlight(RectTransform btnRT, Color color)
        {
            var hl = CreateRect("HL", btnRT);
            hl.anchorMin = new Vector2(0.08f, 0.92f); hl.anchorMax = new Vector2(0.92f, 0.98f);
            hl.pivot = new Vector2(0.5f, 0.5f); hl.anchoredPosition = Vector2.zero; hl.sizeDelta = Vector2.zero;
            var img = CreateImage("HL_Img", hl, _solidSprite, color, false);
            SetRect(img.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
        }

        // ── 角色选择 + 颜艺预览 + 团子色盘面板 ──
        private RectTransform _skinPalette;
        private Image[] _charCardBgs;
        private string[] _charCardIds;
        private GameObject _exprPreviewRow;
        private Text _selectedCharLabel;
        private Text _bestScoreText;   // ★ 最高积分真数据
        private Button _muteTopBtn;   // ★ 顶部音效开关按钮引用
        private Text _muteTopLabel;   // ★ 顶部音效按钮文字

        // ★ 右侧主控件组（抽屉展开时 SetActive(false)，保证左侧 3D 角色不被 UI 遮挡）
        private GameObject _rightMainGroup;

        // ★ 模式展示卡动态字段（RefreshModeCard 切换时刷新）
        private RectTransform _modeTitleRT;
        private RectTransform _modeSubtitleRT;
        private RectTransform _modeDescRT;
        private Image _modeCardImage;
        private Image _modeTagBgImage;
        private Text _modeTitleTxt;
        private Text _modeSubtitleTxt;
        private Text _modeDescTxt;

        private static readonly Color32[] _skinColors = {
            new Color32(0xFF, 0x5A, 0x7E, 0xFF), // 草莓粉
            new Color32(0x00, 0x7A, 0xFF, 0xFF), // 蓝莓蓝
            new Color32(0xFF, 0xCC, 0x00, 0xFF), // 柠檬黄
            new Color32(0x34, 0xC7, 0x59, 0xFF), // 抹茶绿
            new Color32(0xF7, 0xF4, 0xEC, 0xFF), // 奶油白
        };

        private void BuildSkinPalette(Transform parent, RectTransform anchorBtn)
        {
            // ★ 原地抽屉（完全覆盖 rightPanel 位置；展开时隐藏 rightMainGroup，左侧 3D 舞台 100% 可见）
            _skinPalette = CreateRect("SkinPalette", parent);
            _skinPalette.anchorMin = new Vector2(1f, 1f);
            _skinPalette.anchorMax = new Vector2(1f, 1f);
            _skinPalette.pivot = new Vector2(1f, 1f);
            _skinPalette.anchoredPosition = new Vector2(0f, 0f);
            _skinPalette.sizeDelta = new Vector2(340f, 390f);

            var pBg = CreateImage("PalBg", _skinPalette, _roundedSprite,
                new Color(0xFA / 255f, 0xF7 / 255f, 0xF0 / 255f, 0.98f), true);
            SetRect(pBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(pBg.gameObject, UiStyleKit.InkBlack, 2.5f);

            // ── 顶部标题栏 + 返回按钮 ──
            RectTransform header = CreateRect("Header", _skinPalette);
            SetRect(header, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -12f), new Vector2(-28f, 32f));

            Text title = CreateText("Title", header, "角色选择", 22, UiStyleKit.InkBlack, TextAnchor.MiddleLeft);
            SetRect(title.rectTransform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f),
                new Vector2(0f, 0f), new Vector2(-80f, 32f));

            Button backBtn = CreateButton("BackBtn", header, "返回",
                UiStyleKit.Cobalt, Color.white, 64f, 30f, 14);
            SetRect(backBtn.GetComponent<RectTransform>(), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(64f, 30f));
            AddThickOutline(backBtn.gameObject, UiStyleKit.InkBlack, 2f);
            backBtn.onClick.AddListener(ToggleSkinPalette);

            // 当前角色名（标题栏下方一行小字）
            _selectedCharLabel = CreateText("SelectedCharLbl", _skinPalette, "选择角色", 14,
                new Color(0.45f, 0.45f, 0.50f, 1f), TextAnchor.MiddleLeft);
            SetRect(_selectedCharLabel.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -50f), new Vector2(-28f, 20f));

            // ── 角色卡片：2 列自动换行网格（5 卡 → 2×3 布局，彻底通用化） ──
            CharacterDef[] chars = CharactersConfig.Instance.characters;
            int count = chars != null ? chars.Length : 0;
            _charCardBgs = new Image[count];
            _charCardIds = new string[count];

            float gridPadX = 14f;       // 左右内边距
            float cellGap = 8f;         // 两卡间距
            float cardW = (360f - gridPadX * 2f - cellGap) / 2f;  // ≈ 162f（两列自动换行）
            float cardH = 64f;

            for (int i = 0; i < count; i++)
            {
                CharacterDef def = chars[i];
                string charId = def.id;
                _charCardIds[i] = charId;

                int col = i % 2;   // 0 或 1（两列自动换行）
                int row = i / 2;   // 0, 1, 2...（自动扩展到任意行数）

                RectTransform cardRT = CreateRect("CharCard_" + charId, _skinPalette);
                float x = gridPadX + col * (cardW + cellGap);
                float y = -74f - row * (cardH + cellGap);  // 从标题下方 74f 起
                SetRect(cardRT, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, y), new Vector2(cardW, cardH));

                Image cardBg = CreateImage("CardBg", cardRT, _roundedSprite, def.GetAccentColor(), true);
                cardBg.raycastTarget = true;
                SetRect(cardBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
                AddThickOutline(cardBg.gameObject, UiStyleKit.InkBlack, 2f);
                _charCardBgs[i] = cardBg;

                Text nameTxt = CreateText("Name", cardRT, def.displayName, 16, Color.white, TextAnchor.MiddleCenter);
                nameTxt.raycastTarget = false;
                SetRect(nameTxt.rectTransform, new Vector2(0f, 0.40f), new Vector2(1f, 1f), Center, Vector2.zero, Vector2.zero);
                AddThickOutline(nameTxt.gameObject, UiStyleKit.InkBlack, 1.5f);

                Text subTxt = CreateText("Sub", cardRT, def.subtitle, 11, new Color(1f, 1f, 1f, 0.92f), TextAnchor.MiddleCenter);
                subTxt.raycastTarget = false;
                SetRect(subTxt.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.44f), Center, Vector2.zero, Vector2.zero);

                Button btn = cardRT.gameObject.AddComponent<Button>();
                btn.targetGraphic = cardBg;
                cardRT.gameObject.AddComponent<JuicyButton>();
                btn.onClick.AddListener(() => OnCharacterCardClicked(charId));
            }

            // ── 4 个颜艺表情预览按钮（横排，在最后一行角色卡下方） ──
            int cardRows = (count + 1) / 2;   // 通用：5卡→3行, 4卡→2行, 3卡→2行
            float exprRowY = -74f - cardRows * (cardH + cellGap) - 12f;
            RectTransform exprRow = CreateRect("ExprPreviewRow", _skinPalette);
            SetRect(exprRow, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f),
                new Vector2(gridPadX, exprRowY), new Vector2(-gridPadX * 2f, 34f));
            _exprPreviewRow = exprRow.gameObject;

            string[] exprLabels = { "正常", "开火", "受击", "淘汰" };
            AnimeExpressionType[] exprTypes = {
                AnimeExpressionType.Normal, AnimeExpressionType.Fire,
                AnimeExpressionType.Hit, AnimeExpressionType.KO
            };
            float eGap = 6f;
            float eTotal = 360f - gridPadX * 2f;
            float eW = (eTotal - eGap * 3f) / 4f;
            for (int i = 0; i < 4; i++)
            {
                AnimeExpressionType expr = exprTypes[i];
                Button eBtn = CreateButton("ExprBtn_" + i, exprRow, exprLabels[i],
                    new Color32(0xEB, 0xE6, 0xDA, 0xFF), UiStyleKit.InkBlack, eW, 34f, 14);
                var ert = eBtn.GetComponent<RectTransform>();
                SetRect(ert, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(i * (eW + eGap), 0f), new Vector2(eW, 34f));
                AddThickOutline(eBtn.gameObject, UiStyleKit.InkBlack, 1.5f);
                eBtn.onClick.AddListener(() =>
                {
                    var lobby = LobbyStageController.Instance;
                    if (lobby != null) lobby.SetPreviewExpression(expr);
                });
            }

            // ── 经典团子 5 色圆点（最底部，anchor 底边向上） ──
            RectTransform mochiRow = CreateRect("MochiColorRow", _skinPalette);
            SetRect(mochiRow, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f),
                new Vector2(gridPadX, 14f), new Vector2(-gridPadX * 2f, 44f));

            for (int i = 0; i < _skinColors.Length; i++)
            {
                int idx = i;
                var chip = CreateImage($"PalChip_{i}", mochiRow, _circleSprite, _skinColors[i], false);
                chip.raycastTarget = true;
                chip.rectTransform.anchorMin = chip.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                chip.rectTransform.pivot = new Vector2(0f, 0.5f);
                chip.rectTransform.anchoredPosition = new Vector2(i * 56f + 6f, 0f);
                chip.rectTransform.sizeDelta = new Vector2(40f, 40f);
                AddThickOutline(chip.gameObject, UiStyleKit.InkBlack, 2f);
                var btn = chip.gameObject.AddComponent<Button>();
                btn.targetGraphic = chip;
                btn.onClick.AddListener(() =>
                {
                    OnCharacterCardClicked("default_mochi");
                    var lobby = LobbyStageController.Instance;
                    if (lobby != null) lobby.SetPreviewSkinColor(_skinColors[idx], _skinColors[idx]);
                });
            }

            RefreshCharacterSelectionUI();
            _skinPalette.gameObject.SetActive(false);
        }

        /// <summary>抽屉开关：展开时隐藏右侧主控件组，保证左侧 65% 的 3D 舞台角色完全不被 UI 遮挡。</summary>
        private void ToggleSkinPalette()
        {
            if (_skinPalette == null) return;
            bool next = !_skinPalette.gameObject.activeSelf;
            _skinPalette.gameObject.SetActive(next);
            if (_rightMainGroup != null) _rightMainGroup.SetActive(!next);  // ★ 展开 → 主控件隐藏
            if (next) RefreshCharacterSelectionUI();
        }

        /// <summary>OnModeChanged 命名回调（OnDestroy 中退订）。</summary>
        private void HandleModeChanged(string modeId) { RefreshModeCard(); }

        private void OnCharacterCardClicked(string characterId)
        {
            var lobby = LobbyStageController.Instance;
            if (lobby != null)
            {
                lobby.SetPreviewCharacter(characterId);
            }
            else
            {
                CharacterSelectionState.Select(characterId);
            }
            RefreshCharacterSelectionUI();
        }

        private void RefreshCharacterSelectionUI()
        {
            CharacterDef activeDef = CharacterSelectionState.SelectedCharacter;
            if (_selectedCharLabel != null && activeDef != null)
            {
                _selectedCharLabel.text = "当前角色：" + activeDef.displayName + "（" + activeDef.subtitle + "）";
            }

            if (_charCardBgs != null && _charCardIds != null)
            {
                for (int i = 0; i < _charCardBgs.Length; i++)
                {
                    if (_charCardBgs[i] == null) continue;
                    bool isSelected = activeDef != null && _charCardIds[i] == activeDef.id;
                    CharacterDef def = CharactersConfig.Instance.GetById(_charCardIds[i]);
                    Color baseCol = def != null ? def.GetAccentColor() : Color.gray;
                    _charCardBgs[i].color = isSelected ? baseCol : Color.Lerp(baseCol, Color.gray, 0.45f);
                    _charCardBgs[i].transform.localScale = isSelected ? Vector3.one * 1.04f : Vector3.one * 0.96f;
                }
            }

            bool isGlb = activeDef != null && activeDef.isGlb;
            if (_exprPreviewRow != null) _exprPreviewRow.SetActive(isGlb);
        }

        // ★ 刷新模式展示卡（数据驱动 GameModesConfigData）
        private void RefreshModeCard()
        {
            var def = PaintBlast.Config.GameModeSelectionState.SelectedMode;
            if (def == null) return;
            if (_modeTitleTxt != null) _modeTitleTxt.text = def.displayName ?? "...";

            // ★ 副标题 = 一句话目标（告诉玩家赢什么）
            if (_modeSubtitleTxt != null)
            {
                string goal = def.description ?? "";
                // 目标文案："推人出界得分，缩圈淘汰，积分最高者胜" —— 用配置的 description，
                // 如果没有就用默认引导
                if (string.IsNullOrWhiteSpace(goal)) goal = "推人出界得分，缩圈淘汰，积分最高者胜";
                _modeSubtitleTxt.text = "目标：" + goal;
            }

            // ★ Desc = 时长 + 计分规则（时长固定 5 分钟，计分规则写清楚）
            if (_modeDescTxt != null)
            {
                _modeDescTxt.text = "时长 5 分钟 · 推人出界 +3 分 · 缩圈出局";
            }

            // 卡片随模式配色动态变色（accentHex 驱动）
            Color accent = def.GetAccentColor();
            if (_modeCardImage != null)
                _modeCardImage.color = Color.Lerp(new Color(0.98f, 0.97f, 0.94f, 0.95f), accent * 0.65f, 0.25f);
            if (_modeTagBgImage != null)
                _modeTagBgImage.color = accent;
        }

        private void BuildHowToPlayCards(RectTransform cover)
        {
            // ★ 压缩成一行玩法提示胶囊（高 36px，比之前 160px 小 77%）
            RectTransform bar = CreateRect("HowToPlayBar", cover);
            SetRect(bar, Center, Center, Center, new Vector2(0f, -65f), new Vector2(720f, 40f));

            // 胶囊背景
            Image bg = CreateImage("BarBg", bar, _roundedSprite,
                new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 0.92f), true);
            SetRect(bg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(bg.gameObject, UiStyleKit.InkBlack, 2f);

            // 三段玩法（★ 去 Emoji：黑体不支持，用干净中文 + 彩色圆点装饰）
            string[] tips = { "随手画枪", "彩弹推人", "缩圈求生" };
            Color32[] dots = { UiStyleKit.Crimson, UiStyleKit.Cobalt, UiStyleKit.Lemon };
            float segW = 720f / tips.Length;

            for (int i = 0; i < tips.Length; i++)
            {
                RectTransform seg = CreateRect("Seg_" + i, bar);
                SetRect(seg, Center, Center, Center, new Vector2(-segW + segW * i + segW * 0.5f, 0f), new Vector2(segW, 36f));

                // 左侧彩色圆点
                Text dot = CreateText("Dot_" + i, seg, "●", 20, new Color32(dots[i].r, dots[i].g, dots[i].b, 0xFF), TextAnchor.MiddleCenter);
                SetRect(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(24f, 24f));
                AddThickOutline(dot.gameObject, UiStyleKit.InkBlack, 1f);

                // 玩法文字（墨黑粗体）
                Text t = CreateText("Tip_" + i, seg, tips[i], 18, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
                SetRect(t.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), Center, new Vector2(24f, 0f), new Vector2(-24f, 0f));

                // 右侧装饰短线
                if (i < tips.Length - 1)
                {
                    var line = CreateImage("Div_" + i, bar, _solidSprite, UiStyleKit.InkBlack, false);
                    line.rectTransform.anchorMin = new Vector2(0f, 0.5f); line.rectTransform.anchorMax = new Vector2(0f, 0.5f);
                    line.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    line.rectTransform.anchoredPosition = new Vector2(-segW + segW * (i + 1), 0f);
                    line.rectTransform.sizeDelta = new Vector2(2f, 18f);
                }
            }

            // ★ 右下角软萌 Q 弹团子剪影占位（用 circleSprite + 暖米白 + 腮红 + 小眼睛）
            RectTransform chara = CreateRect("CharaSilhouette", cover);
            SetRect(chara, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-68f, 20f), new Vector2(120f, 160f));

            // 团子大头（暖米白 + 墨黑描边）
            var head = CreateImage("Head", chara, _circleSprite,
                new Color(UiStyleKit.PaperPure.r / 255f, UiStyleKit.PaperPure.g / 255f, UiStyleKit.PaperPure.b / 255f, 1f), true);
            SetRect(head.rectTransform, new Vector2(0.5f, 0.55f), new Vector2(0.5f, 0.55f), Center,
                Vector2.zero, new Vector2(92f, 84f));
            AddThickOutline(head.gameObject, UiStyleKit.InkBlack, 3f);

            // 腮红（左右两个）
            var blushL = CreateImage("BlushL", head.gameObject.GetComponent<RectTransform>(), _circleSprite,
                new Color32(0xFF, 0x9E, 0xAB, 0x90), false);
            SetRect(blushL.rectTransform, new Vector2(0f, 0.4f), new Vector2(0f, 0.4f), Center,
                new Vector2(12f, 0f), new Vector2(18f, 12f));
            var blushR = CreateImage("BlushR", head.gameObject.GetComponent<RectTransform>(), _circleSprite,
                new Color32(0xFF, 0x9E, 0xAB, 0x90), false);
            SetRect(blushR.rectTransform, new Vector2(1f, 0.4f), new Vector2(1f, 0.4f), Center,
                new Vector2(-12f, 0f), new Vector2(18f, 12f));

            // 豆豆眼（两个小黑圆）
            var eyeL = CreateImage("EyeL", head.gameObject.GetComponent<RectTransform>(), _circleSprite, UiStyleKit.InkBlack, false);
            SetRect(eyeL.rectTransform, new Vector2(0f, 0.65f), new Vector2(0f, 0.65f), Center,
                new Vector2(14f, 0f), new Vector2(10f, 10f));
            var eyeR = CreateImage("EyeR", head.gameObject.GetComponent<RectTransform>(), _circleSprite, UiStyleKit.InkBlack, false);
            SetRect(eyeR.rectTransform, new Vector2(1f, 0.65f), new Vector2(1f, 0.65f), Center,
                new Vector2(-14f, 0f), new Vector2(10f, 10f));

            // 糖豆人胖身体（暖米白 + 墨黑描边）
            var body = CreateImage("Body", chara, _circleSprite,
                new Color(UiStyleKit.PaperPure.r / 255f, UiStyleKit.PaperPure.g / 255f, UiStyleKit.PaperPure.b / 255f, 1f), true);
            SetRect(body.rectTransform, new Vector2(0.5f, 0.18f), new Vector2(0.5f, 0.18f), Center,
                Vector2.zero, new Vector2(76f, 70f));
            AddThickOutline(body.gameObject, UiStyleKit.InkBlack, 3f);
        }

        #endregion

        #region 封面交互

        public void ShowCover()
        {
            // ★ 统一状态切换入口
            _phase = HUDPhase.Cover;

            if (_coverRoot != null) _coverRoot.SetActive(true);
            if (_coverGroup != null) { _coverGroup.alpha = 1f; _coverGroup.blocksRaycasts = true; _coverGroup.interactable = true; }
            if (_combatGroup != null) { _combatGroup.alpha = 0f; _combatGroup.blocksRaycasts = false; _combatGroup.interactable = false; }
            if (_roundEndGroup != null) { _roundEndGroup.alpha = 0f; _roundEndGroup.blocksRaycasts = false; _roundEndGroup.interactable = false; }
            _pauseOpen = false;
            _battleMode = false;

            // ★ 封面显示时刷新"最高积分"真数据（PlayerPrefs）+ 音效开关状态
            if (_bestScoreText != null)
            {
                int best = PlayerPrefs.GetInt("ChromaParty_BestScore", 0);
                _bestScoreText.text = "最高积分: " + best;
            }
            if (_muteTopLabel != null)
                _muteTopLabel.text = AudioListener.pause ? "音效: 关" : "音效: 开";

            // ★ 封面显示时彻底隐藏画板 UI
            var canvas = UnityEngine.Object.FindObjectOfType<PaintBlast.Canvas.PaintCanvasUI>();
            if (canvas != null) canvas.Hide();

            // ★ 显示 3D 团子大厅舞台（独立相机接管，绝对不干扰主战场）
            LobbyStageController.EnsureAndShow();

            // ★ P0 Bug 修复：封面输入冷却 0.35s，防止"返回封面那次点击立刻触发开局"
            _coverInputLock = 0.35f;
        }

        public void DismissCover()
        {
            if (_coverRoot == null) return;
            if (_coverGroup != null) { _coverGroup.blocksRaycasts = false; _coverGroup.interactable = false; }
            _coverRoot.SetActive(false);
        }

        private void OnStartClicked()
        {
            if (_coverRoot == null || !_coverRoot.activeSelf) return;
            DismissCover();

            // ★ 隐藏 3D 团子大厅 + 恢复主相机
            LobbyStageController.Hide();

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 1f;

            var rfc = RoundFlowController.Instance;
            if (rfc != null)
            {
                rfc.StartMatch();
            }
        }

        #endregion
    }
}
