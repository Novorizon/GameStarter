using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Game;
using Game.Editor;
using Game.Framework.Data;
using UnityEditor;
using UnityEditor.Build;
using YooAsset.Editor;

internal static partial class Program
{
    private static void GameDataScenarios()
    {
        Check("offline HotGame startup publishes decoded YooAsset Tables before reporting Ready", () =>
        {
            ResetEntry();
            var entry = CreateEntry(enableHotUpdate: false);
            Complete(WaitForEntryReadyAsync(entry));
            var tables = DataManager.Get<cfg.Tables>();
            Equal("示例配置", tables.TbExample.Get(1).Name);
            Equal("Second entry", tables.TbExample.Get(2).Name);
            True(StartupReady(entry));
            Equal(1, ManagerContracts.Calls.Count(name => name == "tables"));
            True(ManagerContracts.DataAcquisitions.Contains("Assets/Datas/Luban/tbtdstage.bytes") && ManagerContracts.DataAcquisitions.Contains("Assets/Datas/Luban/tbtdcard.bytes"));
            Equal(15, ManagerContracts.DataAcquisitions.Count);
            Equal(15, ManagerContracts.AssetsReleased);
            Complete(entry.ShutdownAsync());
            True(!DataManager.Initialized);
            ResetEntry();
        });
        Check("hot startup waits for actual table decoding before reporting ready", () =>
        {
            ResetEntry();
            var read = ManagerContracts.LoadDataBytes;
            var pending = new TaskCompletionSource<byte[]>();
            ManagerContracts.LoadDataBytes = (path, token) => path == "Assets/Datas/Luban/tbexample.bytes" ? pending.Task : read(path, token);
            var entry = CreateEntry();
            True(!entry.StartupTask.IsCompleted);
            var ready = WaitForEntryReadyAsync(entry);
            True(!ready.IsCompleted);
            True(!DataManager.TryGet<cfg.Tables>(out _));
            pending.SetResult(File.ReadAllBytes("Assets/Datas/Luban/tbexample.bytes"));
            Complete(ready);
            True(StartupReady(entry));
            Equal(2, DataManager.Get<cfg.Tables>().TbExample.DataList.Count);
            Equal(15, ManagerContracts.AssetsReleased);
            ResetEntry();
        });
        Check("invalid table bytes fail startup without publishing a partial Tables snapshot", () =>
        {
            ResetEntry();
            var read = ManagerContracts.LoadDataBytes;
            ManagerContracts.LoadDataBytes = (path, token) => path == DataManager.DefaultManifestLocation ? read(path, token) : Task.FromResult(Array.Empty<byte>());
            var entry = CreateEntry();
            Throws<InvalidOperationException>(() => Complete(WaitForEntryReadyAsync(entry)));
            True(StartupFailed(entry));
            True(!DataManager.TryGet<cfg.Tables>(out _));
            ResetEntry();
        });
        Check("shutdown during a table load prevents late tables and ready acknowledgement", () =>
        {
            ResetEntry();
            var read = ManagerContracts.LoadDataBytes;
            var pending = new TaskCompletionSource<byte[]>();
            ManagerContracts.LoadDataBytes = (path, token) => path == "Assets/Datas/Luban/tbexample.bytes" ? pending.Task : read(path, token);
            var entry = CreateEntry();
            True(!entry.StartupTask.IsCompleted);
            Task ready = WaitForEntryReadyAsync(entry);
            Complete(entry.ShutdownAsync());
            pending.SetResult(File.ReadAllBytes("Assets/Datas/Luban/tbexample.bytes"));
            Throws<OperationCanceledException>(() => Complete(ready));
            True(!HotUpdateManager.IsInitialized);
            True(!DataManager.Initialized);
            ResetEntry();
        });
        Check("project Player build packages YooAsset first and blocks failed or wrong-target resources", () =>
        {
            string temp = Path.Combine(Path.GetTempPath(), "game-starter-yoo-" + Guid.NewGuid().ToString("N"));
            AssetBundleBuilderHelper.BuiltinRoot = temp;
            var packages = AssetBundleCollectorSettingData.Setting.Packages;
            packages.Clear();
            packages.Add(new AssetBundleCollectorPackage { PackageName = GameResourceBuild.PackageName });
            Game.Framework.HotUpdate.Editor.GameBuild.PlayerBuilds = 0;
            try
            {
                BuiltinBuildPipeline.Fail = true;
                Throws<BuildFailedException>(() => GameResourceBuild.BuildNewPlayer());
                Equal(0, Game.Framework.HotUpdate.Editor.GameBuild.PlayerBuilds);
                BuiltinBuildPipeline.Fail = false;
                GameResourceBuild.BuildNewPlayer();
                Equal(1, Game.Framework.HotUpdate.Editor.GameBuild.PlayerBuilds);
                Equal(GameResourceBuild.PackageName, BuiltinBuildPipeline.Last.PackageName);
                Equal(EBuildinFileCopyOption.ClearAndCopyAll, BuiltinBuildPipeline.Last.BuildinFileCopyOption);
                GameResourceBuild.ValidatePlayerResources(BuildTarget.StandaloneLinux64);
                Throws<BuildFailedException>(() => GameResourceBuild.ValidatePlayerResources(BuildTarget.Android));
                EditorUserBuildSettings.activeBuildTarget = BuildTarget.Android;
                GameResourceBuild.BuildResources();
                GameResourceBuild.ValidatePlayerResources(BuildTarget.Android);
                // StreamingAssets now contains Android bundles; an older Linux stamp must not authorize them.
                Throws<BuildFailedException>(() => GameResourceBuild.ValidatePlayerResources(BuildTarget.StandaloneLinux64));
                File.WriteAllText(Path.Combine(temp, GameResourceBuild.PackageName, GameResourceBuild.PackageName + ".version"), "replaced outside this builder");
                Throws<BuildFailedException>(() => GameResourceBuild.ValidatePlayerResources(BuildTarget.Android));
            }
            finally
            {
                BuiltinBuildPipeline.Fail = false;
                EditorUserBuildSettings.activeBuildTarget = BuildTarget.StandaloneLinux64;
                if (Directory.Exists(temp))
                {
                    Directory.Delete(temp, true);
                }
            }
        });
    }
}
