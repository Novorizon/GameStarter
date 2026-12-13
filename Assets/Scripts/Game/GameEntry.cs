using System;
using System.Threading;
using System.Threading.Tasks;
using Game.Resource;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>启动场景中的序列化选项，数值与已有场景保持一致。</summary>
    public enum ResourceMode
    {
        Offline = 0,
        Online = 1,
        EditorSimulation = 2
    }

    /// <summary>场景入口：配置并启动发行流程，管理启动界面和服务生命周期。</summary>
    public sealed partial class GameEntry : MonoBehaviour
    {
        private const int OnlineTimeoutSeconds = 120;

        [SerializeField, Tooltip("启动时检查并更新资源。关闭后直接使用客户端内置资源和游戏代码。")]
        private bool enableHotUpdate = true;
        [SerializeField]
        private ResourceMode resourceMode = ResourceMode.Online;
        [SerializeField]
        private bool simulateResourcesInEditor = true;
        [SerializeField, Tooltip("资源独立热更的 CDN 包目录。留空时使用内置资源。")]
        private string resourceCdnUrl;
        [SerializeField, Tooltip("可选的备用 CDN 包目录。留空时使用主地址。")]
        private string fallbackCdnUrl;
        private StartupScreen startupScreen;
        private CancellationTokenSource gameCancellation;
        private bool stopped;
        private Task<HotUpdateResult> startup;
        private Task shutdown = Task.CompletedTask;

        /// <summary>初始化启动服务并开始游戏启动任务。</summary>
        private void Awake()
        {
            transform.SetParent(null, false);
            DontDestroyOnLoad(gameObject);
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (Screen.fullScreen)
            {
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
            }
#endif
            HotUpdateManager.Initialize();
            if (enableHotUpdate)
            {
                startupScreen = StartupScreen.Open();
            }

            startup = StartClientAsync();
        }

        /// <summary>准备 YooAsset 资源后启动 HotGame。</summary>
        private async Task<HotUpdateResult> StartClientAsync()
        {
            using var lifetime = new CancellationTokenSource();
            gameCancellation = lifetime;
            var token = lifetime.Token;
            try
            {
                var result = await PrepareResourcesAsync(token);
                if (token.IsCancellationRequested)
                {
                    result = HotUpdateResult.Cancelled;
                }
                else if (result == HotUpdateResult.Ready)
                {
                    result = await HotUpdateManager.StartHotGameAsync(token);
                }

                startupScreen?.Complete(result);
                return result;
            }
            finally
            {
                gameCancellation = null;
            }
        }

        private async Task<HotUpdateResult> PrepareResourcesAsync(CancellationToken token)
        {
            var mode = GetResourceMode();
            var parameters = CreateResourceParameters(mode);
            if (mode != ResourceMode.Online)
            {
                bool ready = await ResourceManager.InitializeAsync(parameters, token);
                return ready ? HotUpdateResult.Ready : HotUpdateResult.ResourcesUnavailable;
            }

            // 沿用一次在线准备的超时预算，涵盖文件系统挂载、清单和缺失资源下载。
            using var online = CancellationTokenSource.CreateLinkedTokenSource(token);
            online.CancelAfter(TimeSpan.FromSeconds(OnlineTimeoutSeconds));
            if (await ResourceManager.InitializeAsync(parameters, online.Token))
            {
                var update = await HotUpdateManager.HotUpdateAsync(online.Token);
                if (!online.IsCancellationRequested && update != HotUpdateResult.ResourcesUnavailable)
                {
                    return update;
                }
            }

            if (token.IsCancellationRequested)
            {
                return HotUpdateResult.Cancelled;
            }

            // 在线超时不取消整个启动。先等待原生操作结束，再挂载内置包。
            var offline = CreateResourceParameters(ResourceMode.Offline);
            if (!await ResourceManager.ReinitializeAsync(offline, token))
            {
                return HotUpdateResult.ResourcesUnavailable;
            }

            resourceMode = ResourceMode.Offline;
            return HotUpdateResult.Ready;
        }

        private ResourceMode GetResourceMode()
        {
#if UNITY_EDITOR
            if (simulateResourcesInEditor)
            {
                return ResourceMode.EditorSimulation;
            }
#endif
            if (!enableHotUpdate || (resourceMode == ResourceMode.Online && string.IsNullOrWhiteSpace(resourceCdnUrl)))
            {
                return ResourceMode.Offline;
            }
            return resourceMode;
        }

        /// <summary>在项目入口选择文件系统。需要调整 Bundle 加载策略时，在这里配置返回的参数。</summary>
        private YooAsset.InitializeParameters CreateResourceParameters(ResourceMode mode)
        {
            return mode switch
            {
                ResourceMode.Offline => YooAssetsSettings.CreateOfflinePlayModeParameters(),
                ResourceMode.Online => YooAssetsSettings.CreateHostPlayModeParameters(resourceCdnUrl, fallbackCdnUrl),
                ResourceMode.EditorSimulation => YooAssetsSettings.CreateEditorSimulateModeParameters(),
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
        }

        /// <summary>只触发一次游戏关闭，并保存可供外部等待的关闭任务。</summary>
        private void Stop()
        {
            if (stopped)
            {
                return;
            }

            stopped = true;
            try
            {
                startupScreen?.Dispose();
                gameCancellation?.Cancel();
            }
            catch (AggregateException error)
            {
                GameLog.Exception(error);
            }

            startupScreen = null;
            shutdown = ShutdownGameAsync();
        }

        /// <summary>等待启动任务响应取消，再关闭 HotGame 和资源系统。</summary>
        private async Task ShutdownGameAsync()
        {
            try
            {
                if (startup != null)
                {
                    await startup;
                }
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
            }
            finally
            {
                await HotUpdateManager.ShutdownAsync();
            }
        }

        private void OnApplicationPause(bool paused) => HotUpdateManager.NotifyApplicationPause(paused);

        private void OnApplicationFocus(bool focused) => HotUpdateManager.NotifyApplicationFocus(focused);

        /// <summary>主动触发入口退出，并等待 UI 引用归还和资源系统关闭。</summary>
        public Task ShutdownAsync()
        {
            Stop();
            Destroy(gameObject);
            return shutdown;
        }

        /// <summary>Unity 销毁场景入口时终止游戏服务。</summary>
        private void OnDestroy() => Stop();
    }
}
