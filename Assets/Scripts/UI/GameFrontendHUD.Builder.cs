using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using PaintBlast.Config;
using PaintBlast.Core;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

namespace PaintBlast.UI
{
    public partial class GameFrontendHUD
    {
        // 所有 UI 构建工具 + 程序化 Sprite 工厂集中在这里，主文件保持精简（< 400 行）

        private static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

        #region Canvas / EventSystem 基础设施

        private CanvasScaler _canvasScaler;

        private void BuildCanvas()
        {
            GameObject canvasGo = new GameObject("FrontendCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(transform, false);
            _canvas = canvasGo.AddComponent<UnityEngine.Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 100;
            _canvasScaler = canvasGo.AddComponent<CanvasScaler>();
            _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _canvasScaler.referenceResolution = new Vector2(1280f, 720f);
            // ★ 默认 0.5f —— 每帧在 Update 里根据宽高比动态调整（窄屏按宽、宽屏按高）
            _canvasScaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
        }

        /// <summary>★ 每帧调用：根据屏幕宽高比动态切 matchWidthOrHeight，彻底根治窄窗口四角 HUD 裁切</summary>
        public void UpdateCanvasScalerFit()
        {
            if (_canvasScaler == null) return;
            // 1280/720 = 1.778 基准；宽高比 < 基准（窄屏）按宽适配，>=（宽屏）按高适配
            float ratio = Screen.width / Mathf.Max(1f, Screen.height);
            _canvasScaler.matchWidthOrHeight = ratio < (16f / 9f) ? 0f : 1f;
        }

        private void EnsureEventSystem()
        {
            EventSystem[] systems = FindObjectsOfType<EventSystem>();
            for (int i = 0; i < systems.Length; i++)
            {
                if (systems[i] == null) continue;
                if (systems[i] != systems[0]) { systems[i].gameObject.SetActive(false); continue; }
                if (systems[i].GetComponent<UnityEngine.EventSystems.BaseInputModule>() == null)
                    systems[i].gameObject.AddComponent<StandaloneInputModule>();
                return;
            }
            GameObject es = new GameObject("EventSystem");
            es.transform.SetParent(transform, false);
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        #endregion

        #region UI 构建原子工具

        private static RectTransform CreateRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            RectTransform rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.localScale = Vector3.one;
            return rect;
        }

        private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin; rect.anchorMax = anchorMax; rect.pivot = pivot;
            rect.anchoredPosition = position; rect.sizeDelta = size;
        }

        private Image CreateImage(string name, Transform parent, Sprite sprite, Color color, bool sliced)
        {
            RectTransform rect = CreateRect(name, parent);
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite; image.color = color;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;
            return image;
        }

        private Text CreateText(string name, Transform parent, string content, int size, Color color, TextAnchor alignment)
        {
            RectTransform rect = CreateRect(name, parent);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font; text.text = content; text.fontSize = size; text.fontStyle = FontStyle.Bold;
            text.color = color; text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        private Button CreateButton(string name, Transform parent, string label, Color background, Color labelColor, float width, float height, int fontSize)
        {
            RectTransform rect = CreateRect(name, parent);
            SetRect(rect, Center, Center, Center, Vector2.zero, new Vector2(width, height));
            Image image = rect.gameObject.AddComponent<Image>();
            image.sprite = _roundedSprite; image.type = Image.Type.Sliced; image.color = background; image.raycastTarget = true;
            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(PaintBlast.Audio.SimpleAudioBootstrap.PlayButtonClick);
            Text text = CreateText("Label", rect, label, fontSize, labelColor, TextAnchor.MiddleCenter);
            SetRect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            return button;
        }

        private static void AddThickOutline(GameObject target, Color32 color, float distance, bool soft = false)
        {
            if (distance <= 0f) return;
            Outline o = target.AddComponent<Outline>();
            Color c = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);
            if (soft) c.a = 0.7f;
            o.effectColor = c;
            o.effectDistance = new Vector2(distance, distance);
        }

        private void CreateFrame(RectTransform parent, Color color, float thickness)
        {
            Image top = CreateImage("FrameTop", parent, _solidSprite, color, false);
            SetRect(top.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -thickness * 0.5f), new Vector2(0f, thickness));
            Image bottom = CreateImage("FrameBottom", parent, _solidSprite, color, false);
            SetRect(bottom.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, thickness * 0.5f), new Vector2(0f, thickness));
            Image left = CreateImage("FrameLeft", parent, _solidSprite, color, false);
            SetRect(left.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(thickness * 0.5f, 0f), new Vector2(thickness, 0f));
            Image right = CreateImage("FrameRight", parent, _solidSprite, color, false);
            SetRect(right.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-thickness * 0.5f, 0f), new Vector2(thickness, 0f));
        }

        private static Color32[] GetPaintColors()
        {
            Color32[] colors = new Color32[6];
            PaintsConfig config = PaintsConfig.Instance;
            for (int i = 0; i < 6; i++)
            {
                Color32 color = UiStyleKit.PaintColors[i + 1];
                if (config != null)
                {
                    Color32 fromConfig = config.GetColor32ById((byte)(i + 1));
                    if (fromConfig.a > 0) color = fromConfig;
                }
                colors[i] = color;
            }
            return colors;
        }

        #endregion

        #region 程序化 Sprite 工厂（OnDestroy 统一释放）

        private static Sprite CreateSolidSprite()
        {
            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(pixels); texture.Apply(); texture.hideFlags = HideFlags.DontSave;
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Sprite CreateRoundedSprite(int size, int radius, float border)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float dy = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float dist = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f));
                    float alpha = Mathf.Clamp01(radius - dist);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels); texture.Apply(); texture.hideFlags = HideFlags.DontSave;
            Vector4 borders = new Vector4(border, border, border, border);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, borders);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Sprite CreateTriangleSprite()
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float rowY = y + 0.5f;
                float halfWidthAtRow = (size - rowY) * 0.5f;
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - half);
                    byte alpha = dx <= halfWidthAtRow ? (byte)255 : (byte)0;
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels); texture.Apply(); texture.hideFlags = HideFlags.DontSave;
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Sprite CreateDiagonalLabelSprite()
        {
            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            const int cut = 16;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    byte alpha = 255;
                    if (x + y > size * 2 - cut * 2 && x >= size - cut && y >= size - cut) alpha = 0;
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels); texture.Apply(); texture.hideFlags = HideFlags.DontSave;
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Sprite CreateStarBurstSprite(int size, int branches)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float innerR = half * 0.38f;
            float outerR = half * 0.92f;
            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float angle = Mathf.Atan2(dy, dx);
                    float armPhase = Mathf.Cos(branches * angle);
                    float armWidth = Mathf.Clamp01(armPhase);
                    float effectiveR = Mathf.Lerp(innerR, outerR, armWidth);
                    byte alpha = dist <= effectiveR ? (byte)255 : (byte)0;
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels); texture.Apply(); texture.hideFlags = HideFlags.DontSave;
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        private static Sprite CreateSplashBlobSprite(int size)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color32[] pixels = new Color32[size * size];
            float half = size * 0.5f;
            float baseR = half * 0.45f;
            System.Random rng = new System.Random(1234);
            for (int y = 0; y < size; y++)
            {
                float dy = y + 0.5f - half;
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float noise = Mathf.Sin(dist * 0.6f + dx * 0.1f) * 0.12f + Mathf.Cos(dy * 0.18f - dx * 0.05f) * 0.08f;
                    float extra = 0f;
                    float angle = Mathf.Atan2(dy, dx);
                    for (int b = 0; b < 4; b++)
                    {
                        float ba = b * Mathf.PI / 2f + 0.3f;
                        float bx = Mathf.Cos(ba) * half * 0.7f;
                        float by = Mathf.Sin(ba) * half * 0.7f;
                        float bd = Mathf.Sqrt((dx - bx) * (dx - bx) + (dy - by) * (dy - by));
                        extra = Mathf.Max(extra, Mathf.Clamp01(0.3f - bd / (half * 0.35f)));
                    }
                    float effectiveR = baseR * (1f + noise) + extra * half * 0.4f;
                    byte alpha = dist <= effectiveR ? (byte)255 : (byte)0;
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
            texture.SetPixels32(pixels); texture.Apply(); texture.hideFlags = HideFlags.DontSave;
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            sprite.hideFlags = HideFlags.DontSave;
            return sprite;
        }

        #endregion

        #region HUD 专属小构建工具（从 CombatHUD 抽出）

        private RectTransform CreateMiniCapsule(RectTransform hud, string label, Vector2 anchoredPos, Vector2 size)
        {
            return CreateMiniCapsuleAt(hud, label, new Vector2(0f, 1f), new Vector2(0f, 1f), anchoredPos, size, label.Contains("Tab") ? -2f : 2f);
        }

        /// <summary>支持自定义 anchor/pivot 的 MiniCapsule（左上 / 右上 / 中心皆可）。</summary>
        private RectTransform CreateMiniCapsuleAt(RectTransform hud, string label, Vector2 anchorMin, Vector2 anchorMax,
                                                   Vector2 anchoredPos, Vector2 size, float rotZ)
        {
            RectTransform capsule = CreateRect("MiniCap_" + label, hud);
            SetRect(capsule, anchorMin, anchorMax, anchorMin, anchoredPos, size);
            capsule.localRotation = Quaternion.Euler(0f, 0f, rotZ);

            Image bg = CreateImage("MC_Bg", capsule, _roundedSprite, new Color(UiStyleKit.InkBlack.r / 255f, UiStyleKit.InkBlack.g / 255f, UiStyleKit.InkBlack.b / 255f, 0.75f), true);
            SetRect(bg.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);
            AddThickOutline(bg.gameObject, UiStyleKit.InkBlack, 2f);

            Text t = CreateText("MC_Text", capsule, label, 14, UiStyleKit.PaperWarm, TextAnchor.MiddleCenter);
            SetRect(t.rectTransform, Vector2.zero, Vector2.one, Center, Vector2.zero, Vector2.zero);

            return capsule;
        }

        private Image CreateFlashCorner(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, float w, float h)
        {
            Image img = CreateImage(name, parent, _roundedSprite,
                new Color(UiStyleKit.Crimson.r / 255f, UiStyleKit.Crimson.g / 255f, UiStyleKit.Crimson.b / 255f, 0.55f), true);
            img.rectTransform.anchorMin = anchorMin;
            img.rectTransform.anchorMax = anchorMax;
            img.rectTransform.pivot = anchorMin;
            img.rectTransform.anchoredPosition = Vector2.zero;
            img.rectTransform.sizeDelta = new Vector2(w, h);
            return img;
        }

        private static void SetupHitCross(RectTransform rect, float length, float thickness, float rotZ)
        {
            rect.anchorMin = Center;
            rect.anchorMax = Center;
            rect.pivot = Center;
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(length, thickness);
            rect.localRotation = Quaternion.Euler(0f, 0f, rotZ);
        }

        private RectTransform CreateDash(RectTransform parent, string name, Vector2 position, Vector2 size, Color32 color)
        {
            Image image = CreateImage(name, parent, _solidSprite, new Color(color.r / 255f, color.g / 255f, color.b / 255f, 1f), false);
            SetRect(image.rectTransform, Center, Center, Center, position, size);
            return image.rectTransform;
        }

        #endregion

#if UNITY_EDITOR
        [MenuItem("PaintBlast/Add Frontend UI")]
        public static void AddFrontendUI()
        {
            GameObject existing = GameObject.Find("Frontend_UI_Root");
            if (existing != null) { Debug.LogWarning("[GameFrontendHUD] 场景中已存在 Frontend_UI_Root。"); Selection.activeGameObject = existing; return; }
            GameObject root = new GameObject("Frontend_UI_Root");
            Undo.RegisterCreatedObjectUndo(root, "Add Frontend UI");
            root.AddComponent<GameFrontendHUD>();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Selection.activeGameObject = root;
        }
#endif
    }
}
