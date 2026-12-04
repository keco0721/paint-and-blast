using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PaintBlast.Canvas;
using PaintBlast.Combat;
using PaintBlast.Core;

namespace PaintBlast.Editor
{
    /// <summary>
    /// Sprint 1 单机试玩场景一键搭建工具。
    ///
    /// 用法：Unity 顶部菜单 → PaintBlast → Build Sprint 1 MVP Scene
    ///
    /// 会自动生成：
    /// - 方向光 + 素描色大地板（40×40 米）；
    /// - 3 个带 Rigidbody 的测试靶子（子弹能撞飞）；
    /// - Player（CharacterController + MainCamera + WeaponHolder + FirstPersonPlayerController + PaintWeaponController）；
    /// - 画板 UI（32×32 RawImage、确认 / 清空按钮、状态文本、颜料色块、PaintCanvasUI）+ EventSystem；
    /// - 武器材质球（PaintBlast/URP_VoxelVertexColor）与子弹材质球；
    /// - 所有 [SerializeField] 引用通过 SerializedObject 自动连线，不需要手动拖。
    ///
    /// 说明：本脚本只写场景对象，不手改任何 .unity / .prefab / .meta 文件内容。
    /// 颜色全部取自 ArtPalette.json 的口径，文案全部取自 Localization.json。
    /// </summary>
    public static class MvpSceneBuilder
    {
        #region 常量

        private const string RootName = "MvpScene_Root";
        private const string MaterialFolder = "Assets/Materials";
        private const string WeaponShaderName = "PaintBlast/URP_VoxelVertexColor";
        private const string WeaponMaterialPath = "Assets/Materials/MVP_WeaponVoxel.mat";
        private const string ProjectileMaterialPath = "Assets/Materials/MVP_Projectile.mat";
        private const string SceneFolder = "Assets/Scenes";
        private const string SceneFileName = "MvpScene";

        // 场景尺寸（米）
        private const float FloorSize = 40f;
        private const float FloorThickness = 1f;
        private const float TargetSize = 1.2f;

        #endregion

        #region 本地化读取（文案只来自 Localization.json）

        [Serializable]
        public class LocalizationTable
        {
            public string version;
            public string defaultLanguage;
            public LocalizationEntry[] strings;
        }

        [Serializable]
        public class LocalizationEntry
        {
            public int id;
            public string key;
            public string zhHans;
            public string en;
            public string ja;
        }

        private static LocalizationTable _localization;
        private static bool _localizationLoaded;
        private static Sprite _whiteSprite;

        #endregion

        #region 菜单入口

        [MenuItem("PaintBlast/Build Sprint 1 MVP Scene")]
        public static void BuildMvpScene()
        {
            MvpRenderPipelineSetup.SetupRenderPipeline();

            EnsureFolder(MaterialFolder);

            Material floorMaterial = GetOrCreateLitMaterial("MVP_Floor", ParseHexColor("#E3DCCB"));
            Material targetMaterialA = GetOrCreateLitMaterial("MVP_TargetA", ParseHexColor("#FF3B30"));
            Material targetMaterialB = GetOrCreateLitMaterial("MVP_TargetB", ParseHexColor("#007AFF"));
            Material targetMaterialC = GetOrCreateLitMaterial("MVP_TargetC", ParseHexColor("#FFCC00"));
            Material weaponMaterial = GetOrCreateWeaponMaterial();
            Material projectileMaterial = GetOrCreateLitMaterial("MVP_Projectile", Color.white);

            GameObject root = CreateRoot();

            BuildLighting(root);
            BuildFloor(root, floorMaterial);
            BuildTargets(root, targetMaterialA, targetMaterialB, targetMaterialC);

            CanvasRefs canvasRefs = BuildCanvasUi(root);
            BuildPlayer(root, canvasRefs, weaponMaterial, projectileMaterial);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();

            Debug.Log("[MvpSceneBuilder] Sprint 1 试玩场景已生成！按 Play 开始试玩：\n"
                      + "  1) 鼠标左键在 32×32 画板上涂鸦（1~6 换颜料，[ ] 换笔刷，右键擦除）\n"
                      + "  2) 回车或点「就这把！」确认 → 自动生成 3D 枪并进入战斗模式\n"
                      + "  3) 战斗模式：按住左键开火，Tab 切回画板重画，R 恢复满颜料\n"
                      + "请自行 Ctrl+S 保存场景。");
        }

        #endregion

        #region 命令行 / 批量入口

        /// <summary>
        /// 建场景并存盘到 Assets/Scenes/MvpScene.unity。
        /// 命令行用法：Unity.exe -batchmode -quit -projectPath &lt;工程&gt; -executeMethod PaintBlast.Editor.MvpSceneBuilder.BuildAndSaveScene
        /// </summary>
        [MenuItem("PaintBlast/Build Sprint 1 MVP Scene And Save")]
        public static void BuildAndSaveScene()
        {
            BuildMvpScene();

            EnsureFolder(SceneFolder);
            string path = SceneFolder + "/" + SceneFileName + ".unity";

            if (!EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path))
            {
                Debug.LogError("[MvpSceneBuilder] 场景保存失败：" + path);
                return;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[MvpSceneBuilder] 场景已保存：" + path + "（可直接打开按 Play 试玩）");
        }

        #endregion

        #region 场景搭建

        private static GameObject CreateRoot()
        {
            GameObject existing = GameObject.Find(RootName);
            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing);
            }

            GameObject root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Build MVP Scene");
            return root;
        }

        private static void BuildLighting(GameObject root)
        {
            GameObject lightGo = new GameObject("Directional Light");
            Undo.RegisterCreatedObjectUndo(lightGo, "Build MVP Scene");
            lightGo.transform.SetParent(root.transform);
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = ParseHexColor("#FFF4E0");
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientLight = ParseHexColor("#F2F4F8");
            RenderSettings.ambientSkyColor = ParseHexColor("#F2F4F8");
            RenderSettings.ambientEquatorColor = ParseHexColor("#E8E3D6");
        }

        private static void BuildFloor(GameObject root, Material material)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(floor, "Build MVP Scene");
            floor.name = "Floor";
            floor.transform.SetParent(root.transform);
            floor.transform.position = new Vector3(0f, -FloorThickness * 0.5f, 0f);
            floor.transform.localScale = new Vector3(FloorSize, FloorThickness, FloorSize);
            ApplyMaterial(floor, material);
        }

        private static void BuildTargets(GameObject root, Material materialA, Material materialB, Material materialC)
        {
            Vector3[] positions = new Vector3[3]
            {
                new Vector3(0f, TargetSize * 0.5f, 8f),
                new Vector3(-4f, TargetSize * 0.5f, 13f),
                new Vector3(4f, TargetSize * 0.5f, 13f)
            };

            Material[] materials = new Material[3] { materialA, materialB, materialC };

            for (int i = 0; i < positions.Length; i++)
            {
                GameObject target = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Undo.RegisterCreatedObjectUndo(target, "Build MVP Scene");
                target.name = "Target_" + (i + 1);
                target.transform.SetParent(root.transform);
                target.transform.position = positions[i];
                target.transform.localScale = new Vector3(TargetSize, TargetSize, TargetSize);
                ApplyMaterial(target, materials[i]);

                Rigidbody body = target.AddComponent<Rigidbody>();
                body.mass = 5f;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.interpolation = RigidbodyInterpolation.Interpolate;
            }
        }

        private static void BuildPlayer(GameObject root, CanvasRefs canvas, Material weaponMaterial, Material projectileMaterial)
        {
            GameObject player = new GameObject("Player");
            Undo.RegisterCreatedObjectUndo(player, "Build MVP Scene");
            player.transform.SetParent(root.transform);
            player.transform.position = new Vector3(0f, 0.05f, -4f);
            player.tag = "Player";

            CharacterController controller = player.AddComponent<CharacterController>();
            controller.height = 1.8f;
            controller.radius = 0.35f;
            controller.center = new Vector3(0f, 0.9f, 0f);
            controller.stepOffset = 0.3f;
            controller.slopeLimit = 45f;
            controller.skinWidth = 0.03f;

            // 主相机：视角 + 听觉
            GameObject cameraGo = new GameObject("MainCamera");
            Undo.RegisterCreatedObjectUndo(cameraGo, "Build MVP Scene");
            cameraGo.transform.SetParent(player.transform);
            cameraGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            cameraGo.tag = "MainCamera";

            Camera camera = cameraGo.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 200f;
            camera.fieldOfView = 70f;
            cameraGo.AddComponent<AudioListener>();

            // 武器挂点：挂在相机下，枪口朝向 = 相机前方
            GameObject holder = new GameObject("WeaponHolder");
            Undo.RegisterCreatedObjectUndo(holder, "Build MVP Scene");
            holder.transform.SetParent(cameraGo.transform);
            holder.transform.localPosition = new Vector3(0.28f, -0.24f, 0.45f);
            holder.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

            MeshFilter meshFilter = holder.AddComponent<MeshFilter>();
            MeshRenderer meshRenderer = holder.AddComponent<MeshRenderer>();
            ApplyMaterial(holder, weaponMaterial);

            FirstPersonPlayerController playerController = player.AddComponent<FirstPersonPlayerController>();
            PaintWeaponController weaponController = player.AddComponent<PaintWeaponController>();
            WeaponLoadoutController loadoutController = player.AddComponent<WeaponLoadoutController>();

            WirePlayerController(playerController, controller, cameraGo.transform);
            WireWeaponController(weaponController, canvas.CanvasUI, playerController, holder.transform,
                meshFilter, meshRenderer, weaponMaterial, camera, projectileMaterial);

            // —— WeaponLoadoutController 自动连线 ——
            SerializedObject so = new SerializedObject(loadoutController);
            AssignObject(so, "_weaponHolder", holder.transform);
            AssignObject(so, "_mainCamera", camera);
            AssignObject(so, "_playerController", playerController);
            AssignObject(so, "_paintWeapon", weaponController);
            so.ApplyModifiedPropertiesWithoutUndo();

            // —— DestructibleFloorGrid：可破坏地板，橡皮擦颜料需要 ——
            var floorGrid = new GameObject("DestructibleFloorGrid");
            Undo.RegisterCreatedObjectUndo(floorGrid, "Build MVP Scene");
            floorGrid.transform.SetParent(root.transform);
            floorGrid.transform.position = new Vector3(0f, 0.01f, 0f);
            floorGrid.AddComponent<DestructibleFloorGrid>();
        }

        #endregion

        #region 画板 UI

        private class CanvasRefs
        {
            public PaintCanvasUI CanvasUI;
            public RawImage CanvasImage;
            public Text StatusText;
            public Button ConfirmButton;
            public Button ClearButton;
            public Image PaintSwatch;
            public GameObject CanvasRoot;
        }

        private static CanvasRefs BuildCanvasUi(GameObject root)
        {
            CanvasRefs refs = new CanvasRefs();

            GameObject canvasGo = new GameObject("Canvas");
            Undo.RegisterCreatedObjectUndo(canvasGo, "Build MVP Scene");
            canvasGo.transform.SetParent(root.transform);

            // 注意：当前命名空间是 PaintBlast.Editor，父命名空间 PaintBlast 下有同名子命名空间
            // PaintBlast.Canvas，所以 Canvas 类型必须写全限定名 UnityEngine.Canvas。
            UnityEngine.Canvas canvas = canvasGo.AddComponent<UnityEngine.Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();

            // 事件系统：Legacy Input 下用 StandaloneInputModule，按钮才点得动
            GameObject eventSystem = new GameObject("EventSystem");
            Undo.RegisterCreatedObjectUndo(eventSystem, "Build MVP Scene");
            eventSystem.transform.SetParent(root.transform);
            eventSystem.AddComponent<EventSystem>();
            eventSystem.AddComponent<StandaloneInputModule>();

            // 面板
            RectTransform panel = CreateUIObject("CanvasPanel", canvasGo.transform);
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = new Vector2(560f, 720f);

            Image panelImage = panel.gameObject.AddComponent<Image>();
            panelImage.sprite = GetWhiteSprite();
            panelImage.color = ParseHexColor("#FFFDF7");

            // 标题
            Text title = CreateText("TitleText", panel, ParseHexColor("#1A1A1A"), 30, TextAnchor.MiddleCenter);
            SetAnchors(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -18f), new Vector2(520f, 48f));
            title.text = GetLocalizedText("draw.title");

            // 颜料色块
            Image swatch = CreateImage("PaintSwatch", panel, ParseHexColor("#FF3B30"));
            SetAnchors(swatch.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -20f), new Vector2(44f, 44f));

            // 32×32 画板（下移 20px，避免顶到标题与颜料色块）
            RawImage canvasImage = CreateRawImage("CanvasImage", panel);
            SetAnchors(canvasImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 40f), new Vector2(480f, 480f));

            // 状态文本（笔刷尺寸由 PaintCanvasUI 运行时写入）
            Text status = CreateText("StatusText", panel, ParseHexColor("#4A4A4E"), 22, TextAnchor.MiddleCenter);
            SetAnchors(status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 140f), new Vector2(520f, 36f));

            // 操作提示（文案来自 Localization.json）
            Text hint = CreateText("HintText", panel, ParseHexColor("#8C8C93"), 20, TextAnchor.MiddleCenter);
            SetAnchors(hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 100f), new Vector2(520f, 36f));
            hint.text = GetLocalizedText("draw.hint");

            // 按钮
            Button clearButton = CreateButton("ClearButton", panel, GetLocalizedText("draw.clear_canvas"),
                ParseHexColor("#8C8C93"));
            SetAnchors(clearButton.GetComponent<RectTransform>(), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 24f), new Vector2(220f, 60f));

            Button confirmButton = CreateButton("ConfirmButton", panel, GetLocalizedText("draw.confirm_weapon"),
                ParseHexColor("#FF3B30"));
            SetAnchors(confirmButton.GetComponent<RectTransform>(), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 24f), new Vector2(220f, 60f));

            // PaintCanvasUI 挂在 Canvas 根节点上（面板只是它的显隐容器）
            PaintCanvasUI canvasUI = canvasGo.AddComponent<PaintCanvasUI>();
            WireCanvasUI(canvasUI, canvasImage, status, confirmButton, clearButton, panel.gameObject, swatch);

            refs.CanvasUI = canvasUI;
            refs.CanvasImage = canvasImage;
            refs.StatusText = status;
            refs.ConfirmButton = confirmButton;
            refs.ClearButton = clearButton;
            refs.PaintSwatch = swatch;
            refs.CanvasRoot = panel.gameObject;

            return refs;
        }

        #endregion

        #region 自动连线（SerializedObject）

        private static void WirePlayerController(FirstPersonPlayerController target, CharacterController controller,
            Transform cameraTransform)
        {
            SerializedObject so = new SerializedObject(target);
            AssignObject(so, "_characterController", controller);
            AssignObject(so, "_cameraTransform", cameraTransform);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireWeaponController(PaintWeaponController target, PaintCanvasUI canvasUI,
            FirstPersonPlayerController playerController, Transform weaponHolder, MeshFilter meshFilter,
            MeshRenderer meshRenderer, Material weaponMaterial, Camera aimCamera, Material projectileMaterial)
        {
            SerializedObject so = new SerializedObject(target);
            AssignObject(so, "_canvasUI", canvasUI);
            AssignObject(so, "_playerController", playerController);
            AssignObject(so, "_weaponHolder", weaponHolder);
            AssignObject(so, "_weaponMeshFilter", meshFilter);
            AssignObject(so, "_weaponMeshRenderer", meshRenderer);
            AssignObject(so, "_weaponMaterial", weaponMaterial);
            AssignObject(so, "_aimCamera", aimCamera);
            AssignObject(so, "_projectileMaterial", projectileMaterial);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireCanvasUI(PaintCanvasUI target, RawImage canvasImage, Text statusText,
            Button confirmButton, Button clearButton, GameObject canvasRoot, Image paintSwatch)
        {
            SerializedObject so = new SerializedObject(target);
            AssignObject(so, "_canvasImage", canvasImage);
            AssignObject(so, "_statusText", statusText);
            AssignObject(so, "_confirmButton", confirmButton);
            AssignObject(so, "_clearButton", clearButton);
            AssignObject(so, "_canvasRoot", canvasRoot);
            AssignObject(so, "_paintSwatch", paintSwatch);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void AssignObject(SerializedObject so, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty property = so.FindProperty(propertyName);
            if (property == null)
            {
                Debug.LogError("[MvpSceneBuilder] 找不到序列化字段 " + propertyName
                               + "（脚本字段名可能改过），请手动连线。");
                return;
            }

            property.objectReferenceValue = value;
        }

        #endregion

        #region UI 构件工具

        private static RectTransform CreateUIObject(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, "Build MVP Scene");
            go.transform.SetParent(parent, false);
            return go.GetComponent<RectTransform>();
        }

        private static void SetAnchors(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPosition, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
        }

        private static Text CreateText(string name, Transform parent, Color color, int fontSize, TextAnchor alignment)
        {
            RectTransform rect = CreateUIObject(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = GetDefaultFont();
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.text = string.Empty;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private static Image CreateImage(string name, Transform parent, Color color)
        {
            RectTransform rect = CreateUIObject(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = GetWhiteSprite();
            image.color = color;
            return image;
        }

        private static RawImage CreateRawImage(string name, Transform parent)
        {
            RectTransform rect = CreateUIObject(name, parent);
            RawImage rawImage = rect.gameObject.AddComponent<RawImage>();
            rawImage.color = Color.white;
            rawImage.raycastTarget = true;
            return rawImage;
        }

        private static Button CreateButton(string name, Transform parent, string label, Color color)
        {
            RectTransform rect = CreateUIObject(name, parent);
            Image background = rect.gameObject.AddComponent<Image>();
            background.sprite = GetWhiteSprite();
            background.color = color;

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = background;

            Text labelText = CreateText("Label", rect, Color.white, 24, TextAnchor.MiddleCenter);
            SetAnchors(labelText.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            labelText.text = label;

            return button;
        }

        private static Font GetDefaultFont()
        {
            // 中文字体统一入口：Resources/Fonts/PreviewChinese → 系统 CJK 字体 → Unity 内置字体
            return UIFontResolver.Resolve();
        }

        private static Sprite GetWhiteSprite()
        {
            if (_whiteSprite != null)
            {
                return _whiteSprite;
            }

            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.hideFlags = HideFlags.HideAndDontSave;

            _whiteSprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            _whiteSprite.name = "MvpWhiteSprite";
            _whiteSprite.hideFlags = HideFlags.HideAndDontSave;
            return _whiteSprite;
        }

        #endregion

        #region 材质与工具

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folderPath);
            if (string.IsNullOrEmpty(parent))
            {
                return;
            }

            parent = parent.Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, Path.GetFileName(folderPath));
        }

        private static Material GetOrCreateLitMaterial(string assetName, Color color)
        {
            string path = MaterialFolder + "/" + assetName + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

            if (material == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    shader = Shader.Find("Standard");
                }

                if (shader == null)
                {
                    shader = Shader.Find("Unlit/Color");
                }

                if (shader == null)
                {
                    Debug.LogError("[MvpSceneBuilder] 找不到可用的 Shader，无法创建材质 " + assetName);
                    return null;
                }

                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.name = assetName;
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", color);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material GetOrCreateWeaponMaterial()
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(WeaponMaterialPath);
            if (material == null)
            {
                Shader shader = Shader.Find(WeaponShaderName);
                if (shader == null)
                {
                    Debug.LogError("[MvpSceneBuilder] 找不到 Shader " + WeaponShaderName + "，武器将没有材质。");
                    return null;
                }

                material = new Material(shader);
                AssetDatabase.CreateAsset(material, WeaponMaterialPath);
            }

            material.name = "MVP_WeaponVoxel";
            EditorUtility.SetDirty(material);
            return material;
        }

        private static void ApplyMaterial(GameObject target, Material material)
        {
            if (target == null || material == null)
            {
                return;
            }

            MeshRenderer renderer = target.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
            }
        }

        private static Color ParseHexColor(string hex)
        {
            if (string.IsNullOrEmpty(hex))
            {
                return Color.white;
            }

            string value = hex.StartsWith("#") ? hex.Substring(1) : hex;
            if (value.Length != 6)
            {
                return Color.white;
            }

            try
            {
                byte r = Convert.ToByte(value.Substring(0, 2), 16);
                byte g = Convert.ToByte(value.Substring(2, 2), 16);
                byte b = Convert.ToByte(value.Substring(4, 2), 16);

                Color color = new Color(r / 255f, g / 255f, b / 255f, 1f);
                if (PlayerSettings.colorSpace == ColorSpace.Linear)
                {
                    color = new Color(SRGBToLinear(color.r), SRGBToLinear(color.g), SRGBToLinear(color.b), 1f);
                }

                return color;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MvpSceneBuilder] 颜色解析失败: " + hex + " (" + e.Message + ")");
                return Color.white;
            }
        }

        private static float SRGBToLinear(float value)
        {
            if (value <= 0.04045f)
            {
                return value / 12.92f;
            }

            return Mathf.Pow((value + 0.055f) / 1.055f, 2.4f);
        }

        private static string GetLocalizedText(string key)
        {
            LocalizationTable table = LoadLocalization();
            if (table == null || table.strings == null)
            {
                return string.Empty;
            }

            for (int i = 0; i < table.strings.Length; i++)
            {
                LocalizationEntry entry = table.strings[i];
                if (entry != null && entry.key == key)
                {
                    return entry.zhHans;
                }
            }

            Debug.LogWarning("[MvpSceneBuilder] Localization.json 里找不到 key: " + key);
            return string.Empty;
        }

        private static LocalizationTable LoadLocalization()
        {
            if (_localizationLoaded)
            {
                return _localization;
            }

            _localizationLoaded = true;

            try
            {
                string path = Path.Combine(Application.dataPath, "StreamingAssets/Configs/Localization.json");
                if (File.Exists(path))
                {
                    _localization = JsonUtility.FromJson<LocalizationTable>(File.ReadAllText(path));
                }
                else
                {
                    Debug.LogWarning("[MvpSceneBuilder] 找不到 Localization.json: " + path);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[MvpSceneBuilder] 读取 Localization.json 失败: " + e.Message);
            }

            return _localization;
        }

        #endregion
    }
}
