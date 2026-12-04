using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PaintBlast.Editor
{
    /// <summary>
    /// 把工程切到 URP 渲染管线。
    ///
    /// 背景：武器用的是自定义 URP Shader（PaintBlast/URP_VoxelVertexColor），
    /// 它只有 UniversalForward Pass，工程若还停在 Built-in 管线，枪、地板、靶子会全部渲染不出来
    /// （Shader 不报错，只是没东西画）。
    ///
    /// 菜单：PaintBlast → Setup URP Render Pipeline
    /// </summary>
    public static class MvpRenderPipelineSetup
    {
        private const string SettingsFolder = "Assets/Settings";
        private const string RendererDataPath = SettingsFolder + "/MvpRendererData.asset";
        private const string PipelineAssetPath = SettingsFolder + "/MvpRPAsset.asset";

        [MenuItem("PaintBlast/Setup URP Render Pipeline")]
        public static void SetupRenderPipeline()
        {
            EnsureFolder(SettingsFolder);

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererDataPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(rendererData, RendererDataPath);
            }

            UniversalRenderPipelineAsset pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelineAssetPath);
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(pipeline, PipelineAssetPath);
            }

            GraphicsSettings.defaultRenderPipeline = pipeline;
            QualitySettings.renderPipeline = pipeline;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[MvpRenderPipelineSetup] URP 渲染管线已就绪：" + PipelineAssetPath);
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
