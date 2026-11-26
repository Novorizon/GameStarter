using System;
using System.IO;
using System.Linq;
using HybridCLR.Settings;
using Game.Framework.HotUpdate;
using Game.Framework.HotUpdate.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>仅由真实 Unity 执行；CLI 模型验证不将此结果计为原生验收。</summary>
    [InitializeOnLoad]
    public static class NativeValidation
    {
        private const string SmokeRunning = "Game.NativeValidation.EditorSmokeRunning";
        private const string SmokeDeadline = "Game.NativeValidation.EditorSmokeDeadline";
        private static DateTime deadline;

        static NativeValidation()
        {
            if (SessionState.GetBool(SmokeRunning, false))
            {
                // Entering Play Mode reloads this assembly and clears update delegates.
                deadline = long.TryParse(SessionState.GetString(SmokeDeadline, ""), out long ticks)
                    ? new DateTime(ticks, DateTimeKind.Utc) : DateTime.UtcNow;
                EditorApplication.update += Poll;
            }
        }

        public static void CompileScripts()
        {
            GameDataSetup.EnsureConfigured();
            GameDataSetup.ValidateGenerated();
            int errors = 0;
            Application.LogCallback capture = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    System.Threading.Interlocked.Increment(ref errors);
                }
            };
            Application.logMessageReceivedThreaded += capture;
            try
            {
                GameBuild.ValidatePlayerScripts();
                if (errors != 0)
                {
                    throw new InvalidOperationException("Unity reported errors while compiling Player scripts. Inspect the complete log.");
                }

                SampleValidation.VerifyCompiledSamples();
            }
            finally
            {
                Application.logMessageReceivedThreaded -= capture;
            }
            WriteReport("compile", true, "PLAYER_SCRIPTS_COMPILED");
            Debug.Log("NATIVE_COMPILE_READY");
        }

        [MenuItem("Tools/Novorizon/GameStarter/Native Validation/Editor Smoke")]
        public static void EditorSmoke()
        {
            GameDataSetup.EnsureConfigured();
            GameDataSetup.ValidateGenerated();
            string scene = EditorBuildSettings.scenes.FirstOrDefault(candidate => candidate.enabled)?.path;
            if (string.IsNullOrEmpty(scene))
            {
                throw new InvalidOperationException("Add a startup scene to Build Settings.");
            }

            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scene);
            deadline = DateTime.UtcNow.AddSeconds(40);
            SessionState.SetBool(SmokeRunning, true);
            SessionState.SetString(SmokeDeadline, deadline.Ticks.ToString());
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
            EditorApplication.isPlaying = true;
        }

        private static void Poll()
        {
            bool active = GameEntry.TryGetInstance(out var entry);
            var startup = active ? GameEntryValidation.ReadStartup(entry) : default;
            if (!startup.Ready && !startup.Failed && DateTime.UtcNow < deadline)
            {
                return;
            }

            EditorApplication.update -= Poll;
            SessionState.SetBool(SmokeRunning, false);
            WriteReport("editor", startup.Ready, startup.Ready ? "GAME_STARTER_READY" : startup.Message ?? "Startup timed out");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(startup.Ready ? 0 : 1);
            }
            else
            {
                EditorApplication.isPlaying = false;
            }
        }

        public static void BuildHybridPlayer()
        {
            GameDataSetup.BuildNewPlayer();
            WriteReport("player-build", true, "PLAYER_BUILD_VERIFIED");
        }

        [MenuItem("Tools/Novorizon/GameStarter/Native Validation/Build Local Source Player")]
        public static void BuildLocalPlayer()
        {
            GameDataSetup.BuildResources();
            var hybrid = HybridCLRSettings.instance;
            bool previous = hybrid.enable;
            string sceneFolder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder("Assets", "LocalSourceScenes"));
            try
            {
                string[] scenes = string.IsNullOrEmpty(sceneFolder)
                    ? Array.Empty<string>()
                    : EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => CopyOfflineScene(scene.path, sceneFolder)).ToArray();
                if (scenes.Length > 0 && scenes.All(scene => scene != null))
                {
                    hybrid.enable = false;
                    HybridCLRSettings.Save();
                    Directory.CreateDirectory("Builds/LocalSource");
                    var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                    {
                        scenes = scenes,
                        locationPathName = "Builds/LocalSource/GameStarter.exe",
                        target = BuildTarget.StandaloneWindows64,
                        options = BuildOptions.StrictMode
                    });
                    if (report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded)
                    {
                        return;
                    }
                }

                throw new InvalidOperationException("Local-source Player build failed.");
            }
            finally
            {
                hybrid.enable = previous;
                HybridCLRSettings.Save();
                if (!string.IsNullOrEmpty(sceneFolder))
                {
                    AssetDatabase.DeleteAsset(sceneFolder);
                }
            }
        }

        /// <summary>用现有场景字段配置离线验收包。只保存构建使用的场景副本。</summary>
        private static string CopyOfflineScene(string sourcePath, string sceneFolder)
        {
            string scenePath = sceneFolder + "/" + Path.GetFileName(sourcePath);
            if (!AssetDatabase.CopyAsset(sourcePath, scenePath))
            {
                Debug.LogError("Could not copy build scene: " + sourcePath);
                return null;
            }

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var entry in root.GetComponentsInChildren<GameEntry>(true))
                    {
                        using var settings = new SerializedObject(entry);
                        settings.FindProperty("enableHotUpdate").boolValue = false;
                        settings.FindProperty("enableHotGame").boolValue = false;
                        settings.FindProperty("resourceMode").intValue = (int)ResourceMode.Offline;
                        settings.ApplyModifiedPropertiesWithoutUndo();
                    }
                }

                if (EditorSceneManager.SaveScene(scene))
                {
                    return scenePath;
                }

                Debug.LogError("Could not save local-source build scene: " + scenePath);
                return null;
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void WriteReport(string phase, bool success, string detail)
        {
            Directory.CreateDirectory("Artifacts/NativeValidation");
            File.WriteAllText(
                "Artifacts/NativeValidation/" + phase + ".json",
                JsonUtility.ToJson(
                    new Report
                    {
                        unity = Application.unityVersion,
                        utc = DateTime.UtcNow.ToString("O"),
                        phase = phase,
                        success = success,
                        detail = detail
                    },
                    true));
        }

        [Serializable]
        private sealed class Report
        {
            public string unity, utc, phase, detail;
            public bool success;
        }
    }
}
