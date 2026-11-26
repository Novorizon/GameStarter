// Test-only Manager API models. The package implementations and native Unity lifecycle are not replaced in the project.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using Game.Framework;

namespace Game.Resource
{
    public static class ResourceManager
    {
        private static readonly Dictionary<UnityEngine.Object, int> references = new Dictionary<UnityEngine.Object, int>();
        public static Task<UnityEngine.TextAsset> LoadTextAssetAsync(string location) => Task.FromResult(new UnityEngine.TextAsset());
        private sealed class SceneLoader : Game.Framework.Scenes.ISceneLoader
        {
        }

        public static Game.Framework.Scenes.ISceneLoader CreateSceneLoader()
        {
            if (!Initialized)
            {
                throw new InvalidOperationException("Initialize YooAsset before creating the scene loader.");
            }

            return new SceneLoader();
        }
        public static bool Initialized
        {
            get;
            private set;
        }

        public static string PackageVersion { get; private set; }
        public static bool PackageInitialized { get; private set; }
        public static bool IsReady => Initialized;
        public static ResourceMode? LastMode;
        public static RemoteDownloadSetting LastRemoteDownloadSetting;
        public static ResourceDownloadProgress? DownloadProgress { get; private set; }
        private static Task<bool> packageInitializing;
        private static Task<bool> initializing;
        private static int generation;

        private static async Task<bool> InitializePackageAsync(YooAsset.InitializeParameters parameters, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (PackageInitialized)
            {
                return true;
            }

            ManagerContracts.StartupSteps.Add("resources-initialize");
            packageInitializing = ManagerContracts.ResourcePackageInitialization;
            int started = generation;
            bool ready = await Game.Framework.TaskUtil.WaitAsync(packageInitializing, token);
            token.ThrowIfCancellationRequested();
            if (started != generation)
            {
                return false;
            }

            return PackageInitialized = ready;
        }

        public static async Task<bool> InitializeAsync(ResourceMode resourceMode, CancellationToken token = default)
        {
            LastMode = resourceMode;
            token.ThrowIfCancellationRequested();
            if (resourceMode == ResourceMode.Online)
            {
                return true;
            }

            YooAsset.InitializeParameters parameters = resourceMode == ResourceMode.Offline
                ? new YooAsset.OfflinePlayModeParameters()
                : new YooAsset.InitializeParameters();
            if (!await InitializePackageAsync(parameters, token))
            {
                return false;
            }

            return await InitializeContentAsync();
        }

        public static async Task<ResourceDownloadResult> DownloadAsync(RemoteDownloadSetting setting, CancellationToken token = default)
        {
            LastRemoteDownloadSetting = setting;
            token.ThrowIfCancellationRequested();
            if (setting == null || (!string.IsNullOrEmpty(setting.MainUrl) && !Uri.TryCreate(setting.MainUrl, UriKind.Absolute, out _)))
            {
                return new ResourceDownloadResult(ResourceDownloadStatus.Failed);
            }

            YooAsset.InitializeParameters parameters = setting.Parameters ?? new YooAsset.HostPlayModeParameters();
            if (!await InitializePackageAsync(parameters, token))
            {
                return new ResourceDownloadResult(ResourceDownloadStatus.Failed);
            }

            bool ready = await InitializeContentAsync();
            if (token.IsCancellationRequested)
            {
                return new ResourceDownloadResult(ResourceDownloadStatus.Cancelled);
            }

            if (!ready)
            {
                return new ResourceDownloadResult(ResourceDownloadStatus.Failed);
            }

            PackageVersion = setting.PackageVersion ?? "latest";
            DownloadProgress = new ResourceDownloadProgress(1, 1, 1, 1);
            setting.Progress?.Report(DownloadProgress.Value);
            return new ResourceDownloadResult(ResourceDownloadStatus.Downloaded, PackageVersion);
        }

        public static async Task<bool> ResetAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            await ShutdownAsync();
            return true;
        }

        private static async Task<bool> InitializeContentAsync()
        {
            if (Initialized)
            {
                return true;
            }

            ManagerContracts.Calls.Add("resources");
            ManagerContracts.StartupSteps.Add("content-prepare");
            initializing = ManagerContracts.ResourceInitialization;
            int started = generation;
            bool ready = await initializing;
            if (started != generation)
            {
                return false;
            }

            return Initialized = ready;
        }

        public static async Task ShutdownAsync()
        {
            generation++;
            Initialized = false;
            PackageInitialized = false;
            foreach (var pending in new[] { packageInitializing, initializing })
            {
                if (pending != null)
                {
                    try
                    {
                        await pending;
                    }
                    catch
                    {
                    }
                }
            }

            ManagerContracts.Cleanup.Add("resources");
        }

        public static void Dispose()
        {
            _ = ShutdownAsync();
        }

        public static void ResetForTest()
        {
            generation++;
            Initialized = false;
            PackageInitialized = false;
            initializing = null;
            packageInitializing = null;
            LastMode = null;
            LastRemoteDownloadSetting = null;
            DownloadProgress = null;
            PackageVersion = null;
            references.Clear();
        }

        public static async Task<T> LoadAssetAsync<T>(string path, CancellationToken token = default) where T : UnityEngine.Object
        {
            token.ThrowIfCancellationRequested();
            if (!Initialized)
            {
                return null;
            }

            UnityEngine.Object asset;
            if (typeof(T) == typeof(UnityEngine.TextAsset))
            {
                ManagerContracts.DataAcquisitions.Add(path);
                if (path == "Data/Luban/manifest")
                {
                    ManagerContracts.Calls.Add("tables");
                }

                byte[] bytes = await ManagerContracts.LoadDataBytes(path, token);
                token.ThrowIfCancellationRequested();
                asset = new UnityEngine.TextAsset
                {
                    bytes = bytes
                };
            }
            else if (typeof(T) == typeof(UnityEngine.GameObject))
            {
                asset = new UnityEngine.GameObject();
            }
            else
            {
                asset = (UnityEngine.Object)Activator.CreateInstance(typeof(T));
            }

            var result = (T)asset;
            references.TryGetValue(result, out int count);
            references[result] = count + 1;
            return result;
        }

        public static bool Release(UnityEngine.Object asset)
        {
            if (asset == null || !references.TryGetValue(asset, out int count))
            {
                return false;
            }

            if (count == 1)
            {
                references.Remove(asset);
            }
            else
            {
                references[asset] = count - 1;
            }

            ManagerContracts.AssetsReleased++;
            return true;
        }
    }
}

namespace Game.Resource
{
    public static class YooAssetsSettings
    {
        public static YooAsset.InitializeParameters CreateEditorSimulateModeParameters() => new YooAsset.InitializeParameters();
        public static YooAsset.InitializeParameters CreateOfflinePlayModeParameters() => new YooAsset.OfflinePlayModeParameters();
        public static YooAsset.InitializeParameters CreateHostPlayModeParameters(string main, string fallback = null) => new YooAsset.HostPlayModeParameters();
    }
}
