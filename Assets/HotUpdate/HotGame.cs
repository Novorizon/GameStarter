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
using UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;

namespace Game.HotUpdate
{
    /// <summary>HybridCLR 代码热更入口：初始化通用游戏系统，不绑定具体业务流程。</summary>
    [Preserve]
    public sealed class HotGame : IGame, IGameApplicationEvents
    {
        private const string Version = "1.0.2";
        private IGameHost host;
        private bool stopped;
        private bool managersStarted;

        /// <summary>初始化热更代码使用的通用系统，并向主包报告 HotGame 已就绪。</summary>
        public async Task InitializeAsync(IGameHost gameHost, CancellationToken token)
        {
            if (gameHost == null)
            {
                Debug.LogWarning("HotGame requires a game host.");
                return;
            }

            if (stopped || token.IsCancellationRequested)
            {
                return;
            }

            host = gameHost;
            try
            {
                if (!InitializeManagers())
                {
                    Shutdown();
                    return;
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Shutdown();
                return;
            }

            if (stopped || token.IsCancellationRequested)
            {
                Shutdown();
                return;
            }

            if (!await GameLogin.OpenAsync(token))
            {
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
            if (managersStarted)
            {
                managersStarted = false;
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
    }
}
