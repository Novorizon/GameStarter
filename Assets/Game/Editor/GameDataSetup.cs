using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Game.Framework.Data.Editor;
using Game.Framework.HotUpdate.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>本工程的数据生成和资源打包接线；默认配置随工程提供，打开后自动检查。</summary>
    [InitializeOnLoad]
    public static class GameDataSetup
    {
        private const string SettingsPath = "Assets/Settings/LubanGenerator.asset";
        private const string LinkerSettingsPath = "Assets/Game/Runtime/Startup/link.xml";
        private const string GroupName = "GameStarterData";
        private const string BuildStamp = "Library/Novorizon/GameStarter/resources.sha256";
        private static readonly string[] RequiredYooAssetLinkerTypes =
        {
            "YooAsset.DefaultBuildinFileSystem",
            "YooAsset.DefaultCacheFileSystem",
            "YooAsset.DefaultWebServerFileSystem",
            "YooAsset.DefaultWebRemoteFileSystem"
        };
        private static bool generating;

        /// <summary>安排默认配置检查，并注册进入 Play Mode 前的生成物校验。</summary>
        static GameDataSetup()
        {
            EditorApplication.delayCall += EnsureConfigured;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        /// <summary>同步 Luban 的输入输出设置，并初始化默认资源包及数据、代码采集器。</summary>
        public static void EnsureConfigured()
        {
            var settings = AssetDatabase.LoadAssetAtPath<LubanGeneratorSettings>(SettingsPath);
            bool create = settings == null;
            if (create)
            {
                settings = ScriptableObject.CreateInstance<LubanGeneratorSettings>();
            }

            bool changed = create || settings.configFile != GameDataPaths.ConfigFile
                || settings.codeOutput != GameDataPaths.CodeOutput || settings.dataOutput != GameDataPaths.DataOutput
                || settings.locationPrefix != GameDataPaths.LocationPrefix || settings.generatedAssembly != GameDataPaths.GeneratedAssembly || settings.generatedAutoReferenced;
            if (changed)
            {
                settings.configFile = GameDataPaths.ConfigFile;
                settings.codeOutput = GameDataPaths.CodeOutput;
                settings.dataOutput = GameDataPaths.DataOutput;
                settings.locationPrefix = GameDataPaths.LocationPrefix;
                settings.generatedAssembly = GameDataPaths.GeneratedAssembly;
                settings.generatedAutoReferenced = false;
                if (create)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
                    AssetDatabase.CreateAsset(settings, SettingsPath);
                }

                EditorUtility.SetDirty(settings);
                AssetDatabase.SaveAssets();
            }

            var collectorSettings = AssetBundleCollectorSettingData.Setting;
            var package = collectorSettings.Packages.SingleOrDefault(p => p.PackageName == GameDataPaths.PackageName);
            changed = false;
            if (package == null)
            {
                package = new AssetBundleCollectorPackage
                {
                    PackageName = GameDataPaths.PackageName
                };
                collectorSettings.Packages.Add(package);
                changed = true;
            }

            if (!package.EnableAddressable)
            {
                package.EnableAddressable = true;
                changed = true;
            }

            var group = package.Groups.SingleOrDefault(g => g.GroupName == GroupName);
            if (group == null)
            {
                group = new AssetBundleCollectorGroup
                {
                    GroupName = GroupName,
                    AssetTags = "data"
                };
                package.Groups.Add(group);
                changed = true;
            }

            var collector = group.Collectors.SingleOrDefault(c => c.CollectPath == GameDataPaths.DataOutput);
            if (collector == null)
            {
                collector = new AssetBundleCollector
                {
                    CollectPath = GameDataPaths.DataOutput
                };
                group.Collectors.Add(collector);
                changed = true;
            }

            string guid = AssetDatabase.AssetPathToGUID(GameDataPaths.DataOutput);
            if (collector.AddressRuleName != nameof(GameDataAddressRule) || collector.FilterRuleName != nameof(GameDataFilterRule)
                || collector.PackRuleName != nameof(PackDirectory) || collector.CollectorType != ECollectorType.MainAssetCollector
                || collector.CollectorGUID != guid)
            {
                collector.AddressRuleName = nameof(GameDataAddressRule);
                collector.FilterRuleName = nameof(GameDataFilterRule);
                collector.PackRuleName = nameof(PackDirectory);
                collector.CollectorType = ECollectorType.MainAssetCollector;
                collector.CollectorGUID = guid;
                changed = true;
            }

            changed |= GameCodeResources.EnsureCollector(package);
            if (changed)
            {
                AssetBundleCollectorSettingData.SaveFile();
            }
        }

        /// <summary>从 Unity 菜单触发 Luban 表生成，将失败原因输出到 Console。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/1. Generate Tables")]
        public static async void GenerateTables()
        {
            try
            {
                await GenerateTablesAsync();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        /// <summary>调用 Luban 生成代码和二进制表，写入源文件指纹后通知 Unity 重新导入。</summary>
        public static async Task GenerateTablesAsync()
        {
            if (generating)
            {
                throw new InvalidOperationException("Table generation is already running.");
            }

            generating = true;
            try
            {
                EnsureConfigured();
                var settings = AssetDatabase.LoadAssetAtPath<LubanGeneratorSettings>(SettingsPath);
                string root = Path.GetFullPath(".");
                string cli = string.IsNullOrWhiteSpace(settings.lubanDll)
                    ? await LubanExporter.EnsureToolAsync(root, settings.dotnetExecutable)
                    : Path.GetFullPath(settings.lubanDll);
                await LubanExporter.GenerateAsync(
                    root,
                    settings.configFile,
                    settings.target,
                    settings.codeOutput,
                    settings.dataOutput,
                    settings.locationPrefix,
                    settings.dotnetExecutable,
                    cli,
                    settings.generatedAssembly,
                    settings.generatedAutoReferenced);
                RecordGeneratedSources();
                AssetDatabase.Refresh();
                Debug.Log("LUBAN_GENERATED. YooAsset collector and runtime table loading are already configured.");
            }
            finally
            {
                generating = false;
            }
        }

        /// <summary>写入本次生成所用的 Luban 源文件指纹。</summary>
        public static void RecordGeneratedSources()
        {
            File.WriteAllText(GameDataPaths.SourceStamp, SourceFingerprint());
        }

        /// <summary>计算 Luban 配置和源表目录的内容指纹。</summary>
        public static string SourceFingerprint()
        {
            return DirectoryFingerprint(GameDataPaths.SourceDirectory, _ => true);
        }

        /// <summary>按标准化相对路径排序，汇总筛选后各文件的 SHA-256 作为目录指纹。</summary>
        private static string DirectoryFingerprint(string root, Func<string, bool> include)
        {
            var text = new StringBuilder();
            using var hash = SHA256.Create();
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("~$", StringComparison.Ordinal) && include(f))
                .OrderBy(f => f.Substring(root.Length + 1).Replace('\\', '/'), StringComparer.Ordinal))
            {
                string relative = file.Substring(root.Length + 1).Replace('\\', '/');
                text.Append(relative).Append('\n').Append(Hex(hash.ComputeHash(File.ReadAllBytes(file)))).Append('\n');
            }

            return Hex(hash.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())));
        }

        /// <summary>将哈希字节转换为稳定的小写十六进制字符串。</summary>
        private static string Hex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>检查 Luban 生成物是否齐全，以及源文件是否在生成后发生变化。</summary>
        public static void ValidateGenerated()
        {
            if (generating || !File.Exists(GameDataPaths.SourceStamp) || File.ReadAllText(GameDataPaths.SourceStamp) != SourceFingerprint())
            {
                throw new InvalidOperationException(
                    "Luban sources have changed. Run Tools/Novorizon/GameStarter/1. Generate Tables, then wait for compilation.");
            }

            if (!File.Exists(GameDataPaths.DataOutput + "/manifest.json") || !File.Exists(GameDataPaths.CodeOutput + "/Tables.cs"))
            {
                throw new InvalidOperationException("Generated tables are missing. Run Tools/Novorizon/GameStarter/1. Generate Tables.");
            }
        }

        /// <summary>进入 Play Mode 前检查配置和表文件。校验失败时中止进入。</summary>
        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.ExitingEditMode)
            {
                return;
            }

            try
            {
                EnsureConfigured();
                ValidateGenerated();
            }
            catch (Exception error)
            {
                EditorApplication.isPlaying = false;
                Debug.LogException(error);
            }
        }

        /// <summary>构建当前平台的 YooAsset 包，并将产物复制为主包内置资源。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/2. Build Resources")]
        public static void BuildResources()
        {
            BuildResources(true);
        }

        /// <summary>校验生成物后构建当前平台资源。写入内置目录时同时记录构建指纹。</summary>
        public static void BuildResources(bool copyToBuiltin)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                throw new InvalidOperationException("Wait for compilation and leave Play Mode before building resources.");
            }

            EnsureConfigured();
            ValidateGenerated();
            var target = EditorUserBuildSettings.activeBuildTarget;
            var parameters = new BuiltinBuildParameters
            {
                BuildOutputRoot = "Library/Novorizon/YooAssetBuild",
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = target,
                PackageName = GameDataPaths.PackageName,
                PackageVersion = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff"),
                EnableSharePackRule = true,
                VerifyBuildingResult = true,
                FileNameStyle = EFileNameStyle.HashName,
                BuildinFileCopyOption = copyToBuiltin ? EBuildinFileCopyOption.ClearAndCopyAll : EBuildinFileCopyOption.None,
                CompressOption = ECompressOption.LZ4
            };
            var result = new BuiltinBuildPipeline().Run(parameters, true);
            if (!result.Success)
            {
                throw new BuildFailedException("YooAsset resource build failed: " + result.ErrorInfo + ". Player build was not started.");
            }

            Directory.CreateDirectory("Library/Novorizon/GameStarter");
            GameReleaseBuild.RecordResources(parameters.PackageVersion, result.OutputPackageDirectory);
            if (copyToBuiltin)
            {
                File.WriteAllText(BuildStamp, target + "\n" + BuildFingerprint() + "\n" + BuiltinFingerprint());
            }
            AssetDatabase.Refresh();
        }

        /// <summary>先暂存 HybridCLR 代码资源，再构建内置 YooAsset 包和 Player。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/3. Build New Player")]
        public static void BuildNewPlayer()
        {
            // 正式 Windows 构建必须直接产出可运行 Player，不能沿用本机“生成 Visual Studio 工程”的编辑器偏好。
            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.StandaloneWindows64)
            {
                EditorUserBuildSettings.SetPlatformSettings("Standalone", "CreateSolution", "false");
            }

            GameBuild.SettingsFactory = GameReleaseBuild.CreateBuildSettings;
            GameBuild.BuildBuiltinResources = () => BuildResources(true);
            GameBuild.BuildNewPlayer();
        }

        /// <summary>基于内置资源包的版本与哈希文件计算指纹。</summary>
        private static string BuiltinFingerprint()
        {
            string package = Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), GameDataPaths.PackageName);
            return DirectoryFingerprint(
                package,
                file => file.EndsWith(".version", StringComparison.Ordinal)
                    || file.EndsWith(".hash", StringComparison.Ordinal));
        }

        /// <summary>汇总 Luban 源文件、生成的表数据和暂存的代码文件指纹。</summary>
        private static string BuildFingerprint()
        {
            string data = DirectoryFingerprint(
                GameDataPaths.DataOutput,
                file => file.EndsWith(".json", StringComparison.Ordinal) || file.EndsWith(".bytes", StringComparison.Ordinal));
            string code = DirectoryFingerprint(
                GameCodeResources.Output,
                file => file.EndsWith(".dll.bytes", StringComparison.Ordinal) || Path.GetFileName(file) == "code.json");
            return SourceFingerprint() + "\n" + data + "\n" + code;
        }

        /// <summary>检查内置 YooAsset 资源是否匹配目标平台及当前表和代码构建结果。</summary>
        public static void ValidatePlayerResources(BuildTarget target)
        {
            ValidateGenerated();
            string package = Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), GameDataPaths.PackageName);
            if (!Directory.Exists(package) || !Directory.EnumerateFiles(package, "*.version", SearchOption.AllDirectories).Any()
                || !File.Exists(BuildStamp) || File.ReadAllText(BuildStamp) != target + "\n" + BuildFingerprint() + "\n" + BuiltinFingerprint())
            {
                throw new BuildFailedException("Build YooAsset resources for this target first, or use Tools/Novorizon/GameStarter/3. Build New Player.");
            }
        }

        /// <summary>确认 IL2CPP Player 保留 YooAsset 通过反射创建的文件系统及其构造函数。</summary>
        public static void ValidateLinkerPreservation()
        {
            if (!File.Exists(LinkerSettingsPath))
            {
                throw new BuildFailedException("Missing IL2CPP linker settings: " + LinkerSettingsPath);
            }

            XDocument document;
            try
            {
                document = XDocument.Load(LinkerSettingsPath);
            }
            catch (Exception error) when (error is IOException || error is System.Xml.XmlException)
            {
                throw new BuildFailedException("Invalid IL2CPP linker settings: " + error.Message);
            }

            var yooAsset = document.Descendants("assembly")
                .FirstOrDefault(element => (string)element.Attribute("fullname") == "YooAsset");
            string[] missing = RequiredYooAssetLinkerTypes.Where(required => yooAsset == null || !yooAsset.Elements("type").Any(element =>
                (string)element.Attribute("fullname") == required && (string)element.Attribute("preserve") == "all")).ToArray();
            if (missing.Length > 0)
            {
                string message = "Preserve YooAsset reflection-created file systems in " + LinkerSettingsPath + ": "
                    + string.Join(", ", missing);
                throw new BuildFailedException(message);
            }
        }
    }

    /// <summary>为 Luban 生成的表数据与清单提供 YooAsset 地址。</summary>
    public sealed class GameDataAddressRule : IAddressRule
    {
        /// <summary>将表文件映射为相对于 GameAssets 的无扩展名地址。</summary>
        public string GetAssetAddress(AddressRuleData data)
        {
            string path = data.AssetPath.Replace('\\', '/');
            if (!path.StartsWith(GameDataPaths.DataOutput + "/", StringComparison.Ordinal))
            {
                throw new ArgumentException("The data collector only accepts files beneath " + GameDataPaths.DataOutput);
            }

            string relative = path.Substring(GameDataPaths.AssetRoot.Length + 1);
            return relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
        }
    }

    /// <summary>只采集运行时读表所需的二进制数据和 JSON 清单。</summary>
    public sealed class GameDataFilterRule : IFilterRule
    {
        /// <summary>使用 TextAsset 类型查找表文件和清单。</summary>
        public string FindAssetType => "TextAsset";

        /// <summary>接收 .bytes 和 .json 文件。</summary>
        public bool IsCollectAsset(FilterRuleData data)
        {
            string extension = Path.GetExtension(data.AssetPath);
            return extension == ".bytes" || extension == ".json";
        }
    }

    /// <summary>Unity Player 构建前检查验收探针与内置包状态。</summary>
    public sealed class GameDataPlayerBuildCheck : IPreprocessBuildWithReport
    {
        /// <summary>使项目资源校验在普通构建回调之前运行。</summary>
        public int callbackOrder => -20000;

        /// <summary>阻止验收代码混入常规构建，并检查目标平台的内置资源。</summary>
        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            string output = report.summary.outputPath.Replace('\\', '/');
            if (output.IndexOf("Temp/HybridCLR/StrippedAOTDllsTempProj/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // HybridCLR 先用临时 Player 生成裁剪后的 AOT DLL；此时正式 YooAsset 内置包尚未构建。
                return;
            }

            GameDataSetup.ValidateLinkerPreservation();
            GameDataSetup.ValidatePlayerResources(report.summary.platform);
        }
    }
}
