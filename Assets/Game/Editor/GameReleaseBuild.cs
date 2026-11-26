using System;
using System.IO;
using Game.Framework.HotUpdate.Editor;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>把本工程的 HotGame 构建和 YooAsset 构建接到统一的固定流程。</summary>
    [InitializeOnLoad]
    public static class GameReleaseBuild
    {
        private const string VersionFile = "Library/Novorizon/GameStarter/resource-version.txt";
        private const string DirectoryFile = "Library/Novorizon/GameStarter/resource-directory.txt";

        /// <summary>读取最近一次 YooAsset 构建记录的版本。首次构建前为空。</summary>
        public static string LastResourceVersion => File.Exists(VersionFile) ? File.ReadAllText(VersionFile) : null;

        /// <summary>注册本工程唯一的 HotGame 配置和 YooAsset 内置资源构建入口。</summary>
        static GameReleaseBuild()
        {
            GameBuild.SettingsFactory = CreateBuildSettings;
            GameBuild.BuildBuiltinResources = () => GameDataSetup.BuildResources(true);
        }

        /// <summary>返回本工程确定的代码目录、入口类型和 YooAsset 暂存目录。</summary>
        public static HotGameBuildSettings CreateBuildSettings()
        {
            return new HotGameBuildSettings
            {
                hotUpdateRoot = "Assets/HotUpdate",
                entryAssembly = "Game.HotUpdate",
                entryType = "Game.HotUpdate.HotGame",
                resourceOutput = GameCodeResources.Output
            };
        }

        /// <summary>记录本次 YooAsset 构建版本和输出目录，供 CDN 导出使用。</summary>
        public static void RecordResources(string version, string outputDirectory)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(VersionFile));
            File.WriteAllText(VersionFile, version);
            File.WriteAllText(DirectoryFile, Path.GetFullPath(outputDirectory));
        }

        /// <summary>编译 HotGame、构建完整 YooAsset 更新包，并导出到默认目录。</summary>
        [MenuItem("Tools/Novorizon/GameStarter/4. Export Update")]
        public static void ExportUpdate()
        {
            string output = Path.Combine(
                "Artifacts/Publish/assets",
                HotUpdateReleaseConfiguration.AppId,
                PlatformName(),
                GameDataPaths.PackageName);
            ExportUpdateTo(output);
        }

        /// <summary>把包含普通资源和 HotGame DLL 的同一个 YooAsset 包复制到 CDN 目录。</summary>
        public static void ExportUpdateTo(string outputRoot)
        {
            GameBuild.StageHotGame();
            GameDataSetup.BuildResources(false);
            if (!File.Exists(DirectoryFile))
            {
                throw new InvalidOperationException("YooAsset did not record an update output directory.");
            }

            string source = File.ReadAllText(DirectoryFile);
            string output = Path.GetFullPath(outputRoot);
            CopyDirectory(source, output);
            Debug.Log("HOT_UPDATE_EXPORTED " + output);
        }

        /// <summary>复制 YooAsset 构建产物并保持其相对目录，目标文件允许被新版本覆盖。</summary>
        private static void CopyDirectory(string source, string destination)
        {
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
        }

        /// <summary>把 Unity 构建目标转换成 CDN 使用的稳定目录名。</summary>
        private static string PlatformName()
        {
            switch (EditorUserBuildSettings.activeBuildTarget)
            {
                case BuildTarget.StandaloneWindows64:
                    return "windows-x64";
                case BuildTarget.Android:
                    return "android-arm64";
                case BuildTarget.iOS:
                    return "ios-arm64";
                default:
                    throw new InvalidOperationException("Choose Windows x64, Android or iOS before exporting an update.");
            }
        }
    }
}
