using UnityEngine;
using UnityEngine.Rendering;

namespace PaintBlast.Core
{
    /// <summary>
    /// 运行时材质 / Shader 安全工厂。
    ///
    /// 背景（WebGL 阻塞级）：
    /// WebGL 打包会裁剪「没有被静态引用」的 Shader，运行时 <c>Shader.Find</c> 可能返回 null，
    /// 而 <c>new Material(null)</c> 会抛 ArgumentNullException（Parameter name: shader），
    /// 直接中断 Awake / Start 的初始化 —— 表现为 3D 场景、武器、Bot 全部不显示。
    ///
    /// 本类统一收敛「运行时造材质」这件事，规则：
    /// 1. 优先 Resources.Load&lt;Material&gt; 克隆现成材质（Resources 里的材质会带着 Shader 一起进包，
    ///    顺带解决 WebGL 裁剪问题）；
    /// 2. 必须 Shader.Find 时按兜底链找：Universal Render Pipeline/Lit → Universal Render Pipeline/Unlit → Sprites/Default；
    /// 3. 仍然找不到就返回 null —— <b>绝不</b> new Material(null)。
    ///
    /// 所有调用方都必须容忍返回 null（跳过上色，而不是崩溃）。
    /// </summary>
    public static class SafeMaterialFactory
    {
        #region 常量

        /// <summary>URP 主光照 Shader。</summary>
        public const string LitShaderName = "Universal Render Pipeline/Lit";

        /// <summary>URP 无光照 Shader。</summary>
        public const string UnlitShaderName = "Universal Render Pipeline/Unlit";

        /// <summary>最后兜底：内置精灵 Shader（永远存在，且不会在 WebGL 被裁剪）。</summary>
        public const string SpriteShaderName = "Sprites/Default";

        /// <summary>Resources 里的现成 Lit 材质路径（由 Editor 工具生成）。</summary>
        public const string LitMaterialResourcePath = "Materials/RuntimeLit";

        /// <summary>Resources 里的现成 Unlit 材质路径（由 Editor 工具生成）。</summary>
        public const string UnlitMaterialResourcePath = "Materials/RuntimeUnlit";

        #endregion

        #region Shader 查找

        /// <summary>
        /// 按顺序找 Shader，全都不存在才返回 null（绝不抛异常）。
        /// </summary>
        public static Shader FindShader(params string[] shaderNames)
        {
            if (shaderNames == null)
            {
                return null;
            }

            for (int i = 0; i < shaderNames.Length; i++)
            {
                string name = shaderNames[i];
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                Shader shader = Shader.Find(name);
                if (shader != null)
                {
                    return shader;
                }
            }

            return null;
        }

        #endregion

        #region 材质创建

        /// <summary>
        /// 克隆 Resources 里的现成材质；没有则返回 null（调用方决定是否继续走 Shader 兜底）。
        /// </summary>
        public static Material CloneResourceMaterial(string resourcePath)
        {
            if (string.IsNullOrEmpty(resourcePath))
            {
                return null;
            }

            Material source = Resources.Load<Material>(resourcePath);
            if (source == null)
            {
                return null;
            }

            Material clone = new Material(source);
            clone.hideFlags = HideFlags.DontSave;
            return clone;
        }

        /// <summary>造一个受光材质（地板 / 墙体 / 角色 / 刀 / 手雷等）。找不到 Shader 时返回 null。</summary>
        public static Material CreateLitMaterial(string materialName)
        {
            Material material = CloneResourceMaterial(LitMaterialResourcePath);
            if (material != null)
            {
                material.name = materialName;
                return material;
            }

            Shader shader = FindShader(LitShaderName, UnlitShaderName, SpriteShaderName);
            if (shader == null)
            {
                Debug.LogError("[SafeMaterialFactory] 找不到任何可用 Shader，无法创建材质：" + materialName);
                return null;
            }

            material = new Material(shader);
            material.name = materialName;
            material.hideFlags = HideFlags.DontSave;
            return material;
        }

        /// <summary>造一个无光照材质（弹丸拖尾 / 血条 / 粒子等）。找不到 Shader 时返回 null。</summary>
        public static Material CreateUnlitMaterial(string materialName)
        {
            Material material = CloneResourceMaterial(UnlitMaterialResourcePath);
            if (material != null)
            {
                material.name = materialName;
                return material;
            }

            Shader shader = FindShader(UnlitShaderName, LitShaderName, SpriteShaderName);
            if (shader == null)
            {
                Debug.LogError("[SafeMaterialFactory] 找不到任何可用 Shader，无法创建材质：" + materialName);
                return null;
            }

            material = new Material(shader);
            material.name = materialName;
            material.hideFlags = HideFlags.DontSave;
            return material;
        }

        /// <summary>造一个半透明无光照材质（贴花 / 冲击波 / 拖尾）。找不到 Shader 时返回 null。</summary>
        public static Material CreateTransparentMaterial(string materialName)
        {
            Material material = CreateUnlitMaterial(materialName);
            if (material == null)
            {
                return null;
            }

            ApplyTransparent(material);
            return material;
        }

        /// <summary>把材质切成「透明混合 + 不写深度 + 不剔除」的通用半透明配置。</summary>
        public static void ApplyTransparent(Material material)
        {
            if (material == null)
            {
                return;
            }

            if (material.HasProperty("_Surface"))
            {
                material.SetFloat("_Surface", 1f);
            }

            if (material.HasProperty("_Blend"))
            {
                material.SetFloat("_Blend", 0f);
            }

            if (material.HasProperty("_SrcBlend"))
            {
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            }

            if (material.HasProperty("_DstBlend"))
            {
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            }

            if (material.HasProperty("_ZWrite"))
            {
                material.SetFloat("_ZWrite", 0f);
            }

            if (material.HasProperty("_Cull"))
            {
                material.SetFloat("_Cull", (float)CullMode.Off);
            }

            // ★ 关键修复：URP Lit 材质需要显式启用透明 surface keyword 才能正确混合
            material.DisableKeyword("_SURFACE_TYPE_OPAQUE");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.EnableKeyword("_ALPHABLEND_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");

            material.renderQueue = (int)RenderQueue.Transparent;
        }

        #endregion

        #region 颜色

        /// <summary>把 Color32 写进材质的 _BaseColor / _Color（URP 与内置管线都兼容）。</summary>
        public static void ApplyColor(Material material, Color32 color)
        {
            if (material == null)
            {
                return;
            }

            Color linear = new Color(color.r / 255f, color.g / 255f, color.b / 255f, color.a / 255f);

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", linear);
            }

            if (material.HasProperty("_Color"))
            {
                material.SetColor("_Color", linear);
            }
        }

        #endregion
    }
}
