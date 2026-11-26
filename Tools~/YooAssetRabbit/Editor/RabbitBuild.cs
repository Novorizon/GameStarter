using System;
using System.IO;
using HybridCLR.Settings;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using YooAsset;
using YooAsset.Editor;
using BuildResult = UnityEditor.Build.Reporting.BuildResult;

namespace GameStarter.RabbitTest
{
    public static class RabbitBuild
    {
        private const string AssetRoot = "Assets/RabbitTest";
        private const string PatchVersion = "0.0.2";

        public static void Run()
        {
            string output = RabbitDemo.Argument("-rabbit-output") ?? throw new BuildFailedException("Missing -rabbit-output");
            string cdn = RabbitDemo.Argument("-rabbit-cdn") ?? throw new BuildFailedException("Missing -rabbit-cdn");
            string work = "Library/RabbitBuild/" + Guid.NewGuid().ToString("N");
            BuildBundles(work, "Warrior", RabbitDemo.BaseVersion, Path.Combine(output, "CDN-Baseline"), true);
            BuildBundles(work, "Mage", PatchVersion, Path.Combine(output, "CDN-Patch"), false);

            if (RabbitDemo.Argument("-rabbit-bundles-only") == "yes")
            {
                return;
            }

            PlayerSettings.companyName = "NovorizonTests";
            PlayerSettings.productName = "GameStarter Rabbit Hot Update";
            PlayerSettings.bundleVersion = RabbitDemo.BaseVersion;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.novorizon.gamestarter.rabbittest");
            HybridCLRSettings.instance.enable = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.runInBackground = true;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;
            string player = Path.Combine(output, "PC-0.0.1", "GameStarter.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(player));
            var report = BuildPipeline.BuildPlayer(CreateScenes(cdn), player, BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
            {
                throw new BuildFailedException("Rabbit PC player build failed: " + report.summary.result);
            }

            Debug.Log("RABBIT_BUILD " + player);
        }

        private static void BuildBundles(string work, string variant, string version, string destination, bool copyToBuiltin)
        {
            string originalPath = $"{AssetRoot}/Source/{variant}/Prefab_Rabbit_{variant}.prefab";
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(originalPath);
            if (original == null)
            {
                throw new BuildFailedException("Missing model " + originalPath);
            }

            string prefabDirectory = $"{AssetRoot}/Models/{variant}";
            string prefabPath = $"{prefabDirectory}/{RabbitDemo.RabbitAddress}.prefab";
            Directory.CreateDirectory(prefabDirectory);
            AssetDatabase.Refresh();
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(original);
            try
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                var idle = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AssetRoot}/Source/{variant}/Animations/Animation_Rabbit_{variant}_Idle.anim");
                if (idle != null)
                {
                    idle.SampleAnimation(instance, 0);
                }

                foreach (Animator animator in instance.GetComponentsInChildren<Animator>(true))
                {
                    UnityEngine.Object.DestroyImmediate(animator);
                }

                PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }

            var collector = new AssetBundleCollector { CollectPath = prefabPath, CollectorGUID = AssetDatabase.AssetPathToGUID(prefabPath) };
            var group = new AssetBundleCollectorGroup { GroupName = "Rabbit" };
            group.Collectors.Add(collector);
            var config = new AssetBundleCollectorPackage { PackageName = RabbitDemo.PackageName, EnableAddressable = true };
            config.Groups.Add(group);
            var settings = AssetBundleCollectorSettingData.Setting;
            settings.Packages.RemoveAll(item => item.PackageName == RabbitDemo.PackageName);
            settings.Packages.Add(config);
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();

            var parameters = new BuiltinBuildParameters
            {
                BuildOutputRoot = work,
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = BuildTarget.StandaloneWindows64,
                PackageName = RabbitDemo.PackageName,
                PackageVersion = version,
                EnableSharePackRule = true,
                VerifyBuildingResult = true,
                FileNameStyle = EFileNameStyle.HashName,
                BuildinFileCopyOption = copyToBuiltin ? EBuildinFileCopyOption.ClearAndCopyAll : EBuildinFileCopyOption.None,
                CompressOption = ECompressOption.LZ4
            };
            var result = new BuiltinBuildPipeline().Run(parameters, true);
            if (!result.Success)
            {
                throw new BuildFailedException(result.ErrorInfo);
            }

            Directory.CreateDirectory(destination);
            foreach (string source in Directory.GetFiles(result.OutputPackageDirectory))
            {
                string extension = Path.GetExtension(source);
                if (extension == ".bundle" || extension == ".hash" || extension == ".bytes" || extension == ".version")
                {
                    File.Copy(source, Path.Combine(destination, Path.GetFileName(source)), true);
                }
            }

            AssetDatabase.Refresh();
            Debug.Log($"RABBIT_BUNDLES {version} {variant} {destination}");
        }

        private static string[] CreateScenes(string cdn)
        {
            string loginPath = $"{AssetRoot}/RabbitLogin.unity";
            string showcasePath = $"{AssetRoot}/{RabbitDemo.Showcase}.unity";
            var login = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            AddCamera(new Vector3(0, 0, -6), new Color(.055f, .12f, .17f));
            var demo = new GameObject("Rabbit asset test").AddComponent<RabbitDemo>();
            var serialized = new SerializedObject(demo);
            serialized.FindProperty("cdnRoot").stringValue = cdn;
            serialized.FindProperty("font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>("Assets/Resources/Bootstrap/StartupFont.otf");
            serialized.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(login, loginPath);

            var showcase = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var camera = AddCamera(new Vector3(0, 1.65f, -6), new Color(.09f, .16f, .20f));
            camera.orthographic = true;
            camera.orthographicSize = 1.8f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.54f, .62f, .68f);
            AddLight("Key light", new Vector3(39, -27, 0), new Color(1, .91f, .80f), 1.35f);
            AddLight("Rim light", new Vector3(24, 153, 0), new Color(.58f, .83f, 1), .85f);
            EditorSceneManager.SaveScene(showcase, showcasePath);
            return new[] { loginPath, showcasePath };
        }

        private static Camera AddCamera(Vector3 position, Color background)
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = position;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            return camera;
        }

        private static void AddLight(string name, Vector3 rotation, Color color, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(rotation);
            light.color = color;
            light.intensity = intensity;
        }
    }
}
