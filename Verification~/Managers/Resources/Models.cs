// Test-only Manager API models. The package implementations and native Unity lifecycle are not replaced in the project.
using System;
using System.Threading.Tasks;
using System.Threading;
using Game.Framework;

namespace Game.Resource
{
    public sealed class Asset<T> : IDisposable where T : UnityEngine.Object
    {
        internal Asset(T value) => Value = value;
        public T Value { get; private set; }

        public void Dispose()
        {
            if (Value != null)
            {
                Value = null;
                ManagerContracts.AssetsReleased++;
            }
        }
    }

    public static class ResourceManager
    {
        public static Task<Asset<UnityEngine.TextAsset>> LoadTextAssetAsync(string location) => LoadAssetAsync<UnityEngine.TextAsset>(location);
        private static bool packageInitialized;
        public static bool IsReady { get; private set; }
        public static string PackageVersion { get; private set; }
        public static YooAsset.InitializeParameters LastParameters;
        public static RemoteDownloadSetting LastRemoteDownloadSetting;
        public static ResourceDownloadProgress? DownloadProgress { get; private set; }
        private static Task<bool> packageInitializing;
        private static Task<bool> initializing;
        private static int generation;

        public static async Task<bool> InitializeAsync(YooAsset.InitializeParameters parameters, CancellationToken token = default)
        {
            if (parameters == null || token.IsCancellationRequested)
            {
                return false;
            }

            LastParameters = parameters;
            ManagerContracts.StartupSteps.Add("resources-initialize");
            packageInitializing = ManagerContracts.ResourcePackageInitialization;
            int started = generation;
            bool ready = await Game.Framework.TaskUtil.WaitAsync(packageInitializing, token);
            token.ThrowIfCancellationRequested();
            if (started != generation)
            {
                return false;
            }

            packageInitialized = ready;
            if (!ready || parameters is YooAsset.HostPlayModeParameters)
            {
                return ready;
            }
            return await InitializeContentAsync();
        }

        public static async Task<ResourceDownloadResult> DownloadAsync(RemoteDownloadSetting setting, CancellationToken token = default)
        {
            LastRemoteDownloadSetting = setting;
            token.ThrowIfCancellationRequested();
            if (setting == null || !packageInitialized || LastParameters is not YooAsset.HostPlayModeParameters)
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

        public static async Task<bool> ReinitializeAsync(YooAsset.InitializeParameters parameters, CancellationToken token = default)
        {
            if (parameters == null || !await ResetAsync(token))
            {
                return false;
            }
            return await InitializeAsync(parameters, token);
        }

        private static async Task<bool> InitializeContentAsync()
        {
            if (IsReady)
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

            return IsReady = ready;
        }

        public static async Task<bool> ShutdownAsync()
        {
            generation++;
            IsReady = false;
            packageInitialized = false;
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
            return true;
        }

        public static void Dispose()
        {
            _ = ShutdownAsync();
        }

        public static void ResetForTest()
        {
            generation++;
            IsReady = false;
            packageInitialized = false;
            initializing = null;
            packageInitializing = null;
            LastParameters = null;
            LastRemoteDownloadSetting = null;
            DownloadProgress = null;
            PackageVersion = null;
        }

        public static async Task<Asset<T>> LoadAssetAsync<T>(string path, CancellationToken token = default) where T : UnityEngine.Object
        {
            token.ThrowIfCancellationRequested();
            if (!IsReady)
            {
                return null;
            }

            UnityEngine.Object asset;
            if (typeof(T) == typeof(UnityEngine.TextAsset))
            {
                ManagerContracts.DataAcquisitions.Add(path);
                if (path == "Assets/Datas/Luban/manifest.json")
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

            return new Asset<T>((T)asset);
        }
    }
}

namespace Game.Resource
{
    public static class YooAssetsSettings
    {
        public static YooAsset.InitializeParameters CreateEditorSimulateModeParameters() => new YooAsset.InitializeParameters();
        public static YooAsset.InitializeParameters CreateOfflinePlayModeParameters() => new YooAsset.OfflinePlayModeParameters();
        public static YooAsset.InitializeParameters CreateHostPlayModeParameters(string mainUrl, string fallbackUrl = null)
        {
            if (!IsRemoteUrl(mainUrl) || (!string.IsNullOrWhiteSpace(fallbackUrl) && !IsRemoteUrl(fallbackUrl)))
            {
                return null;
            }
            return new YooAsset.HostPlayModeParameters();
        }

        private static bool IsRemoteUrl(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
