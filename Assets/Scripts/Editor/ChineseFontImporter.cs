using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PaintBlast.Editor
{
    /// <summary>
    /// 中文预览字体导入工具（WebGL 阻塞级修复的落地步骤）。
    ///
    /// 背景：
    /// WebGL 拿不到操作系统字体，Unity 内置的 LegacyRuntime.ttf / Arial.ttf 没有 CJK 字形，
    /// 所有中文 Text 会变成空白。唯一可靠解法是把一份含中文字形的 TTF/OTF 内嵌进工程，
    /// 放在 <c>Assets/Resources/Fonts/PreviewChinese.ttf</c>，
    /// 运行时由 <c>UIFontResolver</c> 用 <c>Resources.Load&lt;Font&gt;("Fonts/PreviewChinese")</c> 读取。
    ///
    /// 用法：Unity 菜单 → PaintBlast → 导入中文预览字体（自动挑选系统里可用的中文字体）
    ///      Unity 菜单 → PaintBlast → 手动选择中文字体文件
    /// </summary>
    public static class ChineseFontImporter
    {
        private const string ResourcesFontFolder = "Assets/Resources/Fonts";
        private const string TargetAssetPath = ResourcesFontFolder + "/PreviewChinese.ttf";

        /// <summary>系统里常见、且包含中文字形的字体（按优先级排列）。</summary>
        private static readonly string[] PreferredFontFiles =
        {
            "Noto Sans SC.ttf",      // Noto Sans SC（SIL OFL，可自由分发）
            "NotoSansSC-VF.ttf",
            "simhei.ttf",            // 黑体
            "simkai.ttf",            // 楷体
            "simfang.ttf",           // 仿宋
            "STSONG.TTF",            // 华文宋体
            "Deng.ttf",              // 等线
            "NotoSansSC-Medium.otf",
            "SourceHanSansSC-Regular.otf",
            "NotoSansCJKsc-Regular.otf",
            "NotoSansSC-Regular.otf",
            "arialuni.ttf",          // Arial Unicode MS
            "simsun.ttc",            // 宋体（TTC，Unity 部分版本不支持）
            "msyh.ttc"               // 微软雅黑（TTC）
        };

        [MenuItem("PaintBlast/导入中文预览字体（自动挑选）")]
        public static void ImportAuto()
        {
            string source = FindSystemFont();
            if (string.IsNullOrEmpty(source))
            {
                Debug.LogWarning("[ChineseFontImporter] 没有在系统字体目录里找到可用的中文字体，"
                                 + "请改用菜单「PaintBlast / 手动选择中文字体文件」指定一个 .ttf / .otf。");
                return;
            }

            Import(source);
        }

        [MenuItem("PaintBlast/手动选择中文字体文件")]
        public static void ImportManual()
        {
            string path = EditorUtility.OpenFilePanel("选择中文 TTF / OTF 字体", string.Empty, "");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension != ".ttf" && extension != ".otf")
            {
                Debug.LogError("[ChineseFontImporter] 只支持 .ttf / .otf 字体文件，当前为：" + extension);
                return;
            }

            Import(path);
        }

        /// <summary>把指定字体文件复制进 Resources/Fonts/PreviewChinese.ttf 并刷新导入设置。</summary>
        public static void Import(string sourceFilePath)
        {
            if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                Debug.LogError("[ChineseFontImporter] 字体文件不存在：" + sourceFilePath);
                return;
            }

            EnsureFolder("Assets/Resources");
            EnsureFolder(ResourcesFontFolder);

            // 源文件与目标同名时无法直接覆盖，先删旧文件
            string sourceFull = Path.GetFullPath(sourceFilePath);
            string targetFull = Path.GetFullPath(TargetAssetPath);
            if (!string.Equals(sourceFull, targetFull, StringComparison.OrdinalIgnoreCase) && File.Exists(TargetAssetPath))
            {
                File.Delete(TargetAssetPath);
                AssetDatabase.Refresh();
            }

            File.Copy(sourceFilePath, TargetAssetPath, true);
            AssetDatabase.ImportAsset(TargetAssetPath, ImportAssetOptions.ForceUpdate);

            TrueTypeFontImporter importer = AssetImporter.GetAtPath(TargetAssetPath) as TrueTypeFontImporter;
            if (importer != null)
            {
                // 保留字体数据（WebGL 打包时字体要随包走），渲染模式默认就是 Dynamic
                importer.includeFontData = true;
                importer.SaveAndReimport();
            }

            AssetDatabase.Refresh();

            Font font = AssetDatabase.LoadAssetAtPath<Font>(TargetAssetPath);
            if (font == null)
            {
                Debug.LogError("[ChineseFontImporter] 字体导入失败（Unity 不支持该格式）：" + sourceFilePath
                               + "\n请改用 .ttf 或 .otf 格式。");
                return;
            }

            Debug.Log("[ChineseFontImporter] 中文预览字体已就绪：" + TargetAssetPath
                      + "\n运行时由 Resources.Load<Font>(\"Fonts/PreviewChinese\") 读取，WebGL 中文可正常显示。");
        }

        /// <summary>在系统字体目录里找一个可用的中文字体。</summary>
        private static string FindSystemFont()
        {
            string fontsDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (string.IsNullOrEmpty(fontsDirectory) || !Directory.Exists(fontsDirectory))
            {
                return null;
            }

            for (int i = 0; i < PreferredFontFiles.Length; i++)
            {
                string candidate = Path.Combine(fontsDirectory, PreferredFontFiles[i]);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            // 兜底：字体目录里任何体积较大的 .ttf 都可能含 CJK 字形
            string[] allFiles = Directory.GetFiles(fontsDirectory, "*.ttf");
            long best = 0;
            string bestPath = null;
            for (int i = 0; i < allFiles.Length; i++)
            {
                long size = new FileInfo(allFiles[i]).Length;
                if (size > best)
                {
                    best = size;
                    bestPath = allFiles[i];
                }
            }

            return bestPath;
        }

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
    }
}
