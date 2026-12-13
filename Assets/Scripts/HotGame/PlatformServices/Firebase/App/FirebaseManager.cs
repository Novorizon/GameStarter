#if ENABLE_FIREBASE_APP
using System;
using System.Threading;
using System.Threading.Tasks;
using FirebaseApp = global::Firebase.FirebaseApp;

namespace Game.Framework.Firebase.Unity
{
    /// <summary>检查 Firebase 原生依赖，提供各产品适配器共用的默认 App。</summary>
    public static class FirebaseManager
    {
        public const bool CrashlyticsReportUncaughtExceptionsAsFatal = true;

        private static Task<FirebaseApp> initialization;
        public static bool IsInitialized => initialization != null && initialization.Status == TaskStatus.RanToCompletion && initialization.Result != null;

        /// <summary>共用默认 App 的初始化任务。SDK 不可用时返回 null，下次调用可重试。</summary>
        public static Task<FirebaseApp> InitializeAsync(CancellationToken token = default)
        {
            MainThread();
            token.ThrowIfCancellationRequested();
            if (initialization == null || (initialization.IsCompleted && !IsInitialized))
            {
                initialization = InitializeCore();
            }
            return TaskUtil.WaitAsync(initialization, token);
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => initialization = null;

        private static async Task<FirebaseApp> InitializeCore()
        {
            try
            {
                var status = await FirebaseApp.CheckDependenciesAsync();
                if (status == global::Firebase.DependencyStatus.Available)
                {
                    return FirebaseApp.DefaultInstance;
                }
                Logger.Warn("Firebase dependencies are unavailable: " + status);
            }
            catch (Exception error)
            {
                Logger.Warn("Firebase initialization failed: " + error.GetType().Name);
            }
            return null;
        }

        /// <summary>校验 Firebase 产品适配器当前运行在已初始化的 Unity 主线程。</summary>
        public static void MainThread()
        {
            if (!UnityThread.IsMainThread)
            {
                throw new InvalidOperationException("Use Firebase adapters on the initialized Unity main thread.");
            }
        }
    }
}
#endif
