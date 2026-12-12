using System;
using System.Threading;
using System.Threading.Tasks;
using Game.Resource;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>场景入口：配置并启动发行流程，管理启动界面和服务生命周期。</summary>
    public sealed partial class GameEntry : MonoBehaviour
    {
        [SerializeField, Tooltip("启动时检查并更新资源。关闭后直接使用客户端内置资源和游戏代码。")]
        private bool enableHotUpdate = true;
        [SerializeField]
        private ResourceMode resourceMode = ResourceMode.Online;
        [SerializeField]
        private bool simulateResourcesInEditor = true;
        [SerializeField, Tooltip("资源独立热更的 CDN 包目录。留空时使用内置资源。")]
        private string resourceCdnUrl;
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
            HotUpdateManager.Initialize(resourceCdnUrl);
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
            ResourceMode startupResourceMode = GetResourceMode();
            try
            {
                bool result = await ResourceManager.InitializeAsync(startupResourceMode, token);
                if (!result)
                {
                    var failure = token.IsCancellationRequested ? HotUpdateResult.Cancelled : HotUpdateResult.ResourcesUnavailable;
                    startupScreen?.Complete(failure);
                    return failure;
                }

                HotUpdateResult startupResult;
                if (enableHotUpdate)
                {
                    startupResult = await HotUpdateManager.HotUpdateAsync(token);
                    if (startupResult == HotUpdateResult.ResourcesUnavailable)
                    {
                        bool builtInResourcesReady = await ResourceManager.ReinitializeAsync(ResourceMode.Offline, token);
                        if (builtInResourcesReady)
                        {
                            // 内置资源包也包含 HotGame 的代码清单和 DLL。
                            resourceMode = ResourceMode.Offline;
                            startupResult = HotUpdateResult.Ready;
                        }
                        else if (token.IsCancellationRequested)
                        {
                            startupResult = HotUpdateResult.Cancelled;
                        }
                    }
                }
                else
                {
                    startupResult = HotUpdateResult.Ready;
                }

                if (startupResult != HotUpdateResult.Ready)
                {
                    startupScreen?.Complete(startupResult);
                    return startupResult;
                }

                startupResult = await HotUpdateManager.StartHotGameAsync(token);

                startupScreen?.Complete(startupResult);
                return startupResult;
            }
            finally
            {
                gameCancellation = null;
            }
        }

        /// <summary>根据运行环境和 HotUpdate 开关确定 ResourceManager 使用的资源模式。</summary>
        private ResourceMode GetResourceMode()
        {
#if UNITY_EDITOR
            if (simulateResourcesInEditor)
            {
                return ResourceMode.EditorSimulation;
            }
#endif
            if (enableHotUpdate)
            {
                return resourceMode;
            }

            return ResourceMode.Offline;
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
