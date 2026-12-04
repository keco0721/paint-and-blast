using UnityEngine;
using UnityEngine.UI;

namespace PaintBlast.Core
{
    /// <summary>
    /// UI 字体解析器（WebGL 中文字体阻塞级修复）。
    ///
    /// 背景：
    /// WebGL 里拿不到操作系统字体，<c>Font.CreateDynamicFontFromOSFont</c> 返回 null，
    /// 而 Unity 内置的 LegacyRuntime.ttf / Arial.ttf <b>没有 CJK 字形</b>，
    /// 于是所有中文 Text 全变成空白（只剩英文与数字）。
    ///
    /// 解析顺序：
    /// 1. <c>Resources.Load&lt;Font&gt;("Fonts/PreviewChinese")</c> —— 工程内嵌的中文字体（WebGL 唯一可靠来源）；
    /// 2. Inspector 上手拖的 <c>_previewFont</c> 兜底；
    /// 3. 非 WebGL 平台再尝试系统 CJK 字体（编辑器里好看，WebGL 里必然失败）；
    /// 4. 最后退回 LegacyRuntime.ttf / Arial.ttf（保证不崩，中文可能显示为空白）。
    ///
    /// 内嵌字体的导入由 Editor 工具 <c>ChineseFontImporter</c> 负责（菜单：PaintBlast → 导入中文预览字体）。
    /// </summary>
    public static class UIFontResolver
    {
        /// <summary>Resources 里的中文字体路径（不含扩展名）。</summary>
        public const string PreviewFontResourcePath = "Fonts/PreviewChinese";

        /// <summary>系统 CJK 字体候选名（仅桌面 / 编辑器有效）。</summary>
        private static readonly string[] SystemCjkFontNames =
        {
            "Microsoft YaHei",
            "SimHei",
            "PingFang SC",
            "Heiti SC",
            "Noto Sans CJK SC",
            "Source Han Sans SC",
            "WenQuanYi Micro Hei"
        };

        /// <summary>
        /// 解析出可用于显示中文的字体。<paramref name="serializedFallback"/> 为 Inspector 上手拖的兜底字体。
        /// </summary>
        public static Font Resolve(Font serializedFallback = null)
        {
            // 1) 工程内嵌中文字体（WebGL 唯一可靠来源）
            Font font = Resources.Load<Font>(PreviewFontResourcePath);
            if (font != null)
            {
                return font;
            }

            // 2) Inspector 手拖兜底
            if (serializedFallback != null)
            {
                return serializedFallback;
            }

            // 3) 系统 CJK 字体（WebGL 必然拿不到，跳过以免每帧踩坑）
#if UNITY_WEBGL && !UNITY_EDITOR
#else
            font = CreateSystemCjkFont();
            if (font != null)
            {
                return font;
            }
#endif

            // 4) Unity 内置字体
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }

            return font;
        }

        /// <summary>把解析出的字体套到某个 Text 上（null 安全）。</summary>
        public static void ApplyTo(Text target, Font font)
        {
            if (target == null || font == null)
            {
                return;
            }

            target.font = font;
        }

        /// <summary>系统 CJK 字体创建（失败返回 null，不抛异常）。</summary>
        private static Font CreateSystemCjkFont()
        {
            try
            {
                return Font.CreateDynamicFontFromOSFont(SystemCjkFontNames, 64);
            }
            catch (System.Exception)
            {
                return null;
            }
        }
    }
}
