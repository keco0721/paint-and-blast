using UnityEngine;

namespace PaintBlast.UI
{
    /// <summary>
    /// UI 色板、字体、Sprite 工厂。
    /// 所有 Panel 共享的视觉常量集中在这里，避免 magic number 散落。
    /// 所有颜色严格对齐 Assets/StreamingAssets/Configs/ArtPalette.json
    /// </summary>
    public static class UiStyleKit
    {
        // —— 核心色板（ArtPalette.json 提取）——
        public static readonly Color32 InkBlack      = new Color32(0x1A, 0x1A, 0x1A, 0xFF); // #1A1A1A 墨黑
        public static readonly Color32 InkSoft       = new Color32(0x4A, 0x4A, 0x4E, 0xFF); // #4A4A4E 炭灰
        public static readonly Color32 PaperWarm     = new Color32(0xF7, 0xF4, 0xEC, 0xFF); // #F7F4EC 暖纸白
        public static readonly Color32 PaperShade    = new Color32(0xE8, 0xE3, 0xD6, 0xFF); // #E8E3D6 纸阴影
        public static readonly Color32 PaperPure      = new Color32(0xFF, 0xFF, 0xFF, 0xFF); // #FFFFFF 纯白

        // —— 6 种颜料主色（与 PaintsConfig / ArtPalette.paints 完全一致）——
        public static readonly Color32 Crimson       = new Color32(0xFF, 0x3B, 0x30, 0xFF); // #FF3B30 朱红·爆裂
        public static readonly Color32 Cobalt        = new Color32(0x00, 0x7A, 0xFF, 0xFF); // #007AFF 钴蓝·滑冰
        public static readonly Color32 Lemon         = new Color32(0xFF, 0xCC, 0x00, 0xFF); // #FFCC00 明黄·弹跳
        public static readonly Color32 AcidGreen     = new Color32(0x34, 0xC7, 0x59, 0xFF); // #34C759 翠绿·腐蚀
        public static readonly Color32 Charcoal      = new Color32(0x2C, 0x2C, 0x2E, 0xFF); // #2C2C2E 炭黑·重击
        public static readonly Color32 EraserWhite   = new Color32(0xF2, 0xF2, 0xF7, 0xFF); // #F2F2F7 纯白·橡皮擦

        // 6 种颜料在 UI 上的显示色数组（索引 0 留空占位，1~6 对应 Paint.Id）
        public static readonly Color32[] PaintColors =
        {
            new Color32(0, 0, 0, 0),                   // 0 擦除（占位）
            Crimson,                                   // 1 朱红
            Cobalt,                                    // 2 钴蓝
            Lemon,                                     // 3 明黄
            AcidGreen,                                 // 4 翠绿
            Charcoal,                                  // 5 炭黑
            EraserWhite,                               // 6 白色
        };

        // —— 背景/装饰色 ——
        public static readonly Color32 CoverBg        = new Color32(0x12, 0x14, 0x1E, 0xEB); // 半透明深蓝
        public static readonly Color32 CoverTitleRed  = new Color32(0xE8, 0x40, 0x40, 0xFF);

        // —— HUD 规范常量 ——
        public const float OutlineWidthPx  = 3f;        // 单层粗墨边统一 3px
        public const float ShadowOffsetX   = 5f;        // 硬投影右下偏移 X
        public const float ShadowOffsetY   = -5f;       // 硬投影右下偏移 Y
        public const float StickerRotation = -2f;       // 外框贴纸极轻微倾斜（°）

        // —— 字体 ——
        public static Font GetChineseFont()
        {
            var font = Resources.Load<Font>("Fonts/PreviewChinese");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font;
        }
    }
}
