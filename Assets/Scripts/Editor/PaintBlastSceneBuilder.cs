using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PaintBlast.Combat;
using PaintBlast.Canvas;
using PaintBlast.Editor;
using PaintBlast.UI;

namespace PaintBlast.EditorTools
{
    /// <summary>
    /// 总控场景构建：幂等地一次性完成可破坏地板 + 玩家(挂全组件+WeaponLoadoutController)
    /// + 4 个 AI 假人(TeamId=1/2 + AvatarCombatMotor) + UI + RoundFlowController。
    /// 入口：PaintBlast/Build Complete Scene
    /// </summary>
    public static class PaintBlastSceneBuilder
    {
        private const string RootName = "PaintBlast_Root";
        private const string SceneFolder = "Assets/Scenes";
        private const string SceneFileName = "PaintBlast_Main";

        [MenuItem("PaintBlast/Build Complete Scene")]
        public static void BuildCompleteScene()
        {
            // 1. 确保 URP Renderer 就绪
            MvpRenderPipelineSetup.SetupRenderPipeline();

            // 2. 创建/打开新场景（幂等：如果已有同名 Root 就清空重建）
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EnsureFolder(SceneFolder);

            GameObject root = GameObject.Find(RootName);
            if (root != null) Object.DestroyImmediate(root);
            root = new GameObject(RootName);

            // 2.5 自动构建浮空安全区擂台（无外围空气墙，可被推出去）
            PaintBlast.Editor.ValorantArenaBuilder.Build();

            // 3. 可破坏地板网格（EraseFloor / Eraser 颜料联动）—— 注意：不再生成静态 Arena_Floor 底板，
            //    DestructibleFloorGrid 会在运行时程序化生成自己的可破坏地板 tile，上面再叠静态底板会遮挡擦除效果。
            var floorGrid = new GameObject("DestructibleFloorGrid");
            floorGrid.transform.SetParent(root.transform);
            var grid = floorGrid.AddComponent<DestructibleFloorGrid>();

            // 4. 玩家（1P，挂全组件 + WeaponLoadoutController）
            GameObject playerGo = new GameObject("Player");
            playerGo.transform.SetParent(root.transform);
            playerGo.transform.position = new Vector3(0f, 1.2f, 0f);  // 浮空擂台中心
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0);
            var player = playerGo.AddComponent<FirstPersonPlayerController>();

            // 相机
            GameObject camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(playerGo.transform);
            camGo.transform.localPosition = new Vector3(0, 1.6f, 0);
            camGo.tag = "MainCamera";
            camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();

            // 武器
            GameObject weaponGo = new GameObject("PaintWeapon");
            weaponGo.transform.SetParent(playerGo.transform);
            weaponGo.transform.localPosition = new Vector3(0.3f, 1.4f, 0.5f);
            var weaponCtrl = weaponGo.AddComponent<PaintWeaponController>();
            var recoil = weaponGo.AddComponent<WeaponRecoilMotion>();

            // 三槽位武器管理器（CacheRefs 自动查找 PlayerController / MainCamera / PaintWeapon）
            var loadout = playerGo.AddComponent<WeaponLoadoutController>();

            // 5. 画板 UI
            var canvasGo = new GameObject("PaintCanvasUI_Root");
            canvasGo.transform.SetParent(root.transform);
            canvasGo.AddComponent<UnityEngine.Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            canvasGo.AddComponent<PaintCanvasUI>();

            // 6. AI 小团子（4 个，TeamId 为 1 和 2 —— 不出现 0）
            string[] aiNames = { "草莓团子", "蓝莓麻糬", "柠檬豆豆", "芝麻球球" };
            var aiSpawns = new Vector3[]
            {
                new Vector3(10f, 1.2f, 8f),
                new Vector3(-10f, 1.2f, 8f),
                new Vector3(8f, 1.2f, -10f),
                new Vector3(-8f, 1.2f, -10f),
            };
            var aiBehaviors = new[]
            {
                AvatarCombatMotor.AvatarBehavior.CombatBot,
                AvatarCombatMotor.AvatarBehavior.CombatBot,
                AvatarCombatMotor.AvatarBehavior.CombatBot,
                AvatarCombatMotor.AvatarBehavior.PatrolTarget,
            };
            for (int i = 0; i < aiSpawns.Length; i++)
            {
                var avatarGo = new GameObject($"AI_{aiNames[i]}");
                avatarGo.transform.SetParent(root.transform);
                avatarGo.transform.position = aiSpawns[i];
                var avatar = avatarGo.AddComponent<SimpleAvatarCharacter>();
                avatar.PlayerName = aiNames[i];
                avatar.TeamId = 1 + (i % 2); // 1 或 2，TeamId 0 预留给"未分组"

                // AvatarCombatMotor：RequireComponent 会自动确保 CharacterController 存在
                var motor = avatarGo.AddComponent<AvatarCombatMotor>();
                motor.Behavior = aiBehaviors[i];
            }

            // 7. RoundFlowController（单局循环总控）
            var flowGo = new GameObject("RoundFlowController");
            flowGo.transform.SetParent(root.transform);
            var flow = flowGo.AddComponent<RoundFlowController>();

            // 8. HUD（GameFrontendHUD 会自动在 Awake 里程序化构建 Canvas）
            var hudGo = new GameObject("Frontend_UI_Root");
            hudGo.transform.SetParent(root.transform);
            hudGo.AddComponent<GameFrontendHUD>();

            // 9. 中文字体确保就绪
            EnsureChineseFont();

            // 10. 环境光 + 方向光
            var lightGo = new GameObject("DirectionalLight");
            lightGo.transform.SetParent(root.transform);
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.35f, 0.38f, 0.45f);

            // 11. 标记脏 + 保存
            EditorUtility.SetDirty(root);
            EditorSceneManager.MarkSceneDirty(scene);

            // 保存到 Assets/Scenes/
            EnsureFolder(SceneFolder);
            string scenePath = Path.Combine(SceneFolder, SceneFileName + ".unity");
            EditorSceneManager.SaveScene(scene, scenePath);

            Debug.Log($"[PaintBlastSceneBuilder] ✅ 构建完成：{RootName}（{aiSpawns.Length} 个 AI + 玩家 + 画板 + RoundFlowController）→ {scenePath}");
        }

        private static void EnsureChineseFont()
        {
            string fontDir = "Assets/Resources/Fonts";
            EnsureFolder(fontDir);
            // 已由 ChineseFontImporter.cs 在导入时自动处理，这里只做日志
            var font = Resources.Load<Font>("Fonts/PreviewChinese");
            if (font == null) Debug.LogWarning("[PaintBlastSceneBuilder] 找不到中文字体 Resources/Fonts/PreviewChinese，请运行 PaintBlast/Import Chinese Font");
            else Debug.Log("[PaintBlastSceneBuilder] ✅ 中文字体就绪");
        }

        private static void EnsureFolder(string path)
        {
            if (!AssetDatabase.IsValidFolder(path))
            {
                string[] parts = path.Split('/');
                string current = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    string next = current + "/" + parts[i];
                    if (!AssetDatabase.IsValidFolder(next))
                        AssetDatabase.CreateFolder(current, parts[i]);
                    current = next;
                }
            }
        }
    }
}
