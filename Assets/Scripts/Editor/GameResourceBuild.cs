using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Game.Framework.HotUpdate.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>构建 GameStarter 的 YooAsset 资源包，检查 Player 使用的内置资源。</summary>
    public static class GameResourceBuild
    {
        public const string PackageName = "DefaultPackage";
        private const string LinkerSettingsPath = "Assets/Scripts/Game/Startup/link.xml";
        private const string BuildStamp = "Library/Novorizon/GameStarter/resources.sha256";
        private static readonly string[] RequiredYooAssetLinkerTypes =
        {
            "YooAsset.DefaultBuildinFileSystem",
            "YooAsset.DefaultCacheFileSystem",
            "YooAsset.DefaultWebServerFileSystem",
            "YooAsset.DefaultWebRemoteFileSystem"
        };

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

        /// <summary>构建当前平台的 YooAsset 包，并将产物复制为主包内置资源。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/2. Build Resources")]
        public static void BuildResources()
        {
            BuildResources(true);
        }

        /// <summary>构建当前平台资源。写入内置目录时同时记录构建指纹。</summary>
        public static void BuildResources(bool copyToBuiltin)
        {
            GameBuild.Run(() => TryBuildResources(copyToBuiltin));
        }

        internal static bool TryBuildResources(bool copyToBuiltin)
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("Wait for compilation and leave Play Mode before building resources.");
                return false;
            }

            GameBuild.RestoreCodeResources();
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(value => value.PackageName == PackageName);
            if (GameCodeResources.EnsureCollector(package))
            {
                AssetBundleCollectorSettingData.SaveFile();
            }

            var target = EditorUserBuildSettings.activeBuildTarget;
            var parameters = new BuiltinBuildParameters
            {
                BuildOutputRoot = "Library/Novorizon/YooAssetBuild",
                BuildinFileRoot = AssetBundleBuilderHelper.GetStreamingAssetsRoot(),
                BuildPipeline = EBuildPipeline.BuiltinBuildPipeline.ToString(),
                BuildBundleType = (int)EBuildBundleType.AssetBundle,
                BuildTarget = target,
                PackageName = PackageName,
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
                Debug.LogError("YooAsset resource build failed: " + result.ErrorInfo);
                return false;
            }

            Directory.CreateDirectory("Library/Novorizon/GameStarter");
            GameReleaseBuild.RecordResources(parameters.PackageVersion, result.OutputPackageDirectory);
            if (copyToBuiltin)
            {
                File.WriteAllText(BuildStamp, target + "\n" + BuildFingerprint() + "\n" + BuiltinFingerprint());
            }
            AssetDatabase.Refresh();
            return true;
        }

        /// <summary>先暂存 HybridCLR 代码资源，再构建内置 YooAsset 包和 Player。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/3. Build New Player")]
        public static void BuildNewPlayer()
        {
            GameBuild.BuildNewPlayer();
        }

        /// <summary>基于内置资源包的版本与哈希文件计算指纹。</summary>
        private static string BuiltinFingerprint()
        {
            string package = Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), PackageName);
            return DirectoryFingerprint(
                package,
                file => file.EndsWith(".version", StringComparison.Ordinal)
                    || file.EndsWith(".hash", StringComparison.Ordinal));
        }

        /// <summary>汇总表数据和暂存代码文件的指纹。</summary>
        private static string BuildFingerprint()
        {
            string data = DirectoryFingerprint(
                "Assets/Datas",
                file => file.EndsWith(".json", StringComparison.Ordinal) || file.EndsWith(".bytes", StringComparison.Ordinal));
            string code = DirectoryFingerprint(
                GameCodeResources.Output,
                file => file.EndsWith(".dll.bytes", StringComparison.Ordinal) || Path.GetFileName(file) == "code.json");
            return data + "\n" + code;
        }

        /// <summary>检查内置 YooAsset 资源是否匹配目标平台及当前表和代码构建结果。</summary>
        public static void ValidatePlayerResources(BuildTarget target)
        {
            string package = Path.Combine(AssetBundleBuilderHelper.GetStreamingAssetsRoot(), PackageName);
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

    /// <summary>Unity Player 构建前检查内置资源包和 YooAsset 类型保留设置。</summary>
    public sealed class GameResourceBuildCheck : IPreprocessBuildWithReport
    {
        /// <summary>使项目资源校验在普通构建回调之前运行。</summary>
        public int callbackOrder => -20000;

        /// <summary>检查目标平台的内置资源。</summary>
        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            string output = report.summary.outputPath.Replace('\\', '/');
            if (output.IndexOf("Temp/HybridCLR/StrippedAOTDllsTempProj/", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // HybridCLR 先用临时 Player 生成裁剪后的 AOT DLL；此时正式 YooAsset 内置包尚未构建。
                return;
            }

            GameResourceBuild.ValidateLinkerPreservation();
            GameResourceBuild.ValidatePlayerResources(report.summary.platform);
        }
    }
}
