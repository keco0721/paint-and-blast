using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PaintBlast.Editor
{
    public static class ArtStudioTexturePainter
    {
        const string Dir = "Assets/Textures/Studio";
        const string FloorPath = Dir + "/Tex_SketchFloor.png";
        const string BoardPath = Dir + "/Tex_Blackboard.png";
        const string FacePath = Dir + "/Tex_DummyFace.png";

        [MenuItem("PaintBlast/Apply Studio Textures")]
        public static void ApplyStudioTextures()
        {
            Directory.CreateDirectory(Dir);
            SavePng(FloorPath, GenerateSketchFloor(512, 512));
            SavePng(BoardPath, GenerateBlackboard(512, 256));
            SavePng(FacePath, GenerateDummyFace(256, 256));
            AssetDatabase.Refresh();

            ConfigureImporter(FloorPath, TextureWrapMode.Repeat);
            ConfigureImporter(BoardPath, TextureWrapMode.Clamp);
            ConfigureImporter(FacePath, TextureWrapMode.Clamp);

            var floor = AssetDatabase.LoadAssetAtPath<Texture2D>(FloorPath);
            var board = AssetDatabase.LoadAssetAtPath<Texture2D>(BoardPath);
            var face = AssetDatabase.LoadAssetAtPath<Texture2D>(FacePath);

            var all = Object.FindObjectsOfType<Transform>(true);
            GameObject decor = null;
            foreach (var t in all)
                if (t.name == "ArtStudio_Decor") { decor = t.gameObject; break; }

            int count = 0;
            foreach (var t in all)
            {
                // 主地面匹配：ValarantArenaBuilder 叫 "Ground"，旧场景叫 "Floor"。
                // 但 Spawn_Red/Floor 和 Spawn_Blue/Floor 里的 Floor 子节点是 spawn 标记点，不是主地面 —— 排除掉。
                if ((t.name == "Ground" || t.name == "Floor") && !IsSpawnFloor(t))
                {
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        count += ApplyTexture(r, floor, new Vector2(16f, 16f));
                }
                else if (decor != null && t.IsChildOf(decor.transform) && t.name.Contains("Blackboard"))
                {
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                        count += ApplyTexture(r, board);
                }
                else if (t.name.StartsWith("Prop_Dummy_"))
                {
                    var head = FindHead(t);
                    foreach (var r in head.GetComponentsInChildren<Renderer>(true))
                        count += ApplyTexture(r, face);
                }
            }
            Debug.Log($"[ArtStudioTexturePainter] Textures generated, {count} renderer(s) updated.");
        }

        static Transform FindHead(Transform root)
        {
            foreach (var c in root.GetComponentsInChildren<Transform>(true))
                if (c.name.ToLower().Contains("head")) return c;
            return root.childCount > 0 ? root.GetChild(0) : root;
        }

        /// <summary>向上扫描父节点链，发现任何以 "Spawn_" 开头的节点就返回 true ——
        /// 这些是 ValorantArenaBuilder 的出生点标记子物体（Spawn_Red/Floor、Spawn_Blue/Floor），
        /// 不是主地面，应跳过贴花。</summary>
        static bool IsSpawnFloor(Transform t)
        {
            Transform cur = t.parent;
            while (cur != null)
            {
                if (cur.name.StartsWith("Spawn_")) return true;
                cur = cur.parent;
            }
            return false;
        }

        static int ApplyTexture(Renderer r, Texture2D tex, Vector2? scale = null)
        {
            if (r == null || tex == null) return 0;
            var mat = r.sharedMaterial;
            if (mat == null) return 0;
            bool changed = false;
            if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", tex); changed = true; }
            if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", tex); changed = true; }
            if (!changed) mat.mainTexture = tex;

            // 地板需要 16x 平铺才能在 40m 地面上清晰不糊；其他材质保持默认 (1,1)
            Vector2 tiling = scale ?? Vector2.one;
            if (mat.HasProperty("_BaseMap_ST")) mat.SetVector("_BaseMap_ST", new Vector4(tiling.x, tiling.y, 0f, 0f));
            mat.mainTextureScale = tiling;

            EditorUtility.SetDirty(mat);
            EditorUtility.SetDirty(r);
            var sc = r.gameObject.scene;
            if (sc.IsValid()) EditorSceneManager.MarkSceneDirty(sc);
            return 1;
        }

        static void SavePng(string path, Texture2D tex)
        {
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void ConfigureImporter(string path, TextureWrapMode wrap)
        {
            if (AssetImporter.GetAtPath(path) is TextureImporter ti)
            {
                ti.textureType = TextureImporterType.Default;
                ti.wrapMode = wrap;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.maxTextureSize = 2048;
                ti.sRGBTexture = true;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
        }

        // ---------- Textures ----------

        static Texture2D GenerateSketchFloor(int w, int h)
        {
            var px = new Color32[w * h];
            var paper = Hex("E3DCCB");
            var grid = Hex("D9D2C2");
            var rnd = new System.Random(1234);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = paper;
                if (x % 32 == 0 || y % 32 == 0) c = Color.Lerp(paper, grid, 0.9f);
                if (x % 128 == 0 || y % 128 == 0) c = Color.Lerp(c, grid, 0.5f);
                float n = (float)(rnd.NextDouble() - 0.5) * 0.035f;
                c.r += n; c.g += n; c.b += n;
                px[y * w + x] = c;
            }
            return ToTex(px, w, h);
        }

        static Texture2D GenerateBlackboard(int w, int h)
        {
            var px = new Color32[w * h];
            var bg = Hex("1F2A24");
            var rnd = new System.Random(77);
            for (int i = 0; i < px.Length; i++)
            {
                float n = (float)(rnd.NextDouble() - 0.5) * 0.05f;
                Color c = bg; c.r += n; c.g += n; c.b += n;
                px[i] = c;
            }

            var chalk = Hex("F4F1E6");
            for (int x = 16; x < w - 16; x++)
            for (int t = 0; t < 5; t++)
            {
                Chalk(px, w, h, x, 16 + t, chalk, 0.85f);
                Chalk(px, w, h, x, h - 17 - t, chalk, 0.85f);
            }
            for (int y = 16; y < h - 16; y++)
            for (int t = 0; t < 5; t++)
            {
                Chalk(px, w, h, 16 + t, y, chalk, 0.85f);
                Chalk(px, w, h, w - 17 - t, y, chalk, 0.85f);
            }

            DrawText(px, w, h, "PAINT & BLAST", 22, 112, 6, chalk, 0.92f);
            Wave(px, w, h, 60f, 452f, 96f, 5f, 4f, 4f, chalk, 0.75f);

            // 几何草图
            CircleOutline(px, w, h, 70f, 55f, 17f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 238f, 38f, 274f, 72f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 274f, 72f, 202f, 72f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 202f, 72f, 238f, 38f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 404f, 38f, 440f, 38f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 440f, 38f, 440f, 74f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 440f, 74f, 404f, 74f, 4f, chalk, 0.7f);
            ThickLine(px, w, h, 404f, 74f, 404f, 38f, 4f, chalk, 0.7f);

            return ToTex(px, w, h);
        }

        static Texture2D GenerateDummyFace(int w, int h)
        {
            var px = new Color32[w * h];
            var bg = Hex("FFE6D2");
            for (int i = 0; i < px.Length; i++) px[i] = bg;

            var ink = Hex("141414");
            var white = Color.white;

            // 眼睛
            FillCircle(px, w, h, 84f, 152f, 40f, white);
            FillCircle(px, w, h, 172f, 152f, 40f, white);
            CircleOutline(px, w, h, 84f, 152f, 44f, 8f, ink);
            CircleOutline(px, w, h, 172f, 152f, 44f, 8f, ink);

            FillCircle(px, w, h, 88f, 156f, 13f, ink);
            FillCircle(px, w, h, 176f, 156f, 13f, ink);
            FillCircle(px, w, h, 84f, 161f, 4f, white);
            FillCircle(px, w, h, 172f, 161f, 4f, white);

            // 眉毛（惊恐上扬）
            ThickLine(px, w, h, 40f, 202f, 100f, 222f, 7f, ink);
            ThickLine(px, w, h, 156f, 222f, 216f, 202f, 7f, ink);

            // 波浪嘴
            Wave(px, w, h, 88f, 168f, 82f, 9f, 2f, 6f, ink);

            // 汗滴
            FillCircle(px, w, h, 208f, 208f, 10f, ink);
            for (int i = 0; i <= 26; i++)
            {
                float t = i / 26f;
                float half = 10f * (1f - t);
                int yy = 218 + i;
                for (int x = Mathf.FloorToInt(208f - half); x <= Mathf.CeilToInt(208f + half); x++)
                    Blend(px, w, h, x, yy, ink, 1f);
            }
            FillCircle(px, w, h, 205f, 206f, 3f, white);

            return ToTex(px, w, h);
        }

        // ---------- Drawing helpers ----------

        static Texture2D ToTex(Color32[] px, int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.SetPixels32(px);
            t.Apply();
            return t;
        }

        static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }

        static void Blend(Color32[] px, int w, int h, int x, int y, Color c, float a)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            int i = y * w + x;
            Color bg = px[i];
            px[i] = Color.Lerp(bg, c, a);
        }

        static void Chalk(Color32[] px, int w, int h, int x, int y, Color c, float a)
        {
            Blend(px, w, h, x, y, c, a * (0.55f + 0.45f * Random.value));
        }

        static void FillCircle(Color32[] px, int w, int h, float cx, float cy, float r, Color c)
        {
            int x0 = Mathf.FloorToInt(cx - r), x1 = Mathf.CeilToInt(cx + r);
            int y0 = Mathf.FloorToInt(cy - r), y1 = Mathf.CeilToInt(cy + r);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - cx, dy = y - cy;
                if (dx * dx + dy * dy <= r * r) Blend(px, w, h, x, y, c, 1f);
            }
        }

        static void CircleOutline(Color32[] px, int w, int h, float cx, float cy, float r, float thick, Color c, float a = 1f)
        {
            float inner = r - thick * 0.5f, outer = r + thick * 0.5f;
            int x0 = Mathf.FloorToInt(cx - outer), x1 = Mathf.CeilToInt(cx + outer);
            int y0 = Mathf.FloorToInt(cy - outer), y1 = Mathf.CeilToInt(cy + outer);
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x - cx, dy = y - cy;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d >= inner && d <= outer) Blend(px, w, h, x, y, c, a);
            }
        }

        static void ThickLine(Color32[] px, int w, int h, float ax, float ay, float bx, float by, float thick, Color c, float a = 1f)
        {
            float half = thick * 0.5f;
            int x0 = Mathf.FloorToInt(Mathf.Min(ax, bx) - half), x1 = Mathf.CeilToInt(Mathf.Max(ax, bx) + half);
            int y0 = Mathf.FloorToInt(Mathf.Min(ay, by) - half), y1 = Mathf.CeilToInt(Mathf.Max(ay, by) + half);
            float dx = bx - ax, dy = by - ay;
            float len2 = dx * dx + dy * dy;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float t = len2 > 0f ? Mathf.Clamp01(((x - ax) * dx + (y - ay) * dy) / len2) : 0f;
                float nx = ax + dx * t, ny = ay + dy * t;
                float ddx = x - nx, ddy = y - ny;
                if (ddx * ddx + ddy * ddy <= half * half) Blend(px, w, h, x, y, c, a);
            }
        }

        static void Wave(Color32[] px, int w, int h, float x0, float x1, float y, float amp, float cycles, float thick, Color c, float a = 1f)
        {
            int steps = Mathf.Max(8, Mathf.RoundToInt(x1 - x0));
            float prevX = x0, prevY = y;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = Mathf.Lerp(x0, x1, t);
                float yy = y + Mathf.Sin(t * Mathf.PI * 2f * cycles) * amp;
                ThickLine(px, w, h, prevX, prevY, x, yy, thick, c, a);
                prevX = x; prevY = yy;
            }
        }

        static readonly Dictionary<char, string[]> Font5x7 = new Dictionary<char, string[]>
        {
            { 'P', new[] { "11111", "10001", "10001", "11111", "10000", "10000", "10000" } },
            { 'A', new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" } },
            { 'I', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "11111" } },
            { 'N', new[] { "10001", "11001", "10101", "10011", "10001", "10001", "10001" } },
            { 'T', new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" } },
            { '&', new[] { "01100", "10010", "10010", "01100", "10101", "10010", "01101" } },
            { 'B', new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" } },
            { 'L', new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" } },
            { 'S', new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" } },
        };

        static void DrawText(Color32[] px, int w, int h, string text, int x0, int y0, int scale, Color c, float a)
        {
            int cx = x0;
            foreach (char ch in text)
            {
                if (Font5x7.TryGetValue(ch, out var rows))
                {
                    for (int ry = 0; ry < 7; ry++)
                    for (int rx = 0; rx < 5; rx++)
                    {
                        if (rows[ry][rx] != '1') continue;
                        for (int sy = 0; sy < scale; sy++)
                        for (int sx = 0; sx < scale; sx++)
                            Chalk(px, w, h, cx + rx * scale + sx, y0 + (6 - ry) * scale + sy, c, a);
                    }
                }
                cx += 6 * scale;
            }
        }
    }
}
