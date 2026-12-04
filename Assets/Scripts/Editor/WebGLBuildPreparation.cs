using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PaintBlast.Editor
{
    /// <summary>
    /// WebGL 打包前的准备工作（自动执行，也提供手动菜单）。
    ///
    /// 解决三件事：
    /// 1. <b>配置文件</b>：StreamingAssets 在 WebGL 下是 http 地址，File.IO 读不到。
    ///    把 Assets/StreamingAssets/Configs/*.json 同步一份到 Assets/Resources/Configs/*.json，
    ///    运行时用 Resources.Load&lt;TextAsset&gt;("Configs/xxx") 读取（StreamingAssets 仍是唯一真值源）。
    /// 2. <b>Shader 裁剪</b>：只被 Shader.Find 引用、未被静态引用的 Shader 在 WebGL 会被裁掉，
    ///    导致 Shader.Find 返回 null → new Material(null) 抛 ArgumentNullException。
    ///    把关键 Shader 加进 Graphics Settings 的 Always Included Shaders。
    /// 3. <b>运行时材质</b>：在 Assets/Resources/Materials/ 生成 RuntimeLit / RuntimeUnlit 材质，
    ///    运行时优先克隆它们（Resources 里的材质会带着 Shader 一起进包，天然免疫裁剪）。
    ///
    /// 菜单：PaintBlast → WebGL 打包准备
    /// </summary>
    public static class WebGLBuildPreparation
    {
        private const string StreamingConfigFolder = "Assets/StreamingAssets/Configs";
        private const string ResourcesConfigFolder = "Assets/Resources/Configs";
        private const string ResourcesMaterialFolder = "Assets/Resources/Materials";

        private const string LitMaterialPath = ResourcesMaterialFolder + "/RuntimeLit.mat";
        private const string UnlitMaterialPath = ResourcesMaterialFolder + "/RuntimeUnlit.mat";

        /// <summary>
        /// 必须进包的 Shader（名字 → 资源路径）。
        /// 注意：URP/Lit 与 URP/Unlit 已由 Resources/Materials/RuntimeLit.mat / RuntimeUnlit.mat
        /// 通过静态材质引用天然免疫裁剪，加进 AlwaysIncluded 会强制编译 29 万+ 变体导致 WebGL 打包卡死。
        /// </summary>
        private static readonly string[] AlwaysIncludedShaderNames =
        {
            "Sprites/Default",
            "UI/Default",
            "PaintBlast/URP_VoxelVertexColor"
        };

        [MenuItem("PaintBlast/WebGL 打包准备")]
        public static void Prepare()
        {
            SyncConfigsToResources();
            EnsureRuntimeMaterials();
            EnsureAlwaysIncludedShaders();
            ReportFontStatus();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[WebGLBuildPreparation] 打包准备完成：配置已同步到 Resources、运行时材质已生成、关键 Shader 已加入 Always Included。");
        }

        /// <summary>打包前自动执行，保证 Resources 里的配置副本与 StreamingAssets 一致。</summary>
        public sealed class BuildHook : IPreprocessBuildWithReport
        {
            public int callbackOrder
            {
                get { return 0; }
            }

            public void OnPreprocessBuild(BuildReport report)
            {
                Prepare();
            }
        }

        #region 配置同步

        /// <summary>把 StreamingAssets/Configs/*.json 同步到 Resources/Configs/*.json。</summary>
        public static void SyncConfigsToResources()
        {
            if (!Directory.Exists(StreamingConfigFolder))
            {
                Debug.LogWarning("[WebGLBuildPreparation] 找不到目录：" + StreamingConfigFolder);
                return;
            }

            EnsureFolder("Assets/Resources");
            EnsureFolder(ResourcesConfigFolder);

            string[] files = Directory.GetFiles(StreamingConfigFolder, "*.json");
            for (int i = 0; i < files.Length; i++)
            {
                string fileName = Path.GetFileName(files[i]);
                string target = ResourcesConfigFolder + "/" + fileName;

                if (File.Exists(target) && File.ReadAllText(target) == File.ReadAllText(files[i]))
                {
                    continue;
                }

                File.Copy(files[i], target, true);
                AssetDatabase.ImportAsset(target, ImportAssetOptions.ForceUpdate);
            }

            Debug.Log("[WebGLBuildPreparation] 已同步 " + files.Length + " 个配置文件到 " + ResourcesConfigFolder);
        }

        #endregion

        #region 运行时材质

        /// <summary>生成 Resources/Materials/RuntimeLit.mat 与 RuntimeUnlit.mat。</summary>
        public static void EnsureRuntimeMaterials()
        {
            EnsureFolder("Assets/Resources");
            EnsureFolder(ResourcesMaterialFolder);

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                CreateMaterialIfMissing(LitMaterialPath, lit, "RuntimeLit");
            }
            else
            {
                Debug.LogWarning("[WebGLBuildPreparation] 找不到 URP/Lit，跳过 RuntimeLit 材质生成。");
            }

            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit != null)
            {
                CreateMaterialIfMissing(UnlitMaterialPath, unlit, "RuntimeUnlit");
            }
            else
            {
                Debug.LogWarning("[WebGLBuildPreparation] 找不到 URP/Unlit，跳过 RuntimeUnlit 材质生成。");
            }
        }

        private static void CreateMaterialIfMissing(string path, Shader shader, string materialName)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.name = materialName;
            EditorUtility.SetDirty(material);
        }

        #endregion

        #region Always Included Shaders

        /// <summary>把关键 Shader 写进 Graphics Settings 的 Always Included Shaders，避免 WebGL 裁剪。</summary>
        public static void EnsureAlwaysIncludedShaders()
        {
            Object[] settingsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (settingsAssets == null || settingsAssets.Length == 0)
            {
                Debug.LogWarning("[WebGLBuildPreparation] 读取 GraphicsSettings.asset 失败。");
                return;
            }

            SerializedObject graphicsSettings = new SerializedObject(settingsAssets[0]);
            SerializedProperty includedShaders = graphicsSettings.FindProperty("m_AlwaysIncludedShaders");
            if (includedShaders == null)
            {
                Debug.LogWarning("[WebGLBuildPreparation] 找不到 m_AlwaysIncludedShaders 属性。");
                return;
            }

            bool changed = false;
            for (int i = 0; i < AlwaysIncludedShaderNames.Length; i++)
            {
                Shader shader = Shader.Find(AlwaysIncludedShaderNames[i]);
                if (shader == null)
                {
                    continue;
                }

                if (ContainsShader(includedShaders, shader))
                {
                    continue;
                }

                int index = includedShaders.arraySize;
                includedShaders.InsertArrayElementAtIndex(index);
                includedShaders.GetArrayElementAtIndex(index).objectReferenceValue = shader;
                changed = true;
            }

            if (changed)
            {
                graphicsSettings.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();
                Debug.Log("[WebGLBuildPreparation] 已把关键 Shader 加入 Always Included Shaders（防止 WebGL 裁剪）。");
            }
        }

        private static bool ContainsShader(SerializedProperty arrayProperty, Shader shader)
        {
            for (int i = 0; i < arrayProperty.arraySize; i++)
            {
                Object current = arrayProperty.GetArrayElementAtIndex(i).objectReferenceValue;
                if (current == shader)
                {
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region 字体状态

        private static void ReportFontStatus()
        {
            string fontPath = "Assets/Resources/Fonts/PreviewChinese.ttf";
            Font font = AssetDatabase.LoadAssetAtPath<Font>(fontPath);
            if (font == null)
            {
                Debug.LogWarning("[WebGLBuildPreparation] 未找到中文字体 " + fontPath
                                 + "，WebGL 里的中文会显示为空白。\n"
                                 + "请执行菜单：PaintBlast → 导入中文预览字体（自动挑选）。");
                return;
            }

            Debug.Log("[WebGLBuildPreparation] 中文字体就绪：" + fontPath);
        }

        #endregion

        #region 目录工具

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

        #endregion
    }
}
