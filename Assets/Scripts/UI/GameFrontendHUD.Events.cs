using System;
using UnityEngine;
using UnityEngine.UI;
using PaintBlast.Combat;

namespace PaintBlast.UI
{
    public partial class GameFrontendHUD
    {
        #region 对外事件

        public event Action OnReenterDrawingRequested;

        #endregion

        #region HUD 统计类动画（Update 驱动：血条 + KillFeed + KillBadge）

        private void UpdateHudStatsAnimations(float dt)
        {
            // 血条 SmoothDamp
            if (_playerController != null)
            {
                _currentHealth = Mathf.Max(0f, _playerController.CurrentHealth);
                _maxHealth = Mathf.Max(1f, _playerController.MaxHealth);
            }
            float targetDisplay = _currentHealth;
            _displaySmooth = Mathf.SmoothDamp(_displaySmooth, targetDisplay, ref _displayVel, 0.08f, 200f, dt);
            _delayDisplay = Mathf.SmoothDamp(_delayDisplay, targetDisplay, ref _delayVel, 0.35f, 50f, dt);

            float hpRatio = Mathf.Clamp01(_displaySmooth / _maxHealth);
            if (_hpFill != null)
                _hpFill.rectTransform.anchorMax = new Vector2(hpRatio, 1f);
            if (_hpDelayFill != null)
            {
                float delayRatio = Mathf.Clamp01(_delayDisplay / _maxHealth);
                _hpDelayFill.rectTransform.anchorMax = new Vector2(delayRatio, 1f);
            }
            if (_hpNumberText != null)
            {
                int hpNow = Mathf.RoundToInt(_displaySmooth);
                _hpNumberText.text = hpNow.ToString();
                bool breath = hpRatio < 0.25f;
                if (breath)
                {
                    _hpBreathTimer += dt;
                    float pulse = (Mathf.Sin(_hpBreathTimer * 8f) + 1f) * 0.5f;
                    _hpFill.color = new Color(
                        UiStyleKit.Crimson.r / 255f, UiStyleKit.Crimson.g / 255f, UiStyleKit.Crimson.b / 255f,
                        0.5f + 0.5f * pulse);
                }
                else
                {
                    _hpFill.color = HpRatioColor(hpRatio);
                }
            }

            // Kill Feed 环形复用动画
            if (_killFeedEntries != null)
            {
                for (int i = 0; i < _killFeedEntries.Length; i++)
                {
                    var entry = _killFeedEntries[i];
                    if (entry.SlideTimer > 0f && entry.Root != null)
                    {
                        entry.SlideTimer -= dt;
                        if (entry.SlideTimer <= 0f)
                        {
                            entry.SlideTimer = 0f;
                            Vector2 p = entry.Root.anchoredPosition; p.x = 0f;
                            entry.Root.anchoredPosition = p;
                        }
                        else
                        {
                            float t = entry.SlideTimer / 0.15f;
                            float ease = 1f - t * t;
                            Vector2 p = entry.Root.anchoredPosition; p.x = -40f * ease;
                            entry.Root.anchoredPosition = p;
                        }
                    }
                    if (entry.Timer > 0f && entry.Group != null)
                    {
                        entry.Timer -= dt;
                        if (entry.SlideTimer <= 0f)
                        {
                            float a = Mathf.Clamp01(entry.Timer / 3.5f);
                            entry.Group.alpha = a;
                        }
                    }
                    _killFeedEntries[i] = entry;
                }
            }

            // 连杀窗口倒计时
            if (_killStreakWindow > 0f)
            {
                _killStreakWindow -= dt;
                if (_killStreakWindow <= 0f) _killStreak = 0;
            }

            // Kill Badge 印章冲击 + 上飘
            if (_killBadgeTimer > 0f && _killBadgeRoot != null && _killBadgeGroup != null)
            {
                _killBadgeTimer -= dt;
                float totalProgress = Mathf.Clamp01(1f - _killBadgeTimer / _killBadgeDuration);

                if (totalProgress < 0.14f)
                {
                    float t = totalProgress / 0.14f;
                    float punch;
                    if (t < 0.5f) punch = Mathf.Lerp(1.8f, 0.95f, t / 0.5f);
                    else punch = Mathf.Lerp(0.95f, 1.05f, (t - 0.5f) / 0.5f);
                    _killBadgeRoot.localScale = Vector3.one * punch;
                    float shakePhase = totalProgress / 0.012f;
                    _killBadgeShakeX = Mathf.Sin(shakePhase * 2f) * 4f;
                    _killBadgeShakeY = Mathf.Sin(shakePhase * 2.5f) * 3f;
                }
                else if (totalProgress < 1.35f / 1.75f)
                {
                    _killBadgeRoot.localScale = Vector3.one;
                    _killBadgeShakeX = 0f; _killBadgeShakeY = 0f;
                }
                else
                {
                    float t = (totalProgress - 1.35f / 1.75f) / (1f - 1.35f / 1.75f);
                    _killBadgeRoot.localScale = Vector3.one;
                    _killBadgeShakeX = 0f; _killBadgeShakeY = 0f;
                    if (_killBadgeGroup != null) _killBadgeGroup.alpha = Mathf.Clamp01(1f - t);
                    var pos = _killBadgeRoot.anchoredPosition; pos.y += 30f * dt;
                    _killBadgeRoot.anchoredPosition = pos;
                }

                if (_killBadgeShakeX != 0f || _killBadgeShakeY != 0f)
                {
                    var pos = _killBadgeRoot.anchoredPosition;
                    pos.x += _killBadgeShakeX; pos.y += _killBadgeShakeY;
                    _killBadgeRoot.anchoredPosition = pos;
                }
            }
        }

        #endregion

        #region 战斗 HUD 补充构建：KillFeed + KillBadge（从 CombatHUD 抽出，集中管理击杀反馈）

        private void BuildKillFeed(RectTransform hud)
        {
            _killFeedEntries = new KillFeedEntry[KfCapacity];
            const float entryWidth = 290f;
            const float entryHeight = 40f;
            const float gap = 8f;
            const float startTopY = -24f;
            const float xCenterOffset = -24f;

            for (int i = 0; i < KfCapacity; i++)
            {
                RectTransform root = CreateRect("KF_Entry" + i, hud);
                SetRect(root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                    new Vector2(xCenterOffset, startTopY - i * (entryHeight + gap)),
                    new Vector2(entryWidth, entryHeight));
                root.localRotation = Quaternion.Euler(0f, 0f, -2.5f);

                CanvasGroup cg = root.gameObject.AddComponent<CanvasGroup>();
                cg.alpha = 0f;
                cg.blocksRaycasts = false; cg.interactable = false;

                Image shadow = CreateImage("KF_Shadow", root, _diagonalSprite,
                    new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.85f), true);
                SetRect(shadow.rectTransform, Vector2.zero, Vector2.one, Center,
                    new Vector2(UiStyleKit.ShadowOffsetX, UiStyleKit.ShadowOffsetY), Vector2.zero);

                Image bg = CreateImage("KF_Bg", root, _diagonalSprite, new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 1f), true);
                SetRect(bg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
                AddThickOutline(bg.gameObject, UiStyleKit.InkBlack, 3f);

                Image colorBar = CreateImage("KF_ColorBar", root, _solidSprite, UiStyleKit.Crimson, false);
                colorBar.rectTransform.anchorMin = new Vector2(0f, 0f); colorBar.rectTransform.anchorMax = new Vector2(0f, 1f);
                colorBar.rectTransform.pivot = new Vector2(0f, 0.5f);
                colorBar.rectTransform.anchoredPosition = Vector2.zero;
                colorBar.rectTransform.sizeDelta = new Vector2(8f, 0f);

                Text attackText = CreateText("KF_Attack", root, string.Empty, 18, UiStyleKit.InkBlack, TextAnchor.MiddleLeft);
                SetRect(attackText.rectTransform, new Vector2(0.06f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, 0.5f),
                    Vector2.zero, Vector2.zero);

                Text iconText = CreateText("KF_Icon", root, "\u2726", 18, UiStyleKit.Crimson, TextAnchor.MiddleCenter);
                SetRect(iconText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), Center,
                    Vector2.zero, Vector2.zero);

                Text victimText = CreateText("KF_Victim", root, string.Empty, 18, UiStyleKit.InkBlack, TextAnchor.MiddleRight);
                SetRect(victimText.rectTransform, new Vector2(0.56f, 0f), new Vector2(0.98f, 1f), new Vector2(1f, 0.5f),
                    Vector2.zero, Vector2.zero);

                _killFeedEntries[i] = new KillFeedEntry
                {
                    Root = root, Group = cg, Shadow = shadow, Bg = bg, ColorBar = colorBar,
                    AttackText = attackText, IconText = iconText, VictimText = victimText,
                    Timer = 0f, SlideTimer = 0.15f, SlideVel = 0f, IsLocalHighlight = false,
                };
            }
        }

        private void BuildKillBadge(RectTransform hud)
        {
            _killBadgeRoot = CreateRect("KillBadge", hud);
            SetRect(_killBadgeRoot, Center, Center, Center, new Vector2(0f, -170f), new Vector2(360f, 140f));
            _killBadgeRoot.localRotation = Quaternion.Euler(0f, 0f, -3f);

            _killBadgeGroup = _killBadgeRoot.gameObject.AddComponent<CanvasGroup>();
            _killBadgeGroup.alpha = 0f;
            _killBadgeGroup.blocksRaycasts = false;
            _killBadgeGroup.interactable = false;

            _killBadgeHardShadow = CreateImage("KB_Shadow", _killBadgeRoot, _starBurstSprite,
                new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.8f), false);
            SetRect(_killBadgeHardShadow.rectTransform, Center, Center, Center,
                new Vector2(UiStyleKit.ShadowOffsetX, UiStyleKit.ShadowOffsetY), new Vector2(380f, 160f));

            _killBadgeStar = CreateImage("KB_Star", _killBadgeRoot, _starBurstSprite, UiStyleKit.Crimson, false);
            SetRect(_killBadgeStar.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(340f, 140f));

            _killBadgeSplash = CreateImage("KB_Splash", _killBadgeRoot, _splashBlobSprite, UiStyleKit.Charcoal, false);
            SetRect(_killBadgeSplash.rectTransform, Center, Center, Center, new Vector2(60f, -20f), new Vector2(60f, 60f));

            _killBadgeBanner = CreateImage("KB_Banner", _killBadgeRoot, _diagonalSprite,
                new Color(UiStyleKit.PaperWarm.r / 255f, UiStyleKit.PaperWarm.g / 255f, UiStyleKit.PaperWarm.b / 255f, 1f), true);
            SetRect(_killBadgeBanner.rectTransform, Center, Center, Center, Vector2.zero, new Vector2(300f, 72f));
            AddThickOutline(_killBadgeBanner.gameObject, UiStyleKit.InkBlack, 3f);

            _killBadgeTitleText = CreateText("KB_Title", _killBadgeRoot, string.Empty, 38, UiStyleKit.InkBlack, TextAnchor.MiddleCenter);
            SetRect(_killBadgeTitleText.rectTransform, Vector2.zero, Vector2.one, Center, new Vector2(0f, 8f), Vector2.zero);
            AddThickOutline(_killBadgeTitleText.gameObject, new Color32(0xFF, 0xFF, 0xFF, 180), 2f, true);

            RectTransform victimTag = CreateRect("KB_VictimTag", _killBadgeRoot);
            SetRect(victimTag, Center, Center, Center, new Vector2(0f, -40f), new Vector2(180f, 26f));
            Image vTagBg = CreateImage("KB_VTagBg", victimTag, _roundedSprite, new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.9f), true);
            SetRect(vTagBg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(vTagBg.gameObject, UiStyleKit.InkBlack, 2f);
            _killBadgeVictimTag = CreateText("KB_VTagText", victimTag, string.Empty, 14, UiStyleKit.PaperWarm, TextAnchor.MiddleCenter);
            SetRect(_killBadgeVictimTag.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
        }

        #endregion

        #region 静态触发入口（供外部零 GC 调用）

        public static void TriggerHitmarker()
        {
            if (_instance == null || _instance._hmNormalGroup == null) return;
            _instance._hmNormalTimer = _instance._hmNormalDuration;
            _instance._hmNormalGroup.alpha = 1f;
            if (_instance._hmNormalX1 != null)
            {
                _instance._hmNormalX1.localScale = Vector3.one;
                _instance._hmNormalX2.localScale = Vector3.one;
            }
            _instance.TriggerCrosshairPulse();
        }

        public static void TriggerLethalHitmarker()
        {
            if (_instance == null || _instance._hmLethalGroup == null) return;
            _instance._hmLethalTimer = _instance._hmLethalDuration;
            _instance._hmLethalGroup.alpha = 1f;
            if (_instance._hmLethalX1 != null)
            {
                _instance._hmLethalX1.localScale = Vector3.one;
                _instance._hmLethalX2.localScale = Vector3.one;
            }
            _instance.TriggerCrosshairPulse();
            _instance._crosshairRecoilTimer = 0.2f;
        }

        public static void TriggerHurtFlash()
        {
            if (_instance == null || _instance._hurtFlashGroup == null) return;
            _instance._hurtFlashTimer = HurtFlashDuration;
            _instance._hurtFlashGroup.alpha = 1f;
        }

        public static void TriggerDirectionalHit(Vector3 attackerWorldPos)
        {
            if (_instance == null || _instance._dirArrow == null || _instance._dirArrowGroup == null || _instance._mainCam == null) return;
            Transform cam = _instance._mainCam.transform;
            Vector3 toAttacker = attackerWorldPos - cam.position; toAttacker.y = 0f;
            Vector3 camFwd = cam.forward; camFwd.y = 0f; camFwd.Normalize();
            if (toAttacker.sqrMagnitude < 0.001f || camFwd.sqrMagnitude < 0.001f) return;
            float angle = Vector3.SignedAngle(camFwd, toAttacker, Vector3.up);
            _instance._dirArrow.localRotation = Quaternion.Euler(0f, 0f, -angle);
            _instance._dirArrowGroup.alpha = 1f;
            _instance._dirArrowTimer = DirArrowFadeDur;
        }

        private void TriggerCrosshairPulse()
        {
            _crosshairRecoilPulse = true;
            _crosshairRecoilTimer = 0.12f;
        }

        #endregion

        #region 事件回调：击杀驱动 KillFeed + KillBadge

        private void OnAvatarKilledFeed(string attacker, string victim)
        {
            bool localPlayerKill = (_playerController != null && attacker == _playerController.gameObject.name)
                                   || attacker == "Player";

            // Kill Feed 环形 shift
            if (_killFeedEntries != null && _killFeedEntries.Length >= KfCapacity)
            {
                KillFeedEntry savedTop    = _killFeedEntries[0];
                KillFeedEntry savedMiddle = _killFeedEntries[1];
                KillFeedEntry savedBottom = _killFeedEntries[2];

                _killFeedEntries[0] = savedBottom;
                _killFeedEntries[1] = savedTop;
                _killFeedEntries[2] = savedMiddle;

                KillFeedEntry newTop = _killFeedEntries[0];
                if (newTop.Root != null)
                {
                    newTop.Group.alpha = 1f;
                    newTop.SlideTimer = 0.15f;
                    var p = newTop.Root.anchoredPosition; p.x = -40f; newTop.Root.anchoredPosition = p;

                    string attackerLabel = localPlayerKill ? "你" : attacker;
                    newTop.AttackText.text = attackerLabel;
                    newTop.VictimText.text = victim;
                    newTop.IconText.text = "\u2726";

                    if (localPlayerKill)
                    {
                        newTop.ColorBar.color = UiStyleKit.Crimson;
                        newTop.AttackText.color = UiStyleKit.InkBlack;
                        newTop.VictimText.color = UiStyleKit.InkBlack;
                        newTop.IconText.color = UiStyleKit.Crimson;
                        newTop.IsLocalHighlight = true;
                    }
                    else
                    {
                        newTop.ColorBar.color = UiStyleKit.Cobalt;
                        newTop.AttackText.color = new Color(UiStyleKit.Charcoal.r / 255f, UiStyleKit.Charcoal.g / 255f, UiStyleKit.Charcoal.b / 255f, 1f);
                        newTop.VictimText.color = new Color(UiStyleKit.Charcoal.r / 255f, UiStyleKit.Charcoal.g / 255f, UiStyleKit.Charcoal.b / 255f, 0.7f);
                        newTop.IconText.color = UiStyleKit.Crimson;
                        newTop.IsLocalHighlight = false;
                    }

                    newTop.Timer = 3.5f;
                }
            }

            if (localPlayerKill)
            {
                TriggerLethalHitmarker();
                _roundEndLocalKills++;
            }

            if (localPlayerKill && _killBadgeGroup != null && _killBadgeRoot != null)
            {
                if (_killStreakWindow > 0f) _killStreak++;
                else _killStreak = 1;
                _killStreakWindow = KillStreakWindowTime;

                _killBadgeTitleText.text = KillBadgeTitle(_killStreak);
                _killBadgeVictimTag.text = "\u2726 淘汰 " + victim;
                _killBadgeStar.color = new Color(KillBadgeColor(_killStreak).r / 255f, KillBadgeColor(_killStreak).g / 255f, KillBadgeColor(_killStreak).b / 255f, 1f);
                _killBadgeSplash.color = _killStreak >= 4
                    ? new Color(UiStyleKit.Lemon.r / 255f, UiStyleKit.Lemon.g / 255f, UiStyleKit.Lemon.b / 255f, 1f)
                    : new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.6f);

                _killBadgeGroup.alpha = 1f;
                _killBadgeTimer = _killBadgeDuration;
                _killBadgePunchTimer = 0.14f;
                _killBadgeRoot.localScale = Vector3.one * 1.8f;
                _killBadgeTargetScale = Vector3.one;
                _killBadgeScaleVel = Vector3.zero;
            }
        }

        #endregion

        #region 出界淘汰（3 类死法不同文案 + 计分）

        private void OnAvatarFellOffFeed(string attacker, string victim, SimpleAvatarCharacter.FellOffReason reason)
        {
            // 只有击退归因才算击杀（+3 分 + 计入结算），其他两类不计分
            bool isAttributed = reason == SimpleAvatarCharacter.FellOffReason.KnockbackAttributed;
            bool localPlayerKill = isAttributed
                && (_playerController != null && attacker == _playerController.gameObject.name || attacker == "Player");

            // KillFeed 环形 shift
            if (_killFeedEntries != null && _killFeedEntries.Length >= KfCapacity)
            {
                KillFeedEntry savedTop    = _killFeedEntries[0];
                KillFeedEntry savedMiddle = _killFeedEntries[1];
                KillFeedEntry savedBottom = _killFeedEntries[2];

                _killFeedEntries[0] = savedBottom;
                _killFeedEntries[1] = savedTop;
                _killFeedEntries[2] = savedMiddle;

                KillFeedEntry newTop = _killFeedEntries[0];
                if (newTop.Root != null)
                {
                    newTop.Group.alpha = 1f;
                    newTop.SlideTimer = 0.15f;
                    var p = newTop.Root.anchoredPosition; p.x = -40f; newTop.Root.anchoredPosition = p;

                    // ★ 3 类文案区分
                    if (reason == SimpleAvatarCharacter.FellOffReason.KnockbackAttributed && !string.IsNullOrEmpty(attacker))
                    {
                        // 确有击退归因 → "XX 把 YY 轰出界！"
                        string attackerLabel = localPlayerKill ? "你" : attacker;
                        newTop.AttackText.text = attackerLabel;
                        newTop.IconText.text = "⚡";
                        newTop.VictimText.text = "把 " + victim + " 轰出界！";
                    }
                    else if (reason == SimpleAvatarCharacter.FellOffReason.SafeZoneOutside)
                    {
                        // 缩圈出局 → "XX 在安全区外出局"
                        newTop.AttackText.text = victim;
                        newTop.IconText.text = "⚠";
                        newTop.VictimText.text = "在安全区外出局";
                    }
                    else
                    {
                        // 掉出场地 → "XX 掉出场地"（开局零攻击误触）
                        newTop.AttackText.text = victim;
                        newTop.IconText.text = "↓";
                        newTop.VictimText.text = "掉出场地";
                    }

                    // 颜色区分（击退=亮黄高亮 / 缩圈=暗灰 / 掉出=蓝色中性）
                    if (localPlayerKill)
                    {
                        newTop.ColorBar.color = UiStyleKit.Lemon;
                        newTop.AttackText.color = UiStyleKit.InkBlack;
                        newTop.VictimText.color = UiStyleKit.InkBlack;
                        newTop.IconText.color = UiStyleKit.Crimson;
                        newTop.IsLocalHighlight = true;
                    }
                    else
                    {
                        newTop.ColorBar.color = reason == SimpleAvatarCharacter.FellOffReason.SafeZoneOutside
                            ? UiStyleKit.Cobalt      // 缩圈 → 冷蓝
                            : new Color(0.55f, 0.55f, 0.55f);  // 掉出 → 灰
                        newTop.AttackText.color = new Color(UiStyleKit.Charcoal.r / 255f, UiStyleKit.Charcoal.g / 255f, UiStyleKit.Charcoal.b / 255f, 1f);
                        newTop.VictimText.color = new Color(UiStyleKit.Charcoal.r / 255f, UiStyleKit.Charcoal.g / 255f, UiStyleKit.Charcoal.b / 255f, 0.7f);
                        newTop.IconText.color = UiStyleKit.Crimson;
                        newTop.IsLocalHighlight = false;
                    }

                    newTop.Timer = 3.5f;
                }
            }

            // ★ 计分 + 结算统计：只在击退归因为本地玩家击杀时才 +
            if (localPlayerKill)
            {
                TriggerLethalHitmarker();
                _roundEndLocalKills++;
            }

            // 连杀徽章（出界也算！）
            if (localPlayerKill && _killBadgeGroup != null && _killBadgeRoot != null)
            {
                if (_killStreakWindow > 0f) _killStreak++;
                else _killStreak = 1;
                _killStreakWindow = KillStreakWindowTime;

                _killBadgeTitleText.text = KillBadgeTitle(_killStreak);
                _killBadgeVictimTag.text = "⚡ 轰出 " + victim;
                _killBadgeStar.color = new Color(KillBadgeColor(_killStreak).r / 255f, KillBadgeColor(_killStreak).g / 255f, KillBadgeColor(_killStreak).b / 255f, 1f);
                _killBadgeSplash.color = _killStreak >= 4
                    ? new Color(UiStyleKit.Lemon.r / 255f, UiStyleKit.Lemon.g / 255f, UiStyleKit.Lemon.b / 255f, 1f)
                    : new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.6f);

                _killBadgeGroup.alpha = 1f;
                _killBadgeTimer = _killBadgeDuration;
                _killBadgePunchTimer = 0.14f;
                _killBadgeRoot.localScale = Vector3.one * 1.8f;
                _killBadgeTargetScale = Vector3.one;
                _killBadgeScaleVel = Vector3.zero;
            }
        }

        #endregion
    }
}
