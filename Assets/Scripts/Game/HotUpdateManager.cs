using System;
#if !UNITY_EDITOR && !GAME_COMPILED_HOTGAME
using System.Collections.Generic;
#endif
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using Game.Framework.HotUpdate;
using Game.Resource;
using Game.Framework.UI;
using UnityEngine;
using GameLog = Game.Framework.Logger;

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
                GameLog.Exception(error);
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

        /// <summary>启动 HotGame。使用已编译的入口或从 YooAsset 读取代码后启动。</summary>
        public static async Task<HotUpdateResult> StartHotGameAsync(CancellationToken token = default)
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            startupCancellation = lifetime;
            HotUpdateResult result;
            try
            {
                StartupMessage = "载入游戏代码";
                Progress = .86f;
#if UNITY_EDITOR || GAME_COMPILED_HOTGAME
                var started = await HotGameLoader.StartCompiledAsync(HotGameCodeLayout.EntryType, token: lifetime.Token);
                result = GetGameStartupResult(started, lifetime.Token);
#else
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
                        result = GetGameStartupResult(started, lifetime.Token);
                    }
                }
#endif
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
            {
                result = HotUpdateResult.Cancelled;
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                result = HotUpdateResult.GameCodeUnavailable;
            }
            finally
            {
                startupCancellation = null;
            }

            SetStartupResult(result);
            return result;
        }

        private static HotUpdateResult GetGameStartupResult(IGame started, CancellationToken token)
        {
            if (started == null)
            {
                return token.IsCancellationRequested ? HotUpdateResult.Cancelled : HotUpdateResult.GameCodeUnavailable;
            }

            game = started;
            return HotUpdateResult.Ready;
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

#if !UNITY_EDITOR && !GAME_COMPILED_HOTGAME
        /// <summary>读取固定地址中的 HotGame 代码清单，并归还资源引用。</summary>
        private static async Task<HotGameCodeLayout> ReadCodeLayoutAsync(CancellationToken token)
        {
            var asset = await ResourceManager.LoadAssetAsync<TextAsset>(HotGameCodeLayout.Address, token);
            if (asset == null)
            {
                GameLog.Error("HotGame code layout is unavailable: " + HotGameCodeLayout.Address);
                return null;
            }

            try
            {
                var layout = JsonUtility.FromJson<HotGameCodeLayout>(asset.text);
                if (layout == null || string.IsNullOrWhiteSpace(layout.entryType)
                    || layout.aotMetadata == null || layout.assemblies == null || layout.assemblies.Length == 0)
                {
                    GameLog.Error("HotGame code layout is invalid.");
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

#endif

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
                GameLog.Info("GAME_STARTER_READY");
            }
            else
            {
                if (result != HotUpdateResult.Cancelled)
                {
                    StartupMessage = result == HotUpdateResult.ResourcesUnavailable
                        ? "游戏资源不可用，请检查安装后重新启动。"
                        : "游戏代码启动失败，请重新启动。";
                    GameLog.Error("Game startup failed (" + result + "). " + StartupMessage);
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
                GameLog.Exception(error);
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
                GameLog.Exception(error);
            }

            ShutdownGame(current);
            UIManager.Release();
            try
            {
                await ResourceManager.ShutdownAsync();
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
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
                GameLog.Exception(error);
            }
        }

        /// <summary>将应用暂停或恢复通知转发给已启动的游戏。</summary>
        public static void NotifyApplicationPause(bool paused)
        {
            if (!disposed && game is IGameApplicationEvents events)
            {
                try
                {
                    events.OnApplicationPause(paused);
                }
                catch (Exception error)
                {
                    GameLog.Exception(error);
                }
            }
        }

        /// <summary>将应用焦点变化通知转发给已启动的游戏。</summary>
        public static void NotifyApplicationFocus(bool focused)
        {
            if (!disposed && game is IGameApplicationEvents events)
            {
                try
                {
                    events.OnApplicationFocus(focused);
                }
                catch (Exception error)
                {
                    GameLog.Exception(error);
                }
            }
        }
    }
}
