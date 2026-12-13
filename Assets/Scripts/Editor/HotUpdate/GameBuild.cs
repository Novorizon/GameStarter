using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Editor;
using Game.Framework.HotUpdate;
using HybridCLR;
using HybridCLR.CodeGen.AOT;
using HybridCLR.Commands;
using HybridCLR.Installer;
using HybridCLR.Meta;
using HybridCLR.Mod;
using HybridCLR.Settings;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Game.Framework.HotUpdate.Editor
{
    /// <summary>生成 HybridCLR 所需文件并按固定位置暂存到 YooAsset 采集目录。</summary>
    public static class GameBuild
    {
        private const string HotGameRoot = "Assets/Scripts/HotGame";
        private const string EntryAssembly = "Game.HotUpdate";
        private const string EntryType = HotGameCodeLayout.EntryType;
        private const string StageRoot = "Library/NovorizonHotUpdate/CodeStage";
        private const string PendingCode = StageRoot + "/Pending";
        private const string PreviousCode = StageRoot + "/Previous";

        private static BuildTarget Target => EditorUserBuildSettings.activeBuildTarget;

        /// <summary>创建首次接入所需的入口模板，并设置官方 HybridCLR。</summary>
        [MenuItem("Tools/Novorizon/Hot Update/1. Setup Project")]
        public static void Configure()
        {
            Run(TryConfigure);
        }

        private static bool TryConfigure()
        {
            Directory.CreateDirectory(HotGameRoot);
            if (!Directory.EnumerateFiles(HotGameRoot, "*.asmdef", SearchOption.AllDirectories).Any())
            {
                int split = EntryType.LastIndexOf('.');
                var definition = new AssemblyDefinition { name = EntryAssembly };
                File.WriteAllText(Path.Combine(HotGameRoot, EntryAssembly + ".asmdef"), JsonUtility.ToJson(definition, true));

                string className = EntryType.Substring(split + 1);
                string entryPath = Path.Combine(HotGameRoot, className + ".cs");
                if (!File.Exists(entryPath))
                {
                    string template = File.ReadAllText("Assets/Scripts/Editor/HotUpdate/Templates/HotGame.cs.txt");
                    File.WriteAllText(entryPath, template.Replace("{{NAMESPACE}}", EntryType.Substring(0, split))
                        .Replace("{{CLASS}}", className));
                }
            }

            var hybrid = HybridCLRSettings.instance;
            hybrid.enable = true;
            hybrid.outputLinkFile = "NovorizonHotUpdateGenerated/link.xml";
            hybrid.outputAOTGenericReferenceFile = "../Library/NovorizonHotUpdate/AOTGenericReferences.cs";
            HybridCLRSettings.Save();
            AssetDatabase.Refresh();
            return true;
        }

        /// <summary>安装与当前官方 HybridCLR 包版本匹配的原生运行时。</summary>
        [MenuItem("Tools/Novorizon/Hot Update/Install Native Runtime")]
        public static void InstallRuntime()
        {
            Run(TryInstallRuntime);
        }

        private static bool TryInstallRuntime()
        {
            var installer = new InstallerController();
            if (!installer.HasInstalledHybridCLR() || installer.InstalledLibil2cppVersion != installer.PackageVersion)
            {
                installer.InstallDefaultHybridCLR();
            }
            return true;
        }

        /// <summary>生成新 Player 的 AOT 和热更 DLL，并写入固定资源地址。</summary>
        [MenuItem("Tools/Novorizon/Hot Update/Prepare Player Code")]
        public static void PrepareCodeResources()
        {
            Run(TryPrepareCodeResources);
        }

        private static bool TryPrepareCodeResources()
        {
            RestoreCodeResources();
            string[] assemblies = FindHotAssemblies();
            if (assemblies == null || !ConfigurePlayer(assemblies))
            {
                return false;
            }
            string hot = SettingsUtil.GetHotUpdateDllsOutputDirByTarget(Target);
            if (!HotAssemblyCompilation.ClearDefaultOutput(hot))
            {
                return false;
            }
            PrebuildCommand.GenerateAll();
            if (!HotAssemblyCompilation.ValidateOutput(hot, assemblies))
            {
                return false;
            }

            string aot = SettingsUtil.GetAssembliesPostIl2CppStripDir(Target);
            string[] required = RequiredAot(hot, aot, assemblies);
            StageCodeResources(output =>
            {
                string[] aotAddresses = CopyAssemblies(output, aot, "AOT", required);
                WriteHotGameResources(output, hot, assemblies, aotAddresses);
            });
            return true;
        }

        /// <summary>编译并暂存本次 HotGame。沿用准备 Player 时生成的 AOT 资源。</summary>
        [MenuItem("Tools/Novorizon/Hot Update/3. Stage HotGame")]
        public static void StageHotGame()
        {
            Run(TryStageHotGame);
        }

        internal static bool TryStageHotGame()
        {
            RestoreCodeResources();
            string manifestPath = Path.Combine(GameCodeResources.Output, "code.json");
            if (!File.Exists(manifestPath))
            {
                Debug.LogError("Prepare Player Code before staging a HotGame update.");
                return false;
            }
            var staged = JsonUtility.FromJson<HotGameCodeLayout>(File.ReadAllText(manifestPath));
            if (staged?.aotMetadata == null)
            {
                Debug.LogError("Prepare Player Code to generate the AOT resource list.");
                return false;
            }
            string[] assemblies = FindHotAssemblies();
            using var compiled = new HotAssemblyCompilation();
            if (assemblies == null || !compiled.Compile(Target, assemblies) || !CrossCheckAot(staged, compiled.OutputPath, assemblies))
            {
                return false;
            }
            StageCodeResources(output => WriteHotGameResources(output, compiled.OutputPath, assemblies, staged.aotMetadata));
            return true;
        }

        /// <summary>准备代码和内置 YooAsset 内容，再构建 IL2CPP Player。</summary>
        [MenuItem("Tools/Novorizon/Hot Update/2. Build New Player")]
        public static void BuildNewPlayer()
        {
            if (!Run(TryBuildNewPlayer) && Application.isBatchMode)
            {
                throw new BuildFailedException("Player build failed. Check the preceding build log.");
            }
        }

        private static bool TryBuildNewPlayer()
        {
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("Add a startup scene to Build Settings.");
                return false;
            }
            return TryPrepareCodeResources() && TryBuildPreparedPlayer(scenes);
        }

        /// <summary>批处理第二阶段。PrepareCodeResources 触发重编译时，在下一次 Editor 启动后继续。</summary>
        public static void BuildPreparedPlayer()
        {
            var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
            if (scenes.Length == 0 || !File.Exists(Path.Combine(GameCodeResources.Output, "code.json")))
            {
                throw new BuildFailedException("Configure the startup scene and run PrepareCodeResources for this target first.");
            }
            if (!TryBuildPreparedPlayer(scenes))
            {
                throw new BuildFailedException("Prepared Player build failed. Check the preceding build log.");
            }
        }

        private static bool TryBuildPreparedPlayer(string[] scenes)
        {
            if (!GameResourceBuild.TryBuildResources(true))
            {
                return false;
            }

            string output = Path.Combine("Builds", Target.ToString());
            Directory.CreateDirectory(output);
            string location = Target == BuildTarget.StandaloneWindows64 ? Path.Combine(output, PlayerSettings.productName + ".exe")
                : Target == BuildTarget.Android ? Path.Combine(output, PlayerSettings.productName + ".aab") : Path.Combine(output, "Xcode");
            if (Target == BuildTarget.Android)
            {
                EditorUserBuildSettings.buildAppBundle = true;
            }
            if (Target == BuildTarget.StandaloneWindows64)
            {
                EditorUserBuildSettings.SetPlatformSettings("Standalone", "CreateSolution", "false");
            }

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = location,
                target = Target,
                options = BuildOptions.StrictMode
            });
            if (report.summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("Player build ended with " + report.summary.result + ".");
                return false;
            }
            return true;
        }

        /// <summary>编译 Player 脚本并校验 HotGame DLL 输出。</summary>
        public static bool ValidatePlayerScripts()
        {
            return Run(TryValidatePlayerScripts);
        }

        private static bool TryValidatePlayerScripts()
        {
            string[] assemblies = FindHotAssemblies();
            using var compiled = new HotAssemblyCompilation();
            if (assemblies == null || !compiled.Compile(Target, assemblies))
            {
                return false;
            }
            string contractAssembly = typeof(IGame).Assembly.GetName().Name;
            if (!File.Exists(Path.Combine(compiled.OutputPath, contractAssembly + ".dll")))
            {
                Debug.LogError("Player script compilation did not produce the hot game contract assembly.");
                return false;
            }
            Debug.Log("PLAYER_SCRIPTS_COMPILED");
            return true;
        }

        internal static void RestoreCodeResources()
        {
            if (!Directory.Exists(GameCodeResources.Output) && Directory.Exists(PreviousCode))
            {
                Directory.Move(PreviousCode, GameCodeResources.Output);
                AssetDatabase.Refresh();
            }
        }

        private static void StageCodeResources(Action<string> write)
        {
            string output = GameCodeResources.Output;
            Directory.CreateDirectory(StageRoot);
            if (Directory.Exists(PendingCode))
            {
                Directory.Delete(PendingCode, true);
            }

            if (Directory.Exists(output))
            {
                // 保留上一次的 AOT 文件、现有目录内容和资源 GUID。
                FileUtil.CopyFileOrDirectory(output, PendingCode);
            }
            else
            {
                Directory.CreateDirectory(PendingCode);
            }
            write(PendingCode);

            if (Directory.Exists(PreviousCode))
            {
                Directory.Delete(PreviousCode, true);
            }
            if (Directory.Exists(output))
            {
                Directory.Move(output, PreviousCode);
            }
            try
            {
                Directory.Move(PendingCode, output);
            }
            finally
            {
                RestoreCodeResources();
            }
            if (Directory.Exists(PreviousCode))
            {
                Directory.Delete(PreviousCode, true);
            }
            AssetDatabase.Refresh();
        }

        private static void WriteHotGameResources(string output, string hot, string[] assemblies, string[] aot)
        {
            string[] addresses = CopyAssemblies(output, hot, "HotGame", assemblies);
            var layout = new HotGameCodeLayout
            {
                entryType = EntryType,
                aotMetadata = aot,
                assemblies = addresses
            };
            File.WriteAllText(Path.Combine(output, "code.json"), JsonUtility.ToJson(layout, true));
        }

        private static string[] CopyAssemblies(string output, string source, string folder, string[] names)
        {
            string target = Path.Combine(output, folder);
            Directory.CreateDirectory(target);
            string[] fileNames = names.Select(name => name + ".dll.bytes").ToArray();
            for (int i = 0; i < names.Length; i++)
            {
                File.Copy(Path.Combine(source, names[i] + ".dll"), Path.Combine(target, fileNames[i]), true);
            }

            var active = new HashSet<string>(fileNames, StringComparer.Ordinal);
            foreach (string file in Directory.EnumerateFiles(target, "*.dll.bytes"))
            {
                if (!active.Contains(Path.GetFileName(file)))
                {
                    File.Delete(file);
                    File.Delete(file + ".meta");
                }
            }

            return fileNames.Select(name => ResourceAddress(folder, name)).ToArray();
        }

        private static string ResourceAddress(string folder, string name) => "HotUpdate/" + folder + "/" + name;

        private static bool CrossCheckAot(HotGameCodeLayout staged, string hot, string[] assemblies)
        {
            string aot = SettingsUtil.GetAssembliesPostIl2CppStripDir(Target);
            var available = new HashSet<string>(staged.aotMetadata, StringComparer.Ordinal);
            foreach (string name in RequiredAot(hot, aot, assemblies))
            {
                string file = name + ".dll.bytes";
                if (!available.Contains(ResourceAddress("AOT", file)) || !File.Exists(Path.Combine(GameCodeResources.Output, "AOT", file)))
                {
                    Debug.LogError("The required AOT metadata is missing: " + file + ". Prepare and build a new Player.");
                    return false;
                }
            }
            return true;
        }

        private static string[] RequiredAot(string hot, string aot, string[] assemblies)
        {
            var resolver = new CombinedAssemblyResolver(new FixedSetAssemblyResolver(hot, assemblies), new PathAssemblyResolver(aot));
            var options = new AOTReferenceAnalyzer.Options
            {
                Collector = new AssemblyReferenceDeepCollector(resolver, assemblies.ToList()),
                MaxIterationCount = 10
            };
            var analyzer = new AOTReferenceAnalyzer(options);
            analyzer.Run();
            return analyzer.AotGenericTypes.Select(type => type.Type.Module.Name.ToString())
                .Concat(analyzer.AotGenericMethods.Select(method => method.Method.Module.Name.ToString()))
                .Select(Path.GetFileNameWithoutExtension).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray();
        }

        private static string[] FindHotAssemblies()
        {
            var player = UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Player);
            string root = Path.GetFullPath(HotGameRoot) + Path.DirectorySeparatorChar;
            var selected = player.Where(assembly =>
            {
                string path = UnityEditor.Compilation.CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
                return !string.IsNullOrEmpty(path) && Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }).ToArray();
            var names = new HashSet<string>(selected.Select(assembly => assembly.name), StringComparer.Ordinal);
            foreach (var assembly in player.Where(assembly => !names.Contains(assembly.name)))
            {
                if (assembly.assemblyReferences.Any(dependency => names.Contains(dependency.name)))
                {
                    Debug.LogError("AOT assembly references hot code: " + assembly.name);
                    return null;
                }
            }

            return AssemblyPlan.Order(selected.ToDictionary(assembly => assembly.name,
                assembly => assembly.assemblyReferences.Select(dependency => dependency.name).ToArray(), StringComparer.Ordinal), EntryAssembly);
        }

        private static bool ConfigurePlayer(string[] assemblies)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                Debug.LogError("Wait for Unity compilation and import.");
                return false;
            }
            if (Target != BuildTarget.StandaloneWindows64 && Target != BuildTarget.Android && Target != BuildTarget.iOS)
            {
                Debug.LogError("Choose Windows x64, Android ARM64, or iOS ARM64.");
                return false;
            }
            EditorUserBuildSettings.development = false;
            var group = BuildPipeline.GetBuildTargetGroup(Target);
            PlayerSettings.SetScriptingBackend(group, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetManagedStrippingLevel(group, ManagedStrippingLevel.Low);
            if (Target == BuildTarget.Android)
            {
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            }

            var hybrid = HybridCLRSettings.instance;
            hybrid.enable = true;
            hybrid.hotUpdateAssemblies = assemblies;
            hybrid.hotUpdateAssemblyDefinitions = Array.Empty<UnityEditorInternal.AssemblyDefinitionAsset>();
            hybrid.preserveHotUpdateAssemblies = Array.Empty<string>();
            HybridCLRSettings.Save();
            return TryInstallRuntime();
        }

        internal static bool Run(Func<bool> operation)
        {
            try
            {
                return operation();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                return false;
            }
        }

        [Serializable]
        private sealed class AssemblyDefinition
        {
            public string name;
            public string[] references = { typeof(IGame).Assembly.GetName().Name };
        }
    }
}
