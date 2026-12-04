using System;
using System.Collections;
using UnityEngine;
using PaintBlast.Audio;
using PaintBlast.Canvas;
using PaintBlast.Config;
using PaintBlast.UI;

namespace PaintBlast.Combat
{
    /// <summary>
    /// 单机/WebGL 完整单局循环状态机（v3 · 110m 大地图版）。
    /// RuleSelect(5s) → Drawing(15s) → Showcase(3s) → Combat(80s) → RoundEnd(5s) → GalleryEnd(10s)
    /// 
    /// 安全区缩圈节奏（从容慢缩圈）：
    /// - 初始半径 54m（完整包住 55m 主岛）
    /// - 前 20 秒完全不缩圈，尽情跑酷抢高地互推
    /// - 第 20s / 40s / 60s 三次收缩触发点
    ///   每次平滑 8 秒完成（54→38→22→10m）
    /// </summary>
    public class RoundFlowController : MonoBehaviour
    {
        public static RoundFlowController Instance { get; private set; }

        public enum Phase { RuleSelect, Drawing, Showcase, Combat, RoundEnd, GalleryEnd }

        [Header("引用（可自动查找）")]
        public PaintCanvasUI CanvasUI;
        public PaintWeaponController WeaponController;
        public FirstPersonPlayerController Player;
        public GameFrontendHUD Hud;

        // 当前 Phase 剩余时间（秒）
        public float PhaseRemaining { get; private set; }
        public Phase CurrentPhase { get; private set; } = Phase.RuleSelect;

        // 事件：UI 订阅用
        public event Action<Phase> OnPhaseEnter;
        public event Action<Phase> OnPhaseExit;
        public event Action<float> OnPhaseTick; // 每秒广播剩余时间

        private Coroutine _phaseRoutine;
        private float _tickTimer;
        private bool _drawingEarlyExit; // CanvasUI.OnWeaponConfirmed 触发时置 true

        // ─── 安全区缩圈状态（天空画城 v5 · 240m 开放巨构版） ───
        public float CurrentSafeZoneRadius { get; private set; } = 120f;
        public const float SafeZoneInitialRadius = 120f;
        public const float SafeZoneCenterY = 0f;
        private Coroutine _safeZoneRoutine;

        /// <summary>视觉系统：32 段光幕墙 + 32 段地面环。</summary>
        private Transform _safeZoneVisualRoot;
        private Transform[] _wallSegments;
        private Transform[] _ringSegments;
        private Material _wallMatCyan, _wallMatRed, _ringMat;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void Start()
        {
            AutoFindReferences();
        }

        private void AutoFindReferences()
        {
            if (CanvasUI == null) CanvasUI = FindObjectOfType<PaintCanvasUI>();
            if (Player == null) Player = FindObjectOfType<FirstPersonPlayerController>();
            if (WeaponController == null && Player != null) WeaponController = Player.GetComponentInChildren<PaintWeaponController>();
            if (Hud == null) Hud = GameFrontendHUD.Instance;
        }

        /// <summary>封面「加入派对！」按钮调用：直接从 Drawing 阶段开始。</summary>
        public void StartMatch()
        {
            AutoFindReferences();
            Hud?.DismissCover();
            // ★ 先停旧协程再启动新的，防止返回封面再开局时旧协程没停 → 倒计时加速
            if (_phaseRoutine != null) StopCoroutine(_phaseRoutine);
            StopSafeZone();
            _phaseRoutine = StartCoroutine(RoundLoopFromDrawing());
        }

        /// <summary>RoundEnd / GalleryEnd 调用：一键再来一局。</summary>
        public void NextRound()
        {
            // ★ 必须先 StopCoroutine！否则旧协程还在跑，新旧同时 → PhaseRemaining 加速递减
            if (_phaseRoutine != null) StopCoroutine(_phaseRoutine);
            StopSafeZone();
            _phaseRoutine = StartCoroutine(RoundLoopFromDrawing());
        }

        public void SkipPhase()
        {
            var cfg = RoundRulesConfig.Instance.FindPhase(CurrentPhase.ToString());
            if (cfg != null && cfg.allowEarlyExit) PhaseRemaining = 0.1f;
        }

        // ──── 主循环（完整版本） ────
        private IEnumerator RoundLoop()
        {
            PhaseTransition(Phase.RuleSelect);
            yield return PhaseTimer(5f);

            PhaseTransition(Phase.Drawing);
            yield return DrawingPhase();

            PhaseTransition(Phase.Showcase);
            yield return ShowcasePhase();

            PhaseTransition(Phase.Combat);
            yield return PhaseTimer(120f);  // ★ 2 分钟标准单局（120 秒）

            PhaseTransition(Phase.RoundEnd);
            // ★ RoundEnd 后不再自动 PhaseTimer(5f)->GalleryEnd->NextRound()！
            //    完全交由 GameFrontendHUD.RoundEnd 的 15s 倒计时协程控制，彻底消除双协程打架
            while (CurrentPhase == Phase.RoundEnd) yield return null;  // 等待 HUD 或玩家手动触发 RestartFromDrawing
        }

        // ──── Phase 工具 ────
        private void PhaseTransition(Phase next)
        {
            CurrentPhase = next;
            OnPhaseEnter?.Invoke(next);

            switch (next)
            {
                case Phase.RuleSelect:
                    Player?.SetInputEnabled(false);
                    Hud?.ShowCover();
                    ResetSafeZone();
                    SimpleAudioBootstrap.PlayBgmLobby();  // ★ 封面 → 大厅曲
                    SimpleAudioBootstrap.SetBattleSprintBoost(false);
                    break;
                case Phase.Drawing:
                    Player?.SetInputEnabled(false);
                    CanvasUI?.Show();
                    ResetSafeZone();
                    SimpleAudioBootstrap.PlayBgmCanvas();  // ★ 画枪 → Lo-Fi 画坊曲
                    SimpleAudioBootstrap.SetBattleSprintBoost(false);
                    break;
                case Phase.Showcase:
                    Player?.SetInputEnabled(false);
                    CanvasUI?.Hide();
                    ResetSafeZone();
                    // Showcase 用 Canvas 曲继续（不切换，保持连续感）
                    break;
                case Phase.Combat:
                    Player?.SetInputEnabled(true);
                    Hud?.ShowCombatHUD();
                    BuildSafeZoneVisuals();
                    StartSafeZoneShrink();
                    SimpleAudioBootstrap.PlayBgmBattle();  // ★ 战斗 → Electro-Funk 曲
                    SimpleAudioBootstrap.SetBattleSprintBoost(false);
                    break;
                case Phase.RoundEnd:
                    Player?.SetInputEnabled(false);
                    Hud?.ShowRoundEnd();
                    StopSafeZone();
                    SimpleAudioBootstrap.PlayBgmFinisher();  // ★ 结算 → 切回大厅 + 终结音效
                    SimpleAudioBootstrap.SetBattleSprintBoost(false);
                    break;
                case Phase.GalleryEnd:
                    Player?.SetInputEnabled(false);
                    StopSafeZone();
                    // GalleryEnd 保持大厅曲（已由 RoundEnd 的 Finisher 切过来）
                    break;
            }
        }

        // ──── 安全区缩圈协程（110m 大地图版） ────
        private void StartSafeZoneShrink()
        {
            ResetSafeZone();
            StopSafeZone();
            _safeZoneRoutine = StartCoroutine(SafeZoneShrinkLoop());
        }

        private void StopSafeZone()
        {
            if (_safeZoneRoutine != null) { StopCoroutine(_safeZoneRoutine); _safeZoneRoutine = null; }
        }

        private void ResetSafeZone()
        {
            CurrentSafeZoneRadius = SafeZoneInitialRadius;
        }

        /// <summary>供 Editor Builder 强制设置初始半径。</summary>
        public void ForceSetInitialRadius(float radius)
        {
            CurrentSafeZoneRadius = radius;
        }

        /// <summary>
        /// 从容慢缩圈循环（120 秒战斗版 · 精准对齐 2 分钟节奏）：
        /// - 0~25s：完全不缩圈（给玩家时间发育、抢高地、熟悉操作）
        ///   ⚠ 25s 时触发横幅 "⚠ 安全区即将收缩！" + ZoneWarning 音效
        /// - 第 25s 触发：120m → 80m（10s 平滑收缩 + 15s 保持 = 到 t=50s）
        /// - 第 50s 触发：80m  → 45m（10s 平滑收缩 + 15s 保持 = 到 t=75s）
        /// - 第 75s 触发：45m  → 20m（10s 平滑收缩 + 15s 保持 = 到 t=100s）
        /// - 最后 20s（t=100s~120s）：墙变绯红 + "🔥 最后 20 秒 · 双倍积分！" 横幅
        ///   （双倍积分逻辑由 AvatarCombatMotor 在本局内读取 _doubleScoreActive 自动应用）
        /// </summary>
        private bool _doubleScoreActive;  // ★ 最后 20s 双倍积分标志（供 AvatarCombatMotor 读）
        public bool IsDoubleScoreActive { get { return _doubleScoreActive; } }

        private IEnumerator SafeZoneShrinkLoop()
        {
            // ★ 前 25 秒完全不缩圈（给玩家充足发育时间）
            float warmup = 25f;
            while (warmup > 0f)
            {
                warmup -= Time.deltaTime;
                UpdateSafeZoneVisuals();
                yield return null;
            }

            // ★ 第一次收缩前 1s 弹横幅 + 警报（不弹在 t=0，让玩家先准备）
            Hud?.ShowShrinkBanner("⚠ 安全区即将收缩！");
            PaintBlast.Audio.SimpleAudioBootstrap.PlayZoneWarning();

            // ★ 三档收缩（精准对齐 120s 节奏）
            float[] targetRadii = { 120f, 80f, 45f, 20f };
            float shrinkDuration = 10f;   // 每次收缩平滑 10 秒
            float holdDuration = 15f;     // 收缩完成后保持 15 秒

            for (int i = 1; i < targetRadii.Length; i++)
            {
                float from = targetRadii[i - 1];
                float to = targetRadii[i];
                float elapsed = 0f;

                // 平滑收缩阶段
                while (elapsed < shrinkDuration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / shrinkDuration);
                    CurrentSafeZoneRadius = Mathf.Lerp(from, to, t);
                    UpdateSafeZoneVisuals();
                    yield return null;
                }
                CurrentSafeZoneRadius = to;
                UpdateSafeZoneVisuals();

                // ★ 第三次收缩（i==3 → 到 20m）后直接进最后 20s 双倍期
                if (i == targetRadii.Length - 1)
                {
                    // 墙变绯红 + 双倍积分横幅
                    SetWallColorRed(true);
                    Hud?.ShowShrinkBanner("🔥 最后 20 秒 · 双倍积分！");
                    PaintBlast.Audio.SimpleAudioBootstrap.PlayZoneWarning();
                    _doubleScoreActive = true;

                    float finalHold = 20f;
                    while (finalHold > 0f)
                    {
                        finalHold -= Time.deltaTime;
                        UpdateSafeZoneVisuals();
                        yield return null;
                    }
                    yield break;  // 循环结束，由主流程 PhaseTimer(120f) 控制切 RoundEnd
                }

                // 中间档（80m→45m 保持期）：墙不变红，正常等待下一轮
                float holdElapsed = 0f;
                while (holdElapsed < holdDuration)
                {
                    holdElapsed += Time.deltaTime;
                    UpdateSafeZoneVisuals();
                    yield return null;
                }
            }
        }

        /// <summary>判断某世界位置是否在当前安全区内。</summary>
        public bool IsInsideSafeZone(Vector3 worldPos)
        {
            Vector2 dxz = new Vector2(worldPos.x, worldPos.z);
            return dxz.sqrMagnitude <= CurrentSafeZoneRadius * CurrentSafeZoneRadius;
        }

        /// <summary>
        /// ★ 统一安全区内稳固高台动态空降重生点（供 FirstPersonPlayerController / SimpleAvatarCharacter / AvatarCombatMotor 共用）。
        /// 
        /// 算法：
        /// 1. 取当前安全区半径 safeR（保底 54f）；
        /// 2. 在稳固的中心内环安全区内（半径 safeR * 0.55f，限幅 4m~13m，避开正中心扫荡杆底座半径 3.5m）随机选点；
        /// 3. 从 y=20f 向下打 Physics.Raycast，确认下方有稳固实体地面后返回 hit.point + up*1.2f；
        /// 4. 未命中 → 保底返回 (0f, 3.2f, -8f)。
        /// </summary>
        public static Vector3 GetSafeRespawnPosition()
        {
            var rfc = Instance;
            float safeR = rfc != null ? rfc.CurrentSafeZoneRadius : SafeZoneInitialRadius;

            // ★ 170m 立体大地图：内环稳固半径 0.55 × safeR，限幅 5m~22m（配合 v4 新三环 24~52~85m）
            float innerR = Mathf.Clamp(safeR * 0.55f, 5f, 22f);
            // 避开正中心扫荡杆底座（半径约 3.5m），选 5m ~ innerR 之间的环形区域
            float minDist = 5f;
            float maxDist = innerR;

            // 尝试最多 12 次找一个 Raycast 命中稳固地面的点（避开下沉坑）
            for (int attempt = 0; attempt < 12; attempt++)
            {
                float angle = UnityEngine.Random.value * Mathf.PI * 2f;
                float dist = UnityEngine.Random.Range(minDist, maxDist);
                Vector3 candidateXZ = new Vector3(Mathf.Cos(angle) * dist, 0f, Mathf.Sin(angle) * dist);

                // ★ 从 y=45f 向下发射（天空画城 v5 有 28m 灯塔），检查命中 Y >= -1f 避开下沉坑
                Vector3 rayOrigin = candidateXZ + Vector3.up * 45f;
                if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 80f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.point.y >= -1f)
                        return hit.point + Vector3.up * 1.2f;
                }
            }

            // ★ 保底回中心灯塔北侧（开阔、稳固、视野好）
            return new Vector3(0f, 5.0f, -18f);
        }

        private IEnumerator PhaseTimer(float seconds)
        {
            PhaseRemaining = seconds;
            _tickTimer = 0f;
            bool sprintBoostSet = false;  // ★ 战斗冲刺 pitch 状态标记（只触发一次 enable）

            while (PhaseRemaining > 0f)
            {
                yield return null;
                PhaseRemaining -= Time.deltaTime;
                _tickTimer += Time.deltaTime;

                // ★ 战斗阶段剩余 ≤20s → BGM pitch 提升到 1.12f（冲刺紧张感！）
                if (CurrentPhase == Phase.Combat && !sprintBoostSet && PhaseRemaining <= 20f)
                {
                    SimpleAudioBootstrap.SetBattleSprintBoost(true);
                    sprintBoostSet = true;
                }

                if (_tickTimer >= 1f)
                {
                    _tickTimer -= 1f;
                    OnPhaseTick?.Invoke(Mathf.Max(0, PhaseRemaining));
                }
            }
            PhaseRemaining = 0f;
            OnPhaseExit?.Invoke(CurrentPhase);
        }

        // ──── Drawing：15s 完整绘制时间（★ 不再 3s 就自动装蓝图 + 不再卡像素门槛） ────
        private IEnumerator DrawingPhase()
        {
            _drawingEarlyExit = false;
            Action<byte[]> onConfirmed = (_) => { _drawingEarlyExit = true; };
            if (CanvasUI != null) CanvasUI.OnWeaponConfirmed += onConfirmed;

            PhaseRemaining = 15f;
            _tickTimer = 0f;

            while (PhaseRemaining > 0f)
            {
                yield return null;
                PhaseRemaining -= Time.deltaTime;
                _tickTimer += Time.deltaTime;
                if (_tickTimer >= 1f) { _tickTimer -= 1f; OnPhaseTick?.Invoke(Mathf.Max(0, PhaseRemaining)); }

                // ★ 任何时候点"就这把！"或按回车都能确认开战（不卡像素门槛！）
                if (_drawingEarlyExit || Input.GetKeyDown(KeyCode.Return))
                {
                    PhaseRemaining = 0f;
                    break;
                }
            }

            if (CanvasUI != null) CanvasUI.OnWeaponConfirmed -= onConfirmed;
            PhaseRemaining = 0f;

            // ★ 只有 15s 到点且玩家没画任何东西时才用默认武器兜底
            if (WeaponController != null && WeaponController.CurrentPixelCount == 0)
            {
                CanvasUI?.AutoEquipBlueprint();
            }

            OnPhaseExit?.Invoke(CurrentPhase);
        }

        // ──── Showcase：3s 武器旋转亮相 ────
        private IEnumerator ShowcasePhase()
        {
            Quaternion startRot = WeaponController != null ? WeaponController.transform.localRotation : Quaternion.identity;
            PhaseRemaining = 3f;
            while (PhaseRemaining > 0f)
            {
                yield return null;
                PhaseRemaining -= Time.deltaTime;
                _tickTimer += Time.deltaTime;
                if (_tickTimer >= 1f) { _tickTimer -= 1f; OnPhaseTick?.Invoke(Mathf.Max(0, PhaseRemaining)); }

                if (WeaponController != null) WeaponController.transform.Rotate(0f, 90f * Time.deltaTime, 0f);
            }

            if (WeaponController != null) WeaponController.transform.localRotation = startRot;
            OnPhaseExit?.Invoke(CurrentPhase);
        }

        // ──── 安全区立体视觉系统：32 段光幕墙（高 15m） + 32 段地面荧光环 ────
        private const int Segments = 32;

        private void BuildSafeZoneVisuals()
        {
            if (_safeZoneVisualRoot != null) Destroy(_safeZoneVisualRoot.gameObject);
            var rootGo = new GameObject("SafeZone_Visual");
            _safeZoneVisualRoot = rootGo.transform;

            // 半透明霓虹青光幕墙材质
            // ★ 调暗透明度 + 降低墙高（原 alpha 180/190 ≈ 70% 不透明，15m 高墙完全挡视野）
            _wallMatCyan = Core.SafeMaterialFactory.CreateTransparentMaterial("Wall_Cyan");
            Core.SafeMaterialFactory.ApplyColor(_wallMatCyan, new Color32(0x30, 0xE0, 0xD0, 90));  // ~35% 透明

            _wallMatRed = Core.SafeMaterialFactory.CreateTransparentMaterial("Wall_Red");
            Core.SafeMaterialFactory.ApplyColor(_wallMatRed, new Color32(0xFF, 0x3B, 0x30, 100)); // ~40% 透明

            _ringMat = Core.SafeMaterialFactory.CreateLitMaterial("Ring_Fluo");
            Core.SafeMaterialFactory.ApplyColor(_ringMat, new Color32(0x30, 0xE0, 0xD0, 0xFF));

            float radius = SafeZoneInitialRadius;

            // ─── 光幕墙段：高 5m（腰部高度，视线穿过不挡），中心在 y=2.5 ───
            _wallSegments = new Transform[Segments];
            for (int i = 0; i < Segments; i++)
            {
                float angle = (i / (float)Segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Wall_{i:D2}";
                seg.transform.SetParent(_safeZoneVisualRoot, false);
                seg.transform.position = new Vector3(x, 2.5f, z); // ★ 墙高 5m（腰部以下）
                seg.transform.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
                float segWidth = 2f * Mathf.PI * radius / Segments + 0.1f;
                seg.transform.localScale = new Vector3(0.05f, 5f, segWidth); // ★ 墙高 5m
                var sr = seg.GetComponent<MeshRenderer>();
                sr.sharedMaterial = _wallMatCyan;
                Destroy(seg.GetComponent<Collider>());
                _wallSegments[i] = seg.transform;
            }

            // ─── 地面粗荧光边界环：宽 1.0m（之前 0.65m），贴地 y=0.06m ───
            _ringSegments = new Transform[Segments];
            for (int i = 0; i < Segments; i++)
            {
                float angle = (i / (float)Segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;

                var seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"Ring_{i:D2}";
                seg.transform.SetParent(_safeZoneVisualRoot, false);
                seg.transform.position = new Vector3(x, 0.06f, z);
                seg.transform.localRotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
                float segWidth = 2f * Mathf.PI * radius / Segments + 0.1f;
                seg.transform.localScale = new Vector3(1.0f, 0.06f, segWidth); // ★ 宽 1.0m（更粗）
                seg.GetComponent<MeshRenderer>().sharedMaterial = _ringMat;
                Destroy(seg.GetComponent<Collider>());
                _ringSegments[i] = seg.transform;
            }
        }

        /// <summary>缩圈协程每帧调用：把 32+32 段的 x/z 同步到新的半径。</summary>
        private void UpdateSafeZoneVisuals()
        {
            if (_safeZoneVisualRoot == null) return;
            float r = CurrentSafeZoneRadius;
            if (_wallSegments != null)
            {
                for (int i = 0; i < Segments; i++)
                {
                    float angle = (i / (float)Segments) * Mathf.PI * 2f;
                    float nx = Mathf.Cos(angle) * r;
                    float nz = Mathf.Sin(angle) * r;

                    if (_wallSegments[i] != null)
                    {
                        Vector3 pos = _wallSegments[i].position;
                        pos.x = Mathf.Lerp(pos.x, nx, 0.3f);
                        pos.z = Mathf.Lerp(pos.z, nz, 0.3f);
                        _wallSegments[i].position = pos;
                    }
                    if (_ringSegments != null && _ringSegments[i] != null)
                    {
                        Vector3 pos = _ringSegments[i].position;
                        pos.x = Mathf.Lerp(pos.x, nx, 0.3f);
                        pos.z = Mathf.Lerp(pos.z, nz, 0.3f);
                        _ringSegments[i].position = pos;
                    }
                }
            }
        }

        private void SetWallColorRed(bool red)
        {
            if (_wallSegments == null) return;
            Material mat = red ? _wallMatRed : _wallMatCyan;
            for (int i = 0; i < Segments; i++)
            {
                if (_wallSegments[i] == null) continue;
                var mr = _wallSegments[i].GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = mat;
            }
        }

        // ──── 外部接口 ────
        public void RestartFromDrawing()
        {
            if (_phaseRoutine != null) StopCoroutine(_phaseRoutine);
            _phaseRoutine = StartCoroutine(RoundLoopFromDrawing());
        }

        /// <summary>★ 彻底收掉当前回合：停所有协程、停缩圈、重置阶段 —— 返回封面/暂停返回封面必须调这个</summary>
        public void StopCurrentRound()
        {
            if (_phaseRoutine != null) { StopCoroutine(_phaseRoutine); _phaseRoutine = null; }
            StopSafeZone();
            CurrentPhase = Phase.RoundEnd; // 标记已结束
            PhaseRemaining = 0f;
            Time.timeScale = 1f;
        }

        private IEnumerator RoundLoopFromDrawing()
        {
            PhaseTransition(Phase.Drawing);
            yield return DrawingPhase();
            PhaseTransition(Phase.Showcase);
            yield return ShowcasePhase();
            PhaseTransition(Phase.Combat);
            yield return PhaseTimer(300f);  // ★ 5 分钟（300 秒）完整派对战斗时长
            PhaseTransition(Phase.RoundEnd);
            yield return PhaseTimer(5f);
            PhaseTransition(Phase.GalleryEnd);
            yield return PhaseTimer(10f);
            NextRound();
        }
    }
}
