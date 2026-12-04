using UnityEngine;
using UnityEngine.UI;
using PaintBlast.Combat;

namespace PaintBlast.UI
{
    public partial class GameFrontendHUD
    {
        #region 暂停菜单字段

        private GameObject _pauseRoot;
        private Button _pauseMuteBtn;  // ★ 存引用，OpenPause 时刷新文案
        public static bool IsPauseOpen { get { return _instance != null && _instance._pauseOpen; } }

        #endregion

        #region 暂停菜单构建

        private void BuildPauseMenu()
        {
            RectTransform pause = CreateRect("PauseRoot", _canvas.transform);
            SetRect(pause, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _pauseRoot = pause.gameObject;

            Image dim = CreateImage("PauseDim", pause, _solidSprite, new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.55f), false);
            SetRect(dim.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            dim.raycastTarget = true;

            RectTransform panel = CreateRect("PausePanel", pause);
            SetRect(panel, Center, Center, Center, Vector2.zero, new Vector2(440f, 440f));
            Image panelBg = CreateImage("PanelBg", panel, _roundedSprite, new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 1f), true);
            SetRect(panelBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(panelBg.gameObject, UiStyleKit.InkBlack, 3f);

            // 标题居中置顶（y = -28，高 56）
            Text title = CreateText("PauseTitle", panel, PauseTitle, 40, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(360f, 56f));

            // 4 个按钮严格居中竖直等距排列（背景色在前，文字色在后！）
            Button muteBtn = CreateButton("MuteButton", panel, "音效: 开",
                UiStyleKit.PaperPure, UiStyleKit.InkBlack, 280f, 50f, 20);
            _pauseMuteBtn = muteBtn;  // ★ 存引用
            SetRect(muteBtn.GetComponent<RectTransform>(), Center, Center, Center, new Vector2(0f, 86f), new Vector2(280f, 50f));
            AddThickOutline(muteBtn.gameObject, UiStyleKit.InkBlack, 2f);
            muteBtn.gameObject.AddComponent<JuicyButton>();
            muteBtn.onClick.AddListener(() =>
            {
                AudioListener.pause = !AudioListener.pause;
                var lbl = muteBtn.GetComponentInChildren<Text>();
                if (lbl != null) lbl.text = AudioListener.pause ? "音效: 关" : "音效: 开";
            });

            Button resume = CreateButton("ResumeButton", panel, PauseResume, UiStyleKit.Cobalt, Color.white, 300f, 62f, 24);
            SetRect(resume.GetComponent<RectTransform>(), Center, Center, Center, new Vector2(0f, 14f), new Vector2(300f, 62f));
            AddThickOutline(resume.gameObject, UiStyleKit.InkBlack, 3f);
            resume.gameObject.AddComponent<JuicyButton>();
            resume.onClick.AddListener(ClosePause);

            Button redraw = CreateButton("RedrawButton", panel, PauseRedraw, UiStyleKit.Lemon, UiStyleKit.InkBlack, 280f, 54f, 22);
            SetRect(redraw.GetComponent<RectTransform>(), Center, Center, Center, new Vector2(0f, -64f), new Vector2(280f, 54f));
            AddThickOutline(redraw.gameObject, UiStyleKit.InkBlack, 2f);
            redraw.gameObject.AddComponent<JuicyButton>();
            redraw.onClick.AddListener(OnRedrawClicked);

#if UNITY_WEBGL && !UNITY_EDITOR
            Button quit = CreateButton("QuitButton", panel, "返回大厅", UiStyleKit.Crimson, Color.white, 280f, 54f, 22);
#else
            Button quit = CreateButton("QuitButton", panel, PauseQuit, UiStyleKit.Crimson, Color.white, 280f, 54f, 22);
#endif
            SetRect(quit.GetComponent<RectTransform>(), Center, Center, Center, new Vector2(0f, -138f), new Vector2(280f, 54f));
            AddThickOutline(quit.gameObject, UiStyleKit.InkBlack, 2f);
            quit.gameObject.AddComponent<JuicyButton>();
            quit.onClick.AddListener(OnQuitClicked);
        }

        #endregion

        #region 暂停交互

        private void TogglePause()
        {
            if (_coverRoot != null && _coverRoot.activeSelf) return;
            if (_pauseOpen) ClosePause(); else OpenPause();
        }

        private void OpenPause()
        {
            _pauseOpen = true; _pointerWasLocked = false;
            _pauseRoot.SetActive(true);
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // ★ 刷新暂停菜单音效按钮文案（与 Cover 保持单一状态源：AudioListener.pause）
            if (_pauseMuteBtn != null)
            {
                var lbl = _pauseMuteBtn.GetComponentInChildren<Text>();
                if (lbl != null) lbl.text = AudioListener.pause ? "音效: 关" : "音效: 开";
            }
        }

        private void ClosePause()
        {
            ClosePauseInternal(true);
        }

        private void ClosePauseInternal(bool restoreCursor)
        {
            _pauseOpen = false; _pauseRoot.SetActive(false); Time.timeScale = 1f;
            if (!restoreCursor) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
#else
            if (_battleMode) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            else { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
#endif
        }

        private void OnRedrawClicked()
        {
            ClosePauseInternal(false);
            SetBattleMode(false);
            var h = OnReenterDrawingRequested; if (h != null) h();
        }

        private void OnQuitClicked()
        {
            ClosePauseInternal(false);
#if UNITY_WEBGL && !UNITY_EDITOR
            // ★ 先彻底收掉旧回合再回封面
            var rfc = RoundFlowController.Instance;
            if (rfc != null) rfc.StopCurrentRound();
            ShowCover();
            SetBattleMode(false); Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
#else
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
            Application.Quit();
#endif
        }

        #endregion
    }
}
