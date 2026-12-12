using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using Game.Framework.Analytics;
using Game.Framework.Auth;
using Game.Framework.Firebase;
using GameLog = Game.Framework.Logger;

namespace Game.PlatformServices
{
    /// <summary>按发行配置初始化可选的平台服务。</summary>
    public static class PlatformServiceManagers
    {
#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_CRASHLYTICS && (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
        /// <summary>由 HotGame 入口调用。Crashlytics 自行完成异步启动。</summary>
        public static void Initialize(CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            _ = InitializeCrashlyticsAsync(token);
        }

        private static async Task InitializeCrashlyticsAsync(CancellationToken token)
        {
            try
            {
                if (await Game.Framework.Firebase.Unity.FirebaseManager.InitializeAsync(token) != null && !token.IsCancellationRequested)
                {
                    var crashlytics = new Game.Framework.Firebase.Unity.FirebaseCrashlytics();
                    crashlytics.SetReportUncaughtExceptionsAsFatal(Game.Framework.Firebase.Unity.FirebaseManager.CrashlyticsReportUncaughtExceptionsAsFatal);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception error)
            {
                GameLog.Warn("Crashlytics startup failed: " + error.GetType().Name);
            }
        }
#else
        public static void Initialize(CancellationToken token)
        {
        }
#endif

#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_ANALYTICS
        /// <summary>创建业务用的统计管理器。采集由调用方按玩家选择开启。</summary>
        public static async Task<AnalyticsManager> CreateAnalyticsAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            var app = await Game.Framework.Firebase.Unity.FirebaseManager.InitializeAsync(token);
            token.ThrowIfCancellationRequested();
            if (app == null)
            {
                return new AnalyticsManager(Array.Empty<IAnalyticsBackend>());
            }

            return new AnalyticsManager(new[] { new Game.Framework.Firebase.Unity.FirebaseAnalyticsBackend() }, ownsBackends: true);
        }
#else
        public static Task<AnalyticsManager> CreateAnalyticsAsync(CancellationToken token = default) =>
            token.IsCancellationRequested
                ? Task.FromCanceled<AnalyticsManager>(token)
                : Task.FromResult(new AnalyticsManager(Array.Empty<IAnalyticsBackend>()));
#endif

#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_AUTH
        /// <summary>由账号入口创建 Firebase 认证管理器，成功后由调用方持有并释放。SDK 不可用时返回 null。</summary>
        public static async Task<AuthManager> CreateAuthAsync(IReadOnlyCollection<IIdentityProvider> providers, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            var app = await Game.Framework.Firebase.Unity.FirebaseManager.InitializeAsync(token);
            token.ThrowIfCancellationRequested();
            if (app == null)
            {
                return null;
            }

            var backend = new Game.Framework.Firebase.Unity.FirebaseAuthBackend(app);
            try
            {
                return new AuthManager(backend, providers ?? Array.Empty<IIdentityProvider>(), ownsDependencies: true);
            }
            catch
            {
                backend.Dispose();
                throw;
            }
        }
#else
        public static Task<AuthManager> CreateAuthAsync(IReadOnlyCollection<IIdentityProvider> providers, CancellationToken token = default) =>
            token.IsCancellationRequested ? Task.FromCanceled<AuthManager>(token) : Task.FromResult<AuthManager>(null);
#endif

#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_MESSAGING
        /// <summary>由推送入口创建服务。调用方负责订阅、请求权限和释放。SDK 不可用时返回 null。</summary>
        public static async Task<IPushMessaging> CreatePushMessagingAsync(CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            var app = await Game.Framework.Firebase.Unity.FirebaseManager.InitializeAsync(token);
            token.ThrowIfCancellationRequested();
            return app == null ? null : new Game.Framework.Firebase.Unity.FirebasePushMessaging();
        }
#else
        public static Task<IPushMessaging> CreatePushMessagingAsync(CancellationToken token = default) =>
            token.IsCancellationRequested ? Task.FromCanceled<IPushMessaging>(token) : Task.FromResult<IPushMessaging>(null);
#endif

#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_REMOTE_CONFIG
        /// <summary>用项目默认值创建配置。启用 Firebase 时拉取并激活远程值。</summary>
        public static async Task<IRemoteConfiguration> LoadRemoteConfigurationAsync(
            IReadOnlyDictionary<string, object> defaults,
            TimeSpan cacheExpiration,
            CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            var local = new LocalRemoteConfiguration(defaults);
            var app = await Game.Framework.Firebase.Unity.FirebaseManager.InitializeAsync(token);
            if (app == null)
            {
                return local;
            }

            var remote = new Game.Framework.Firebase.Unity.FirebaseRemoteConfiguration(app);
            var defaultsResult = await TaskUtil.WaitAsync(remote.SetDefaultsAsync(local.Values), token);
            token.ThrowIfCancellationRequested();
            if (defaultsResult != RemoteConfigResult.Success)
            {
                return local;
            }

            var fetch = await remote.FetchAsync(cacheExpiration, token);
            token.ThrowIfCancellationRequested();
            if (fetch != RemoteConfigResult.Success)
            {
                return local;
            }

            var activate = await remote.ActivateAsync(token);
            token.ThrowIfCancellationRequested();
            if (activate == RemoteConfigResult.Success || activate == RemoteConfigResult.Unchanged)
            {
                return remote;
            }

            return local;
        }
#else
        public static Task<IRemoteConfiguration> LoadRemoteConfigurationAsync(
            IReadOnlyDictionary<string, object> defaults,
            TimeSpan cacheExpiration,
            CancellationToken token = default) =>
            token.IsCancellationRequested
                ? Task.FromCanceled<IRemoteConfiguration>(token)
                : Task.FromResult<IRemoteConfiguration>(new LocalRemoteConfiguration(defaults));
#endif
    }
}
