using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PaintBlast.Editor
{
    /// <summary>
    /// WebGL 一键预览构建入口（供 Unity batchmode -executeMethod 调用）。
    /// 
    /// 命令行：
    ///   Unity.exe -batchmode -quit -projectPath <工程> -executeMethod PaintBlast.Editor.WebPreviewBuild.Build
    /// 
    /// 构建失败时打印 [WebPreviewBuild][ERROR] 日志并以 Application.Quit(1) 退出。
    /// </summary>
    public static class WebPreviewBuild
    {
        const string ScenePath   = "Assets/Scenes/MvpScene.unity";
        const string BuildSubDir = "Builds/WebGL";
        const string BuildTarget = "WebGL";

        [MenuItem("PaintBlast/Build WebGL Preview")]
        public static void Build()
        {
            string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outDir   = Path.Combine(projRoot, BuildSubDir);

            // ── 1. 打开或自动生成 MvpScene ──
            if (!File.Exists(ScenePath))
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                MvpSceneBuilder.BuildAndSaveScene();
            }
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (Object.FindObjectOfType<PaintBlast.UI.GameFrontendHUD>(true) == null)
                PaintBlast.UI.GameFrontendHUD.AddFrontendUI();
            if (Object.FindObjectOfType<PaintBlast.Audio.SimpleAudioBootstrap>(true) == null)
                EditorApplication.ExecuteMenuItem("PaintBlast/Add Audio System");
            if (Object.FindObjectOfType<PaintBlast.VFX.PaintVfxManager>(true) == null)
                EditorApplication.ExecuteMenuItem("PaintBlast/Add Paint VFX System");
            if (Object.FindObjectOfType<PaintBlast.Combat.RoundFlowController>(true) == null)
                new GameObject("RoundFlowController").AddComponent<PaintBlast.Combat.RoundFlowController>();
            if (!scene.IsValid())
            {
                Debug.LogError("[WebPreviewBuild][ERROR] 无法打开场景: " + ScenePath);
                EditorApplication.Exit(1);
                Application.Quit(1);
                return;
            }
            Debug.Log("[WebPreviewBuild] 已打开场景 " + ScenePath);

            // ── 2. 依次准备 + 重建大地图 + Spawn AI + 保存场景 ──
            try
            {
                Debug.Log("[WebPreviewBuild] Step 1/4 — WebGLBuildPreparation.Prepare()");
                WebGLBuildPreparation.Prepare();

                Debug.Log("[WebPreviewBuild] Step 2/4 — ValorantArenaBuilder.Build()");
                ValorantArenaBuilder.Build();

                Debug.Log("[WebPreviewBuild] Step 3/4 — ArenaAvatarSpawner.Spawn()");
                ArenaAvatarSpawner.Spawn();

                Debug.Log("[WebPreviewBuild] Step 4/4 — 保存场景");
                EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
                EditorSceneManager.SaveOpenScenes();
            }
            catch (System.Exception e)
            {
                Debug.LogError("[WebPreviewBuild][ERROR] 构建前准备阶段异常: " + e);
                EditorApplication.Exit(1);
                Application.Quit(1);
                return;
            }

            // ── 3. BuildPipeline.BuildPlayer ──
            if (Directory.Exists(outDir))
            {
                try { Directory.Delete(outDir, true); } catch { }
            }

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                target = UnityEditor.BuildTarget.WebGL,
                locationPathName = outDir,
                options = BuildOptions.None,
            };

            Debug.Log("[WebPreviewBuild] 开始 BuildPipeline.BuildPlayer → " + outDir);
            BuildReport report = BuildPipeline.BuildPlayer(opts);

            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[WebPreviewBuild][ERROR] BuildPipeline.BuildPlayer 失败，结果=" +
                              (report != null ? report.summary.result.ToString() : "null"));
                EditorApplication.Exit(1);
                Application.Quit(1);
                return;
            }

            Debug.Log("[WebPreviewBuild][OK] 构建成功！输出目录: " + outDir);
            EditorApplication.Exit(0);
            Application.Quit(0);
        }
    }
}
