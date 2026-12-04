using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using PaintBlast.Combat;

namespace PaintBlast.UI
{
    public partial class GameFrontendHUD
    {
        #region 结算面板字段

        private CanvasGroup _roundEndGroup;
        private RectTransform _roundEndPanelRoot;
        private Text _roundEndKillText;
        private Text _roundEndAwardText;
        private Text _roundEndSubTitle;          // ★ 胜负副标题（"本局第 N 名 · 积分 X"+ 破纪录）
        private Text _roundEndAutoCountdownText;  // ★ 结算后 15s 自动开始倒计时
        private Coroutine _roundEndAutoCoroutine;
        private int _roundEndLocalKills;
        private const float AutoRestartSeconds = 15f;
        private bool _bestScoreBeaten;           // ★ 本局是否破纪录

        /// <summary>本地玩家击杀数（供结算面板显示）。</summary>
        public int LocalKillCount { get { return _roundEndLocalKills; } }

        #endregion

        #region 结算面板构建

        private void BuildRoundEndPanel()
        {
            RectTransform root = CreateRect("RoundEndRoot", _canvas.transform);
            SetRect(root, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            _roundEndGroup = root.gameObject.AddComponent<CanvasGroup>();
            _roundEndGroup.alpha = 0f;
            _roundEndGroup.blocksRaycasts = false;
            _roundEndGroup.interactable = false;
            root.gameObject.SetActive(false);

            Image dim = CreateImage("RE_Dim", root, _solidSprite, new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.55f), false);
            SetRect(dim.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            dim.raycastTarget = true;

            RectTransform panel = CreateRect("RE_Panel", root);
            SetRect(panel, Center, Center, Center, Vector2.zero, new Vector2(600f, 600f));
            panel.localRotation = Quaternion.Euler(0f, 0f, -1.5f);

            Image shadow = CreateImage("RE_Shadow", panel, _roundedSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.85f), true);
            SetRect(shadow.rectTransform, Vector2.zero, Vector2.one, Center,
                new Vector2(UiStyleKit.ShadowOffsetX, UiStyleKit.ShadowOffsetY), Vector2.zero);

            Image bg = CreateImage("RE_Bg", panel, _roundedSprite,
                new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 1f), true);
            SetRect(bg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(bg.gameObject, UiStyleKit.InkBlack, 3f);

            // ★ 标题 顶下 -50px（居中，独立，不挤）
            Text title = CreateText("RE_Title", panel, "派对颁奖", 48, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(title.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -50f), new Vector2(600f, 60f));
            AddThickOutline(title.gameObject, UiStyleKit.Crimson, 2f);

            // ★ 胜负副标题（顶下 -115px，显示"本局第 N 名 · 积分 X"）+ 破纪录提示
            Text subTitle = CreateText("RE_Subtitle", panel, "本局积分 0", 20,
                new Color(0.30f, 0.30f, 0.35f, 1f), TextAnchor.MiddleCenter);
            SetRect(subTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -115f), new Vector2(600f, 32f));
            _roundEndSubTitle = subTitle;

            // ★ 大字成绩 顶下 -190px
            Text killCount = CreateText("RE_KillCount", panel, "轰出界 0", 68, UiStyleKit.Crimson, TextAnchor.MiddleCenter);
            SetRect(killCount.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -190f), new Vector2(600f, 90f));
            AddThickOutline(killCount.gameObject, UiStyleKit.InkBlack, 3f);

            // ★ 称号 顶下 -280px（搞笑称号独立行）
            Text award = CreateText("RE_Award", panel, "本届「头号倒霉蛋」", 26, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(award.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -280f), new Vector2(600f, 50f));
            award.fontStyle = FontStyle.Bold;

            // ★ 再来一局（主按钮，中心下 -90px，高 72px）
            Button restartBtn = CreateButton("RE_Restart", panel, "再来一局", UiStyleKit.Crimson, UiStyleKit.PaperWarm, 340f, 72f, 30);
            SetRect(restartBtn.GetComponent<RectTransform>(), Center, Center, Center,
                new Vector2(0f, -90f), new Vector2(340f, 72f));
            AddThickOutline(restartBtn.gameObject, UiStyleKit.InkBlack, 3f);
            restartBtn.onClick.AddListener(() =>
            {
                Time.timeScale = 1f;
                var rfc = RoundFlowController.Instance;
                if (rfc != null) rfc.RestartFromDrawing();
                HideRoundEndPanel();
            });

            // ★ 返回封面（次按钮，中心下 -185px，高 52px）
            Button quitBtn = CreateButton("RE_Quit", panel, "返回封面",
                new Color32(0xFF, 0xFF, 0xFF, 0xFF), UiStyleKit.Crimson, 260f, 52f, 22);
            SetRect(quitBtn.GetComponent<RectTransform>(), Center, Center, Center,
                new Vector2(0f, -185f), new Vector2(260f, 52f));
            AddThickOutline(quitBtn.gameObject, UiStyleKit.Crimson, 4f);
            quitBtn.onClick.AddListener(() =>
            {
                Time.timeScale = 1f;
                StopRoundEndAutoCoroutine();
                var rfc = RoundFlowController.Instance;
                if (rfc != null)
                {
                    rfc.StopCurrentRound();
                }
                HideRoundEndPanel();
                ShowCover();
            });

            // ★ 自动开始倒计时（底部 20px，与"返回封面"按钮底至少 24px 间距，600px 面板内居中）
            Text autoCd = CreateText("RE_AutoCd", panel, "", 18,
                new Color32(0x30, 0x30, 0x30, 0xD0), TextAnchor.MiddleCenter);
            SetRect(autoCd.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(560f, 24f));
            autoCd.raycastTarget = false;
            _roundEndAutoCountdownText = autoCd;

            _roundEndKillText = killCount;
            _roundEndAwardText = award;
            _roundEndPanelRoot = panel;
        }

        #endregion

        #region 结算面板控制

        public void ShowRoundEnd()
        {
            if (_coverRoot != null) _coverRoot.SetActive(false);
            if (_coverGroup != null) { _coverGroup.alpha = 0f; _coverGroup.blocksRaycasts = false; _coverGroup.interactable = false; }
            if (_combatGroup != null) { _combatGroup.alpha = 0f; _combatGroup.blocksRaycasts = false; _combatGroup.interactable = false; }
            if (_roundEndGroup != null)
            {
                _roundEndGroup.gameObject.SetActive(true);
                _roundEndGroup.alpha = 1f;
                _roundEndGroup.blocksRaycasts = true;
                _roundEndGroup.interactable = true;
            }
            if (_roundEndPanelRoot != null) _roundEndPanelRoot.gameObject.SetActive(true);
            RefreshRoundEndPanel();
            SetBattleMode(false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            // ★ 启动 15s 自动开始倒计时（告诉玩家何时自动开，提前知道不慌）
            StopRoundEndAutoCoroutine();
            _roundEndAutoCoroutine = StartCoroutine(RoundEndAutoRestartRoutine());
        }

        private IEnumerator RoundEndAutoRestartRoutine()
        {
            float t = AutoRestartSeconds;
            while (t > 0f)
            {
                t -= Time.unscaledDeltaTime;  // 不受 Time.timeScale 影响
                if (_roundEndAutoCountdownText != null)
                    _roundEndAutoCountdownText.text = $"自动开始 {Mathf.Max(0, Mathf.CeilToInt(t))}s 后（点任意按钮取消）";
                yield return null;
            }
            // 到点自动 Restart
            var rfc = RoundFlowController.Instance;
            if (rfc != null) rfc.RestartFromDrawing();
            HideRoundEndPanel();
        }

        private void StopRoundEndAutoCoroutine()
        {
            if (_roundEndAutoCoroutine != null)
            {
                StopCoroutine(_roundEndAutoCoroutine);
                _roundEndAutoCoroutine = null;
            }
            if (_roundEndAutoCountdownText != null) _roundEndAutoCountdownText.text = "";
        }

        private void RefreshRoundEndPanel()
        {
            // ★ 积分 = 出界数 × 3（计分规则写死在这里，与 RoundFlowController 一致）
            int score = _roundEndLocalKills * 3;

            // ★ 破纪录检测 + PlayerPrefs 写入
            int prevBest = PlayerPrefs.GetInt("ChromaParty_BestScore", 0);
            _bestScoreBeaten = score > prevBest;
            if (_bestScoreBeaten)
            {
                PlayerPrefs.SetInt("ChromaParty_BestScore", score);
                PlayerPrefs.Save();
            }

            // ★ 副标题：显示"本局积分 X" + 破纪录标记
            if (_roundEndSubTitle != null)
            {
                string tag = _bestScoreBeaten ? "  🎉 新纪录！" : "";
                _roundEndSubTitle.text = $"本局积分 {score} · 轰出界 {_roundEndLocalKills}{tag}";
                _roundEndSubTitle.color = _bestScoreBeaten
                    ? new Color(0.20f, 0.75f, 0.20f, 1f)   // 新纪录亮绿
                    : new Color(0.30f, 0.30f, 0.35f, 1f); // 普通灰
            }

            // ★ 大字成绩 + 搞笑称号
            if (_roundEndKillText != null) _roundEndKillText.text = "轰出界 " + _roundEndLocalKills;
            if (_roundEndAwardText != null) _roundEndAwardText.text = "本届 " + PickFunnyAward(_roundEndLocalKills);
        }

        private static string PickFunnyAward(int kills)
        {
            // 色彩派对专属搞笑奖项（按击杀数随机但可预测 → 固定映射足够派对味）
            if (kills <= 0) return "「头号倒霉蛋」";
            if (kills == 1) return "「滑冰艺术家」";
            if (kills <= 3) return "「地板挖掘机」";
            if (kills <= 6) return "「大力推土机」";
            if (kills <= 10) return "「极限回场王」";
            return "「派对之王」";
        }

        private void HideRoundEndPanel()
        {
            StopRoundEndAutoCoroutine();  // ★ 停掉自动开始协程（点击"再来一局"/"返回封面"/任何手动关闭都停）
            if (_roundEndGroup != null)
            {
                _roundEndGroup.alpha = 0f;
                _roundEndGroup.blocksRaycasts = false;
                _roundEndGroup.interactable = false;
                _roundEndGroup.gameObject.SetActive(false);
            }
            if (_roundEndPanelRoot != null) _roundEndPanelRoot.gameObject.SetActive(false);
            _roundEndLocalKills = 0;
        }

        #endregion
    }
}
