using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using NativeSceneManager = UnityEngine.SceneManagement.SceneManager;

namespace Game.Framework.Scenes
{
    /// <summary>串行加载和卸载随 Player 构建、已在 Unity Build Settings 启用的场景。</summary>
    /// <remarks>
    /// 适用于游戏运行中主动切换的内置关卡或界面场景。加载成功后可激活场景，并记录由本管理器加载的场景。
    /// YooAsset 场景由 ResourceManager 加载和卸载。取消等待时，已开始的 Unity 加载会继续完成。
    /// </remarks>
    public sealed class SceneManager : Singleton<SceneManager>, IDisposable
    {
        private static class SceneOperations
        {
            // 切换管理器后，新请求仍须等待旧实例的原生操作完成。
            internal static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        }
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly Dictionary<int, Scene> loaded = new Dictionary<int, Scene>();
        private bool initialized;
        private bool disposed;
        public int LoadedCount => loaded.Count;
        public bool Initialized => initialized && !disposed;

        public event Action<Scene> Loaded;
        public event Action<Scene> Unloaded;
        /// <summary>登记 Unity 场景卸载通知。</summary>
        public override void Initialize()
        {
            MainThread();
            if (initialized)
            {
                return;
            }

            initialized = true;
            NativeSceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        /// <summary>按 Build Settings 中的场景名称或路径加载场景。</summary>
        public Task<Scene> LoadAsync(string location, LoadSceneMode mode = LoadSceneMode.Single, bool setActive = true, IProgress<float> progress = null, CancellationToken token = default)
        {
            Ready();
            if (string.IsNullOrWhiteSpace(location))
            {
                throw new ArgumentException("Scene location is required.", nameof(location));
            }

            if (mode != LoadSceneMode.Single && mode != LoadSceneMode.Additive)
            {
                throw new ArgumentOutOfRangeException(nameof(mode));
            }

            token.ThrowIfCancellationRequested();
            return WaitForLoadAsync(location, mode, setActive, progress, token);
        }

        /// <summary>异步等待 ForLoad。</summary>
        private async Task<Scene> WaitForLoadAsync(string location, LoadSceneMode mode, bool setActive, IProgress<float> progress, CancellationToken token)
        {
            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
            {
                return await TaskUtil.WaitAsync(LoadCoreAsync(location, mode, setActive, progress, cancellation.Token), cancellation.Token);
            }
        }

        /// <summary>异步加载场景管理器。</summary>
        private async Task<Scene> LoadCoreAsync(string location, LoadSceneMode mode, bool setActive, IProgress<float> progress, CancellationToken token)
        {
            await SceneOperations.Gate.WaitAsync(token);
            try
            {
                Ready();
                token.ThrowIfCancellationRequested();
                // 操作开始以后不再取消底层 Task，避免下一次加载与未完成的加载交错。
                var scene = await LoadBuiltInAsync(location, mode, progress);
                if (disposed)
                {
                    throw new OperationCanceledException("Scene manager was disposed during loading.");
                }

                if (!scene.IsValid() || !scene.isLoaded)
                {
                    Logger.Warn("Scene loader did not load scene: " + location);
                    return default;
                }

                if (mode == LoadSceneMode.Single)
                {
                    loaded.Clear();
                }

                loaded[scene.handle] = scene;
                if (setActive && !NativeSceneManager.SetActiveScene(scene))
                {
                    throw new InvalidOperationException("Cannot activate scene: " + scene.name);
                }

                Notify(Loaded, scene);
                return scene;
            }
            finally
            {
                SceneOperations.Gate.Release();
            }
        }

        /// <summary>卸载由本管理器加载并记录的内置场景。</summary>
        public Task UnloadAsync(Scene scene, CancellationToken token = default)
        {
            Ready();
            token.ThrowIfCancellationRequested();
            return WaitForUnloadAsync(scene, token);
        }

        /// <summary>异步等待 ForUnload。</summary>
        private async Task WaitForUnloadAsync(Scene scene, CancellationToken token)
        {
            using (var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token))
            {
                await TaskUtil.WaitAsync(UnloadCoreAsync(scene, cancellation.Token), cancellation.Token);
            }
        }

        /// <summary>异步卸载场景管理器。</summary>
        private async Task UnloadCoreAsync(Scene scene, CancellationToken token)
        {
            await SceneOperations.Gate.WaitAsync(token);
            try
            {
                Ready();
                token.ThrowIfCancellationRequested();
                if (!loaded.ContainsKey(scene.handle))
                {
                    throw new InvalidOperationException("Scene is not owned by this manager.");
                }

                await UnloadBuiltInAsync(scene);
                if (!disposed && (!scene.IsValid() || !scene.isLoaded))
                {
                    // 原生场景已卸载时，补齐未收到的通知。卸载失败时保留已加载记录。
                    OnSceneUnloaded(scene);
                }
            }
            finally
            {
                SceneOperations.Gate.Release();
            }
        }

        private static async Task<Scene> LoadBuiltInAsync(string location, LoadSceneMode mode, IProgress<float> progress)
        {
            var previous = new HashSet<int>();
            for (int i = 0; i < NativeSceneManager.sceneCount; i++)
            {
                previous.Add(NativeSceneManager.GetSceneAt(i).handle);
            }

            var operation = NativeSceneManager.LoadSceneAsync(location, mode);
            if (operation == null)
            {
                throw new InvalidOperationException("Cannot load scene: " + location);
            }

            await WaitAsync(operation, progress);
            string expectedName = Path.GetFileNameWithoutExtension(location);
            for (int i = 0; i < NativeSceneManager.sceneCount; i++)
            {
                var scene = NativeSceneManager.GetSceneAt(i);
                if (!previous.Contains(scene.handle) && scene.isLoaded && (scene.path == location || scene.name == location || scene.name == expectedName))
                {
                    return scene;
                }
            }

            throw new InvalidOperationException("Loaded scene was not found: " + location);
        }

        private static async Task UnloadBuiltInAsync(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded)
            {
                return;
            }

            var operation = NativeSceneManager.UnloadSceneAsync(scene);
            if (operation == null)
            {
                throw new InvalidOperationException("Cannot unload scene: " + scene.name);
            }

            await WaitAsync(operation, null);
        }

        private static async Task WaitAsync(AsyncOperation operation, IProgress<float> progress)
        {
            while (!operation.isDone)
            {
                Report(progress, operation.progress);
                await Task.Yield();
            }

            Report(progress, 1);
        }

        private static void Report(IProgress<float> progress, float value)
        {
            try
            {
                progress?.Report(value);
            }
            catch (Exception error)
            {
                // UI 的进度回调出错不能提前结束原生场景加载。
                Logger.Exception(error);
            }
        }

        /// <summary>响应场景已卸载。</summary>
        private void OnSceneUnloaded(Scene scene)
        {
            if (loaded.Remove(scene.handle))
            {
                Notify(Unloaded, scene);
            }
        }

        /// <summary>通知场景管理器。</summary>
        private static void Notify(Action<Scene> listeners, Scene scene)
        {
            if (listeners == null)
            {
                return;
            }

            foreach (Action<Scene> listener in listeners.GetInvocationList())
            {
                try
                {
                    listener(scene);
                }
                catch (Exception error)
                {
                    Logger.Exception(error);
                }
            }
        }

        /// <summary>校验当前调用位于 Unity 主线程。</summary>
        private void MainThread()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(SceneManager));
            }

            if (!UnityThread.IsMainThread)
            {
                throw new InvalidOperationException("SceneManager must run on Unity's initialized main thread.");
            }
        }

        /// <summary>调用 MainThread 完成就绪。</summary>
        private void Ready()
        {
            MainThread();
            if (!initialized)
            {
                throw new InvalidOperationException("Initialize SceneManager first.");
            }
        }

        /// <summary>停止接收请求和发送通知；不擅自卸载当前游戏场景，也不强行取消 Unity 的原生操作。</summary>
        public override void Dispose()
        {
            if (disposed)
            {
                return;
            }

            MainThread();
            disposed = true;
            NativeSceneManager.sceneUnloaded -= OnSceneUnloaded;
            loaded.Clear();
            Loaded = null;
            Unloaded = null;
            try
            {
                lifetime.Cancel();
            }
            finally
            {
                lifetime.Dispose();
            }
        }
    }
}
