using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using Game.Framework.HotUpdate;
using Game.Resource;
using UI;
using UnityEngine;

namespace Game
{
    /// <summary>表示资源准备及游戏代码启动的最终结果。</summary>
    public enum HotUpdateResult
    {
        Ready,
        Cancelled,
        ResourcesUnavailable,
        GameCodeUnavailable
    }

    /// <summary>按固定流程更新一个 YooAsset 资源版本，并在需要时启动 HotGame。</summary>
    public static class HotUpdateManager
    {
        private const int DownloadTimeoutSeconds = 120;

        private static string resourceCdnUrl;
        private static bool initialized;
        private static bool disposed = true;
        private static HotUpdateResult? startupResult;
        private static CancellationTokenSource startupCancellation;
        private static IGame game;
        private static Task shutdown = Task.CompletedTask;

#if UNITY_EDITOR
        /// <summary>关闭 Domain Reload 时清除上一轮 Play 留下的静态启动状态。</summary>
        static HotUpdateManager()
        {
            EditorStaticReset.Register(ResetForPlay);
        }
#endif

        /// <summary>当前 YooAsset 版本的累计下载数据。</summary>
        public static ResourceDownloadProgress DownloadProgress => ResourceManager.DownloadProgress ?? default;

        /// <summary>启动画面显示的当前步骤或最终失败原因。</summary>
        public static string StartupMessage { get; private set; } = "初始化资源系统";

        /// <summary>整个启动流程的阶段进度，取值范围为零到一。</summary>
        public static float Progress { get; private set; } = .03f;

        /// <summary>热更入口是否已经完成本次生命周期初始化。</summary>
        public static bool IsInitialized => initialized;

        /// <summary>保存本次启动使用的 CDN 地址并重置进度。</summary>
        public static void Initialize(string resourceCdnUrl = null)
        {
            if (initialized)
            {
                return;
            }

            initialized = true;
            disposed = false;
            HotUpdateManager.resourceCdnUrl = resourceCdnUrl?.Trim();
            startupResult = null;
            startupCancellation = null;
            game = null;
            StartupMessage = "初始化资源系统";
            Progress = .03f;
        }

        /// <summary>让 YooAsset 检查并下载当前 Package 缺少的全部资源。</summary>
        public static async Task<HotUpdateResult> HotUpdateAsync(CancellationToken token = default)
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            startupCancellation = lifetime;
            HotUpdateResult result;
            try
            {
                result = await UpdateResourcesInternalAsync(lifetime.Token);
                if (lifetime.IsCancellationRequested)
                {
                    result = HotUpdateResult.Cancelled;
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                result = HotUpdateResult.Cancelled;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                result = HotUpdateResult.ResourcesUnavailable;
            }
            finally
            {
                startupCancellation = null;
            }

            if (result == HotUpdateResult.Ready)
            {
                StartupMessage = "资源准备完成";
                Progress = .80f;
            }
            else if (result == HotUpdateResult.ResourcesUnavailable)
            {
                StartupMessage = "远程资源不可用，准备内置资源";
            }

            return result;
        }

        /// <summary>从固定 YooAsset 地址读取代码清单、AOT 元数据和 DLL，然后启动 HotGame。</summary>
        public static async Task<HotUpdateResult> StartHotGameAsync(CancellationToken token = default)
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            startupCancellation = lifetime;
            HotUpdateResult result;
            try
            {
                StartupMessage = "载入游戏代码";
                Progress = .86f;
                var layout = await ReadCodeLayoutAsync(lifetime.Token);
                if (layout == null)
                {
                    result = lifetime.IsCancellationRequested ? HotUpdateResult.Cancelled : HotUpdateResult.GameCodeUnavailable;
                }
                else
                {
                    byte[][] aotMetadata = await LoadCodeBytesAsync(layout.aotMetadata, lifetime.Token);
                    byte[][] assemblies = await LoadCodeBytesAsync(layout.assemblies, lifetime.Token);
                    if (aotMetadata == null || assemblies == null)
                    {
                        result = lifetime.IsCancellationRequested ? HotUpdateResult.Cancelled : HotUpdateResult.GameCodeUnavailable;
                    }
                    else
                    {
                        var started = await HotGameLoader.LoadAndStartAsync(aotMetadata, assemblies, layout.entryType, token: lifetime.Token);
                        if (started == null)
                        {
                            result = lifetime.IsCancellationRequested ? HotUpdateResult.Cancelled : HotUpdateResult.GameCodeUnavailable;
                        }
                        else
                        {
                            game = started;
                            result = HotUpdateResult.Ready;
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                result = HotUpdateResult.Cancelled;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                result = HotUpdateResult.GameCodeUnavailable;
            }
            finally
            {
                startupCancellation = null;
            }

            SetStartupResult(result);
            return result;
        }

        /// <summary>供启动画面读取当前进度和提示。</summary>
        public static StartupSnapshot ReadStartup()
        {
            var download = DownloadProgress;
            return new StartupSnapshot
            {
                Fraction = Progress,
                Message = StartupMessage,
                Downloading = !startupResult.HasValue && download.TotalBytes > download.CompletedBytes,
                CompletedBytes = download.CompletedBytes,
                TotalBytes = download.TotalBytes
            };
        }

        /// <summary>检查远端资源并返回结果；资源来源切换由 GameEntry 决定。</summary>
        private static async Task<HotUpdateResult> UpdateResourcesInternalAsync(CancellationToken token)
        {
            if (ResourceManager.IsReady)
            {
                return HotUpdateResult.Ready;
            }

            if (string.IsNullOrEmpty(resourceCdnUrl))
            {
                return HotUpdateResult.ResourcesUnavailable;
            }

            using var download = CancellationTokenSource.CreateLinkedTokenSource(token);
            download.CancelAfter(TimeSpan.FromSeconds(DownloadTimeoutSeconds));
            var result = await DownloadResourcesAsync(resourceCdnUrl, download.Token);
            if (token.IsCancellationRequested)
            {
                return HotUpdateResult.Cancelled;
            }

            return result == HotUpdateResult.Cancelled ? HotUpdateResult.ResourcesUnavailable : result;
        }

        /// <summary>调用 YooAsset 下载远端 Manifest 中缺少的全部资源。</summary>
        private static async Task<HotUpdateResult> DownloadResourcesAsync(string url, CancellationToken token)
        {
            StartupMessage = "准备游戏资源";
            Progress = .20f;
            var result = await ResourceManager.DownloadAsync(new RemoteDownloadSetting
            {
                MainUrl = url,
                Progress = new Progress<ResourceDownloadProgress>(ReportProgress)
            }, token);
            if (result.IsReady)
            {
                return HotUpdateResult.Ready;
            }

            if (token.IsCancellationRequested || result.Status == ResourceDownloadStatus.Cancelled)
            {
                return HotUpdateResult.Cancelled;
            }

            return HotUpdateResult.ResourcesUnavailable;
        }

        /// <summary>读取固定地址中的 HotGame 代码清单，并归还资源引用。</summary>
        private static async Task<HotGameCodeLayout> ReadCodeLayoutAsync(CancellationToken token)
        {
            var asset = await ResourceManager.LoadAssetAsync<TextAsset>(HotGameCodeLayout.Address, token);
            if (asset == null)
            {
                Debug.LogError("HotGame code layout is unavailable: " + HotGameCodeLayout.Address);
                return null;
            }

            try
            {
                var layout = JsonUtility.FromJson<HotGameCodeLayout>(asset.text);
                if (layout == null || string.IsNullOrWhiteSpace(layout.entryType)
                    || layout.aotMetadata == null || layout.assemblies == null || layout.assemblies.Length == 0)
                {
                    Debug.LogError("HotGame code layout is invalid.");
                    return null;
                }

                return layout;
            }
            finally
            {
                ResourceManager.Release(asset);
            }
        }

        /// <summary>按清单顺序读取代码资源字节，并逐个归还资源引用。</summary>
        private static async Task<byte[][]> LoadCodeBytesAsync(IReadOnlyList<string> locations, CancellationToken token)
        {
            if (locations == null)
            {
                return null;
            }

            var bytes = new byte[locations.Count][];
            for (int index = 0; index < locations.Count; index++)
            {
                var asset = await ResourceManager.LoadAssetAsync<TextAsset>(locations[index], token);
                if (asset == null)
                {
                    return null;
                }

                try
                {
                    bytes[index] = asset.bytes;
                }
                finally
                {
                    ResourceManager.Release(asset);
                }
            }

            return bytes;
        }

        /// <summary>接收 YooAsset 下载进度，供启动画面显示。</summary>
        private static void ReportProgress(ResourceDownloadProgress value)
        {
            if (disposed || startupResult.HasValue || value.TotalCount == 0 || Progress >= .80f)
            {
                return;
            }

            StartupMessage = "更新资源 " + value.CompletedCount + "/" + value.TotalCount;
            Progress = .20f + .55f * value.Fraction;
        }

        /// <summary>保存最终启动状态，并在失败时停止本次流程。</summary>
        private static void SetStartupResult(HotUpdateResult result)
        {
            if (result == HotUpdateResult.Ready)
            {
                StartupMessage = "准备完成";
                Progress = 1;
                Debug.Log("GAME_STARTER_READY");
            }
            else
            {
                if (result != HotUpdateResult.Cancelled)
                {
                    StartupMessage = result == HotUpdateResult.ResourcesUnavailable
                        ? "游戏资源不可用，请检查安装后重新启动。"
                        : "游戏代码启动失败，请重新启动。";
                    Debug.LogError("Game startup failed (" + result + "). " + StartupMessage);
                }

                Stop();
            }

            startupResult = result;
        }

        /// <summary>取消启动，关闭游戏并释放资源系统。</summary>
        private static void Stop()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            try
            {
                startupCancellation?.Cancel();
            }
            catch (AggregateException error)
            {
                Debug.LogException(error);
            }

            var current = game;
            game = null;
            shutdown = ShutdownHotGameAsync(current);
            initialized = false;
        }

        /// <summary>触发关闭并等待窗口引用和资源包清理完成，供入口按依赖顺序退出。</summary>
        public static Task ShutdownAsync()
        {
            Stop();
            return shutdown;
        }

        /// <summary>等待 UI 完全关闭，再依次关闭 HotGame 和资源系统。</summary>
        private static async Task ShutdownHotGameAsync(IGame current)
        {
            try
            {
                await UIManager.ShutdownAsync();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }

            ShutdownGame(current);
            UIManager.Release();
            try
            {
                await ResourceManager.ShutdownAsync();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        /// <summary>关闭游戏。清理失败只记录，不阻止资源释放。</summary>
        private static void ShutdownGame(IGame current)
        {
            try
            {
                current?.Shutdown();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        /// <summary>将应用暂停或恢复通知转发给已启动的游戏。</summary>
        public static void NotifyApplicationPause(bool paused)
        {
            if (!disposed && game is IGameApplicationEvents events)
            {
                events.OnApplicationPause(paused);
            }
        }

        /// <summary>将应用焦点变化通知转发给已启动的游戏。</summary>
        public static void NotifyApplicationFocus(bool focused)
        {
            if (!disposed && game is IGameApplicationEvents events)
            {
                events.OnApplicationFocus(focused);
            }
        }

#if UNITY_EDITOR
        /// <summary>结束上一轮游戏代码并恢复静态字段声明的初始值；资源系统由 ResourceManager 自己重置。</summary>
        private static void ResetForPlay()
        {
            try
            {
                startupCancellation?.Cancel();
            }
            catch (AggregateException error)
            {
                Debug.LogException(error);
            }

            ShutdownGame(game);
            resourceCdnUrl = null;
            initialized = false;
            disposed = true;
            startupResult = null;
            startupCancellation = null;
            game = null;
            shutdown = Task.CompletedTask;
            StartupMessage = "初始化资源系统";
            Progress = .03f;
        }
#endif
    }
}
