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
using Game.Framework.Network;
using Game.Framework.Payments;
using Game.Framework.Storage;
using Game.Framework.Timing;
using Game.Framework.UI;
using Game.PlatformServices;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;
using GameLog = Game.Framework.Logger;

namespace Game.HotUpdate
{
    /// <summary>HybridCLR 代码热更入口：初始化通用游戏系统，不绑定具体业务流程。</summary>
    [Preserve]
    public sealed partial class HotGame : IGame, IGameApplicationEvents
    {
        private const string Version = "1.0.2";
        private IGameHost host;
        private bool stopped;
        private bool managersStarted;

        partial void StartAdjust();
        partial void StopAdjust();

        /// <summary>初始化热更代码使用的通用系统，并向主包报告 HotGame 已就绪。</summary>
        public async Task InitializeAsync(IGameHost gameHost, CancellationToken token)
        {
            if (gameHost == null)
            {
                GameLog.Warn("HotGame requires a game host.");
                return;
            }

            if (host != null || stopped || token.IsCancellationRequested)
            {
                return;
            }

            host = gameHost;
            try
            {
                if (!InitializeManagers() || !InitializeNetwork())
                {
                    Shutdown();
                    return;
                }

                if (!await GameLogin.OpenAsync(token) || stopped || token.IsCancellationRequested)
                {
                    Shutdown();
                    return;
                }

                PlatformServiceManagers.Initialize(token);
                StartAdjust();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                Shutdown();
                return;
            }
            catch (Exception error)
            {
                GameLog.Exception(error);
                Shutdown();
                return;
            }

            host.Log("HOT_GAME_READY " + Version);
            host.ReportReady(Version);
        }

        /// <summary>装配公共系统；场景由实际业务按需加载，不预先创建场景服务。</summary>
        private bool InitializeManagers()
        {
            managersStarted = true;
            TimerManager.Instance.Initialize();
            LocalStorage.Initialize();
            var source = Resources.Load<InputActionAsset>("InputActions");
            InputManager.Instance.Initialize(source, source != null ? "Gameplay" : null);
            DataManager.Initialize();
            GameSettings.Initialize();
            SubscribeSpriteAtlases();
            if (!UIManager.Initialize(new YooAssetUIAssetLoader()))
            {
                return false;
            }

            return Ecs.Initialize() != null;
        }

        /// <summary>登录页打开前装配网络。未配置服务器时仍可使用本地档案，建立连接由登录流程负责。</summary>
        private static bool InitializeNetwork()
        {
            // 联调密钥由启动进程注入。没有密钥时保留离线模式，不能降级到明文。
            string key = Environment.GetEnvironmentVariable("GAMESTARTER_SERVER_AES_KEY_BASE64");
            if (string.IsNullOrWhiteSpace(key))
            {
                return true;
            }

            if (!NetworkManager.Initialize(CreateNetworkConfig(key)))
            {
                return false;
            }

            NetworkHandlers.Register();
            return true;
        }

        /// <summary>应用进入暂停时保存已初始化的游戏设置。</summary>
        public void OnApplicationPause(bool paused)
        {
            if (paused && GameSettings.IsInitialized)
            {
                GameSettings.Save();
            }
        }

        /// <summary>应用失去焦点时保存已初始化的游戏设置。</summary>
        public void OnApplicationFocus(bool focused)
        {
            if (!focused && GameSettings.IsInitialized)
            {
                GameSettings.Save();
            }
        }

        /// <summary>释放 HotGame 初始化的通用系统；UI 和资源系统由主包 HotUpdateManager 按异步顺序关闭。</summary>
        public void Shutdown()
        {
            if (stopped)
            {
                return;
            }

            stopped = true;
            ReleaseSpriteAtlases();
            IapManager.Release();
            NetworkManager.Release();
            if (managersStarted)
            {
                managersStarted = false;
                StopAdjust();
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

            host?.Log("HOT_GAME_STOPPED");
            host = null;
        }

#if ENABLE_ADJUST && (UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS)
        /// <summary>当前热更游戏持有的归因服务。未配置时为空。</summary>
        public static Game.PlatformServices.Adjust.AdjustManager Attribution { get; private set; }

        partial void StartAdjust() => Attribution = Game.PlatformServices.Adjust.AdjustManager.Create();

        partial void StopAdjust()
        {
            Attribution?.Dispose();
            Attribution = null;
        }
#endif
    }
}
