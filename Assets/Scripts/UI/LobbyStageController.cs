using System.Collections;
using UnityEngine;
using PaintBlast.Combat;
using PaintBlast.Config;
using PaintBlast.Core;

namespace PaintBlast.UI
{
    /// <summary>
    /// 商业级 3D 团子游戏大厅舞台控制器：
    /// - 独立相机（120m 高空）+ 双层奶油画盘展台 + 6 色颜料点 + 预览团子 + 2 只小伙伴
    /// - 拖动旋转 / 点击跳跃 3D 互动
    /// - 不干扰主战场：开启大厅时禁用主相机，隐藏时恢复
    /// - 所有运行时材质走 SafeMaterialFactory，绝不用 DontSave
    /// </summary>
    public class LobbyStageController : MonoBehaviour
    {
        public static LobbyStageController Instance { get; private set; }

        /// <summary>当前 3D 大厅舞台是否处于显示状态（用于阻止画板在封面阶段误弹出）。</summary>
        public static bool IsLobbyVisible => Instance != null && Instance._stageRoot != null && Instance._stageRoot.activeSelf;

        // ★ 舞台原点（y=120m 高空，绝对不干扰主战场 y=0 的任何物体）
        public static readonly Vector3 StageOrigin = new Vector3(0f, 120f, -180f);

        private GameObject _stageRoot;
        private Camera _lobbyCamera;
        private Camera _mainCameraBackup;

        // 预览团子引用（对外供 SetPreviewSkinColor 调用）
        public SimpleAvatarCharacter PreviewAvatar { get; private set; }

        // —— 拖动旋转状态 ——
        private bool _isDragging;
        private float _lastMouseX;
        private float _previewYaw;

        // —— 跳跃动画状态 ——
        private bool _jumping;
        private float _jumpTimer;
        private const float JumpDuration = 0.55f;
        private Vector3 _jumpStartPos;

        // —— 漂浮动画 ——
        private float _floatTimer;
        private Transform[] _clouds;              // ★ 缓存云朵 Transform，避免帧循环 transform.Find
        private Transform _previewVisualRoot;    // ★ 缓存 VisualRoot，避免帧循环 transform.Find
        private Camera _activeCamera;            // ★ 缓存用于 WorldToScreenPoint 的相机（大厅= _lobbyCamera，回主场景= _mainCameraBackup）

        // ────────────────────────────────────────────────────────────────
        // 生命周期
        // ────────────────────────────────────────────────────────────────

        public static void Ensure()
        {
            if (Instance != null) return;
            var go = new GameObject("LobbyStageController");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LobbyStageController>();
        }

        /// <summary>显示大厅（创建舞台 + 切相机）。</summary>
        public static void EnsureAndShow()
        {
            Ensure();
            Instance.ShowInternal();
        }

        private void ShowInternal()
        {
            gameObject.SetActive(true);
            BuildOrRepairStage();
            if (_stageRoot != null) _stageRoot.SetActive(true);
            EnableLobbyCamera();
        }

        /// <summary>隐藏大厅（关闭舞台 + 恢复主相机）。</summary>
        public static void Hide()
        {
            if (Instance != null) Instance.HideInternal();
        }

        private void HideInternal()
        {
            if (_stageRoot != null) _stageRoot.SetActive(false);
            DisableLobbyCamera();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        // ────────────────────────────────────────────────────────────────
        // 舞台构建（幂等：EnsureAndShow 反复调用只 Build 一次）
        // ────────────────────────────────────────────────────────────────

        private void BuildOrRepairStage()
        {
            if (_stageRoot != null) return; // 已构建过，幂等

            _stageRoot = new GameObject("Lobby_Stage_Root");
            _stageRoot.transform.position = StageOrigin;

            BuildDisplayDisc(_stageRoot.transform);
            BuildPaintDots(_stageRoot.transform);
            _clouds = BuildFloatingClouds(_stageRoot.transform); // ★ 缓存云朵 Transform[]

            // ★ 舞台主角预览角色（按已选角色初始化，默认大肥鱼 / 克劳德 / 软萌团子）
            var playerAvatar = CreatePreviewAvatar("LobbyPlayerPreview", StageOrigin + new Vector3(0f, 0.05f, 0f));
            if (playerAvatar != null)
            {
                playerAvatar.transform.SetParent(_stageRoot.transform, true);
                _previewYaw = 165f;
                playerAvatar.transform.rotation = Quaternion.Euler(0f, _previewYaw, 0f); // 面向相机微偏 15°
                PreviewAvatar = playerAvatar;
                DisableCombatForPreview(playerAvatar);
                playerAvatar.ApplyCharacterModel(CharacterSelectionState.SelectedCharacterId);

                // ★ 缓存 VisualRoot，彻底消灭帧循环 transform.Find
                _previewVisualRoot = playerAvatar.transform.Find("VisualRoot");
                if (_previewVisualRoot == null && playerAvatar.VisualRoot != null)
                {
                    _previewVisualRoot = playerAvatar.VisualRoot;
                }
            }

            // 2 只小伙伴站台展示（默认展示另一位 3D 角色 + 经典团子）
            string selectedId = CharacterSelectionState.SelectedCharacterId;
            string comp1Id = selectedId == "claude" ? "mermaid_maid" : "claude";
            BuildCompanion(StageOrigin + new Vector3(-2.0f, 0.05f, 1.6f), new Color32(0x5B, 0x9D, 0xFF, 0xFF), comp1Id);
            BuildCompanion(StageOrigin + new Vector3(-1.2f, 0.05f, 2.4f), new Color32(0xFF, 0xD9, 0x4F, 0xFF), "default_mochi");

            // 独立大厅相机
            BuildLobbyCamera();
        }

        private static void BuildDisplayDisc(Transform root)
        {
            // 下层底座：Cylinder scale(3.2, 0.25, 3.2)，y=-0.25，暖木灰
            var baseCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            baseCyl.name = "Disc_Base";
            baseCyl.transform.SetParent(root, false);
            baseCyl.transform.localPosition = new Vector3(0f, -0.25f, 0f);
            baseCyl.transform.localScale = new Vector3(3.2f, 0.25f, 3.2f);
            baseCyl.GetComponent<MeshRenderer>().sharedMaterial = SafeMaterialFactory.CreateLitMaterial("Lobby_Disc_Base");
            var mbMat = baseCyl.GetComponent<MeshRenderer>().sharedMaterial;
            if (mbMat != null) mbMat.SetColor("_BaseColor", new Color(0xD8 / 255f, 0xD2 / 255f, 0xC5 / 255f));
            Object.Destroy(baseCyl.GetComponent<Collider>());

            // 上层圆盘：scale(2.7, 0.14, 2.7)，y=-0.05，暖纸白
            var topCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            topCyl.name = "Disc_Top";
            topCyl.transform.SetParent(root, false);
            topCyl.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            topCyl.transform.localScale = new Vector3(2.7f, 0.14f, 2.7f);
            topCyl.GetComponent<MeshRenderer>().sharedMaterial = SafeMaterialFactory.CreateLitMaterial("Lobby_Disc_Top");
            var mtMat = topCyl.GetComponent<MeshRenderer>().sharedMaterial;
            if (mtMat != null) mtMat.SetColor("_BaseColor", new Color(0xF7 / 255f, 0xF4 / 255f, 0xEC / 255f));
            Object.Destroy(topCyl.GetComponent<Collider>());
        }

        private static void BuildPaintDots(Transform root)
        {
            Color32[] colors = {
                new Color32(0xFF, 0x3B, 0x30, 0xFF), // 红
                new Color32(0x00, 0x7A, 0xFF, 0xFF), // 蓝
                new Color32(0xFF, 0xCC, 0x00, 0xFF), // 黄
                new Color32(0x34, 0xC7, 0x59, 0xFF), // 绿
                new Color32(0x1A, 0x1A, 0x1A, 0xFF), // 黑
                new Color32(0xF7, 0xF4, 0xEC, 0xFF), // 白
            };
            float ringR = 1.35f;
            float dotY = 0.09f;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * 60f * Mathf.Deg2Rad;
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = $"PaintDot_{i}";
                dot.transform.SetParent(root, false);
                dot.transform.localPosition = new Vector3(Mathf.Cos(angle) * ringR, dotY, Mathf.Sin(angle) * ringR);
                dot.transform.localScale = Vector3.one * 0.24f;
                dot.GetComponent<MeshRenderer>().sharedMaterial = SafeMaterialFactory.CreateLitMaterial($"Lobby_PaintDot_{i}");
                var mat = dot.GetComponent<MeshRenderer>().sharedMaterial;
                if (mat != null) mat.SetColor("_BaseColor", colors[i]);
                Object.Destroy(dot.GetComponent<Collider>());
            }
        }

        private static Transform[] BuildFloatingClouds(Transform root)
        {
            Transform[] clouds = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float z = Random.Range(6f, 14f);
                float x = Random.Range(-2.5f, 2.5f);
                float y = Random.Range(0.8f, 2.0f);
                var cloud = new GameObject($"Cloud_{i}");
                cloud.transform.SetParent(root, false);
                cloud.transform.localPosition = new Vector3(x, y, z);
                clouds[i] = cloud.transform;
                // 3 个大小白球组合（蓬松感）
                for (int j = 0; j < 3; j++)
                {
                    var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    s.name = $"Blob_{j}";
                    s.transform.SetParent(cloud.transform, false);
                    s.transform.localPosition = new Vector3((j - 1) * 0.3f, Random.Range(0f, 0.1f), Random.Range(-0.1f, 0.1f));
                    float size = Random.Range(0.2f, 0.38f);
                    s.transform.localScale = Vector3.one * size;
                    s.GetComponent<MeshRenderer>().sharedMaterial = SafeMaterialFactory.CreateLitMaterial("Lobby_Cloud");
                    var m = s.GetComponent<MeshRenderer>().sharedMaterial;
                    if (m != null) m.SetColor("_BaseColor", new Color(1f, 1f, 1f, 1f));
                    Object.Destroy(s.GetComponent<Collider>());
                }
            }
            return clouds;
        }

        private static SimpleAvatarCharacter CreatePreviewAvatar(string goName, Vector3 worldPos)
        {
            var go = new GameObject(goName);
            go.transform.position = worldPos;
            var avatar = go.AddComponent<SimpleAvatarCharacter>();
            return avatar;
        }

        private void BuildCompanion(Vector3 worldPos, Color32 bodyColor, string characterId = "default_mochi")
        {
            var avatar = CreatePreviewAvatar("LobbyCompanion_" + characterId, worldPos);
            if (avatar != null)
            {
                if (_stageRoot != null) avatar.transform.SetParent(_stageRoot.transform, true);
                avatar.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                avatar.SetBodyPaint(bodyColor);
                DisableCombatForPreview(avatar);
                if (!string.IsNullOrEmpty(characterId) && characterId != "default_mochi")
                {
                    avatar.ApplyCharacterModel(characterId);
                }
            }
        }

        private static Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null) return null;
            for (int i = 0; i < parent.childCount; i++)
            {
                var c = parent.GetChild(i);
                if (c.name == targetName) return c;
                var found = FindChildRecursive(c, targetName);
                if (found != null) return found;
            }
            return null;
        }

        private static void DisableCombatForPreview(SimpleAvatarCharacter avatar)
        {
            // 隐藏头顶血条（HealthBar 子节点）
            var bar = FindChildRecursive(avatar.transform, "HealthBar");
            if (bar != null) bar.gameObject.SetActive(false);

            // 禁用 AI 组件（如果挂了）
            var ai = avatar.GetComponent<AvatarCombatMotor>();
            if (ai != null) ai.enabled = false;
        }

        private void BuildLobbyCamera()
        {
            _lobbyCamera = new GameObject("LobbyCamera").AddComponent<Camera>();
            _lobbyCamera.transform.SetParent(_stageRoot.transform, false);
            _lobbyCamera.transform.position = StageOrigin + new Vector3(1.1f, 1.55f, -4.2f);
            _lobbyCamera.transform.LookAt(StageOrigin + new Vector3(0.55f, 0.95f, 0f));
            _lobbyCamera.fieldOfView = 40f;
            _lobbyCamera.clearFlags = CameraClearFlags.SolidColor;
            _lobbyCamera.backgroundColor = new Color(0x8F / 255f, 0xD3 / 255f, 0xFF / 255f);
            _lobbyCamera.depth = 100; // 确保在主相机之上
            _lobbyCamera.enabled = false;

            // 备份主相机 + 设置激活相机（用于 WorldToScreenPoint，彻底消灭帧循环 Camera.main）
            _mainCameraBackup = Camera.main;
            _activeCamera = _lobbyCamera;
        }

        // ────────────────────────────────────────────────────────────────
        // 相机切换（绝对不干扰主战场）
        // ────────────────────────────────────────────────────────────────

        private void EnableLobbyCamera()
        {
            if (_lobbyCamera == null) return;
            if (_mainCameraBackup != null) _mainCameraBackup.enabled = false;
            _lobbyCamera.enabled = true;
            _activeCamera = _lobbyCamera;
            Physics.autoSyncTransforms = true;
            Physics.queriesHitBackfaces = false;
        }

        private void DisableLobbyCamera()
        {
            if (_lobbyCamera != null) _lobbyCamera.enabled = false;
            if (_mainCameraBackup != null)
            {
                _mainCameraBackup.enabled = true;
                _activeCamera = _mainCameraBackup;
            }
        }

        private void OnDestroy()
        {
            DisableLobbyCamera();
        }

        // ────────────────────────────────────────────────────────────────
        // SetPreviewSkinColor（外部换装按钮调用）
        // ────────────────────────────────────────────────────────────────

        public void SetPreviewSkinColor(Color32 bodyAccent, Color32 hatColor)
        {
            if (PreviewAvatar == null) return;
            PreviewAvatar.SetBodyColor(bodyAccent);
            TriggerCuteJump();
        }

        /// <summary>切换大厅舞台中央预览角色（写入全局 CharacterSelectionState）。</summary>
        public void SetPreviewCharacter(string characterId)
        {
            CharacterSelectionState.Select(characterId);
            if (PreviewAvatar == null) return;
            PreviewAvatar.ApplyCharacterModel(CharacterSelectionState.SelectedCharacterId);
            // ★ 切换角色瞬间触发：程序化骨骼角色 0.6s 小跳 + 开心摆手 Pose
            PreviewAvatar.TriggerSelectPop();
            TriggerCuteJump();
        }

        /// <summary>在大厅舞台上实时预览 2×2 颜艺表情。</summary>
        public void SetPreviewExpression(AnimeExpressionType expression)
        {
            if (PreviewAvatar == null) return;
            PreviewAvatar.SetExpression(expression, 0f);
            TriggerCuteJump();
        }

        // ────────────────────────────────────────────────────────────────
        // 每帧更新：拖动旋转 + 点击跳跃 + 漂浮动画
        // ────────────────────────────────────────────────────────────────

        private void Update()
        {
            if (_stageRoot == null || !_stageRoot.activeSelf) return;
            _floatTimer += Time.deltaTime;

            HandleDragRotate();
            HandleClickJump();
            UpdateJumping();
            UpdateIdleFloat();
        }

        // 左 65% 屏幕区域拖动 → 绕 Y 轴旋转主角团子
        private void HandleDragRotate()
        {
            bool leftArea = Input.mousePosition.x < Screen.width * 0.65f;
            if (Input.GetMouseButtonDown(0) && leftArea)
            {
                _isDragging = true;
                _lastMouseX = Input.mousePosition.x;
            }
            if (_isDragging && Input.GetMouseButton(0))
            {
                float dx = Input.mousePosition.x - _lastMouseX;
                _lastMouseX = Input.mousePosition.x;
                _previewYaw -= dx * 0.45f;
                if (PreviewAvatar != null)
                {
                    PreviewAvatar.transform.rotation = Quaternion.Euler(0f, _previewYaw, 0f);
                }
            }
            if (Input.GetMouseButtonUp(0)) _isDragging = false;
        }

        private void HandleClickJump()
        {
            if (Input.GetMouseButtonDown(0) && !_isDragging)
            {
                // ★ 用缓存的 _activeCamera，彻底消灭帧循环 Camera.main 访问
                if (PreviewAvatar != null && _activeCamera != null)
                {
                    Vector3 screenPos = _activeCamera.WorldToScreenPoint(PreviewAvatar.transform.position);
                    float dist = Vector2.Distance(Input.mousePosition, screenPos);
                    if (dist < 200f) TriggerCuteJump();
                }
            }
        }

        public void TriggerCuteJump()
        {
            if (PreviewAvatar == null || _jumping) return;
            _jumping = true;
            _jumpTimer = JumpDuration;
            _jumpStartPos = PreviewAvatar.transform.position;
        }

        private void UpdateJumping()
        {
            if (!_jumping || PreviewAvatar == null) return;
            _jumpTimer -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(_jumpTimer / JumpDuration);
            Vector3 target = _jumpStartPos + Vector3.up * Mathf.Sin(t * Mathf.PI) * 0.45f;
            PreviewAvatar.transform.position = target;
            // ★ 用缓存的 _previewVisualRoot，彻底消灭帧循环 transform.Find
            if (_previewVisualRoot != null)
            {
                float squash = 1f + 0.28f * Mathf.Sin(t * Mathf.PI);
                float stretch = 1f - 0.24f * Mathf.Sin(t * Mathf.PI);
                _previewVisualRoot.localScale = new Vector3(stretch, squash, stretch);
            }
            if (_jumpTimer <= 0f)
            {
                _jumping = false;
                PreviewAvatar.transform.position = _jumpStartPos;
                if (_previewVisualRoot != null) _previewVisualRoot.localScale = Vector3.one;
            }
        }

        private void UpdateIdleFloat()
        {
            // ★ 用缓存的 _clouds[]，彻底消灭帧循环 transform.Find
            if (_clouds == null) return;
            for (int i = 0; i < _clouds.Length; i++)
            {
                var cloud = _clouds[i];
                if (cloud == null) continue;
                float drift = Mathf.Sin(_floatTimer * 0.15f + i) * 0.003f;
                cloud.localPosition += new Vector3(drift, 0f, 0f);
            }
        }
    }
}
