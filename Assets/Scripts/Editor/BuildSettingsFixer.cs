using UnityEditor;
using UnityEditor.SceneManagement;

namespace PaintBlast.Editor
{
    /// <summary>
    /// 一键修复 EditorBuildSettings（补上 MvpScene.unity）— 解决 "level0 is corrupted"。
    /// PaintBlast 的 EditorBuildSettings.asset 里 m_Scenes: [] 空数组 → batchmode -scenes 绕过了
    /// 但手动 Build 或第一次加载时 Unity 找不到场景 0 就报 corrupted。
    /// </summary>
    public static class BuildSettingsFixer
    {
        [MenuItem("PaintBlast/Fix Build Settings (Add MvpScene)")]
        public static void Fix()
        {
            const string scenePath = "Assets/Scenes/MvpScene.unity";

            // 确认场景存在
            var scene = System.IO.File.Exists(scenePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (!scene)
            {
                UnityEngine.Debug.LogError("[BuildSettingsFixer] MvpScene.unity 不存在！");
                return;
            }

            var scenes = new EditorBuildSettingsScene[]
            {
                new EditorBuildSettingsScene(scenePath, true)
            };
            EditorBuildSettings.scenes = scenes;

            UnityEngine.Debug.Log("[BuildSettingsFixer] ✅ 已将 MvpScene.unity 加入 EditorBuildSettings（index 0）。");
        }
    }
}
