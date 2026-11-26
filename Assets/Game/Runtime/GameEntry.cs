using System;
using System.Threading;
using System.Threading.Tasks;
using ECS;
using Game.Framework;
using Game.Framework.Audio;
using Game.Framework.Data;
using Game.Framework.Event;
using Game.Framework.HotUpdate;
using Game.Framework.Input;
using Game.Framework.Storage;
using Game.Framework.Timing;
using Game.Resource;
using UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Game
{
    /// <summary>场景入口：配置并启动发行流程，管理启动界面和服务生命周期。</summary>
    public sealed partial class GameEntry : MonoBehaviour
    {
        [SerializeField, Tooltip("启动时检查并更新资源。关闭后直接使用客户端内置资源和游戏代码。")]
        private bool enableHotUpdate = true;
        [SerializeField, Tooltip("资源更新完成后，通过 HybridCLR 加载 HotGame DLL。")]
        private bool enableHotGame = true;
        [SerializeField]
        private ResourceMode resourceMode = ResourceMode.Online;
        [SerializeField]
        private bool simulateResourcesInEditor = true;
        [SerializeField, Tooltip("资源独立热更的 CDN 包目录。留空时使用内置资源。")]
        private string resourceCdnUrl;
        private StartupScreen startupScreen;
        private CancellationTokenSource gameCancellation;
        private bool managersStarted;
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
            if (enableHotUpdate)
            {
                HotUpdateManager.Initialize(resourceCdnUrl);
                startupScreen = StartupScreen.Open();
            }

            startup = StartClientAsync();
        }

        /// <summary>先准备并更新 YooAsset 资源，再根据配置启动普通 Game 或 HotGame。</summary>
        private async Task<HotUpdateResult> StartClientAsync()
        {
            using var lifetime = new CancellationTokenSource();
            gameCancellation = lifetime;
            var token = lifetime.Token;
            ResourceMode startupResourceMode = GetResourceMode();
            bool useHotGame = enableHotUpdate && enableHotGame;
#if UNITY_EDITOR
            useHotGame = false;
#endif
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
                            // 远端不可用时只切换资源来源；是否启动 HotGame 仍由 enableHotGame 决定。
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

                if (useHotGame)
                {
                    startupResult = await HotUpdateManager.StartHotGameAsync(token);
                }
                else
                {
                    startupResult = await StartGameAsync(token);
                }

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

        /// <summary>资源准备完成后，直接初始化编进客户端的普通游戏系统。</summary>
        private async Task<HotUpdateResult> StartGameAsync(CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                return HotUpdateResult.Cancelled;
            }

            try
            {
                if (!InitializeManagers())
                {
                    await ShutdownManagersAsync();
                    return HotUpdateResult.GameCodeUnavailable;
                }

                if (!await GameLogin.OpenAsync(token))
                {
                    await ShutdownManagersAsync();
                    return HotUpdateResult.GameCodeUnavailable;
                }

                Debug.Log("GAME_READY");
                return HotUpdateResult.Ready;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                await ShutdownManagersAsync();
                return HotUpdateResult.GameCodeUnavailable;
            }
        }

        /// <summary>普通游戏装配公共系统；场景由实际业务按需加载，不预先创建场景服务。</summary>
        private bool InitializeManagers()
        {
            managersStarted = true;
            EventManager.Instance.Initialize();
            TimerManager.Instance.Initialize();
            LocalStorage.Initialize();
            var source = Resources.Load<InputActionAsset>("InputActions");
            InputManager.Instance.Initialize(source, source != null ? "Gameplay" : null);
            DataManager.Initialize();
            GameSettings.Initialize();
            if (!UIManager.Initialize(new YooAssetUIAssetLoader()))
            {
                return false;
            }

            return Ecs.Initialize() != null;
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
                Debug.LogException(error);
            }

            startupScreen = null;
            shutdown = ShutdownGameAsync();
        }

        /// <summary>依次关闭本入口拥有的 Manager，以及热更或普通资源系统。</summary>
        private async Task ShutdownGameAsync()
        {
            try
            {
                await ShutdownManagersAsync();

                if (enableHotUpdate)
                {
                    await HotUpdateManager.ShutdownAsync();
                }
                else
                {
                    await ResourceManager.ShutdownAsync();
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
            }
        }

        /// <summary>等待 UI 归还资源后，按启动的相反顺序释放普通游戏 Manager。</summary>
        private async Task ShutdownManagersAsync()
        {
            if (!managersStarted)
            {
                return;
            }

            managersStarted = false;
            await UIManager.ShutdownAsync();
            UIManager.Release();
            WorldManager.Release();
            EntityManager.Release();
            GpuAnimatorManager.Release();
            GameSettings.Shutdown();
            DataManager.Reset();
            AudioManager.Release();
            InputManager.Release();
            LocalStorage.Reset();
            TimerManager.Release();
            EventManager.Release();
        }

        /// <summary>把 Unity 的暂停和恢复通知转发给游戏模块。</summary>
        private void OnApplicationPause(bool paused)
        {
            if (managersStarted)
            {
                if (paused && GameSettings.IsInitialized)
                {
                    GameSettings.Save();
                }
            }
            else
            {
                HotUpdateManager.NotifyApplicationPause(paused);
            }
        }

        /// <summary>把 Unity 的焦点变化通知转发给游戏模块。</summary>
        private void OnApplicationFocus(bool focused)
        {
            if (managersStarted)
            {
                if (!focused && GameSettings.IsInitialized)
                {
                    GameSettings.Save();
                }
            }
            else
            {
                HotUpdateManager.NotifyApplicationFocus(focused);
            }
        }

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
