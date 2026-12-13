#if ENABLE_FIREBASE_APP && ENABLE_FIREBASE_REMOTE_CONFIG
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FirebaseApp = global::Firebase.FirebaseApp;
using LastFetchStatus = global::Firebase.RemoteConfig.LastFetchStatus;
using RemoteSdk = global::Firebase.RemoteConfig.FirebaseRemoteConfig;

namespace Game.Framework.Firebase.Unity
{
    /// <summary>提供Firebase 远程配置的实现。</summary>
    public sealed class FirebaseRemoteConfiguration : IRemoteConfiguration
    {
        private readonly RemoteSdk sdk;
        private bool busy;

        /// <summary>使用已初始化的 App 取得远程配置实例。</summary>
        public FirebaseRemoteConfiguration(FirebaseApp app)
        {
            FirebaseManager.MainThread();
            sdk = RemoteSdk.GetInstance(app ?? throw new ArgumentNullException(nameof(app)));
        }

        public Task<RemoteConfigResult> SetDefaultsAsync(IReadOnlyDictionary<string, object> defaults)
        {
            return RunAsync(async () =>
            {
                await sdk.SetDefaultsAsync(new Dictionary<string, object>(defaults, StringComparer.Ordinal));
                return RemoteConfigResult.Success;
            });
        }

        public Task<RemoteConfigResult> FetchAsync(TimeSpan cacheExpiration, CancellationToken cancellationToken = default)
        {
            if (cacheExpiration < TimeSpan.Zero)
            {
                return Task.FromResult(RemoteConfigResult.Failed);
            }
            return RunAsync(async () =>
            {
                await sdk.FetchAsync(cacheExpiration);
                return sdk.Info.LastFetchStatus == LastFetchStatus.Success ? RemoteConfigResult.Success : RemoteConfigResult.Failed;
            }, cancellationToken);
        }

        public Task<RemoteConfigResult> ActivateAsync(CancellationToken cancellationToken = default)
        {
            return RunAsync(async () => await sdk.ActivateAsync() ? RemoteConfigResult.Success : RemoteConfigResult.Unchanged, cancellationToken);
        }

        private async Task<RemoteConfigResult> RunAsync(Func<Task<RemoteConfigResult>> operation, CancellationToken token = default)
        {
            FirebaseManager.MainThread();
            if (token.IsCancellationRequested)
            {
                return RemoteConfigResult.Cancelled;
            }
            if (busy)
            {
                return RemoteConfigResult.Busy;
            }
            busy = true;
            try
            {
                return await TaskUtil.WaitAsync(ExecuteAsync(operation), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return RemoteConfigResult.Cancelled;
            }
        }

        private async Task<RemoteConfigResult> ExecuteAsync(Func<Task<RemoteConfigResult>> operation)
        {
            try
            {
                return await operation();
            }
            catch (Exception error)
            {
                Logger.Warn("Firebase Remote Config operation failed: " + error.GetType().Name);
                return RemoteConfigResult.Failed;
            }
            finally
            {
                busy = false;
            }
        }

        /// <summary>获取字符串。</summary>
        public string GetString(string key) => Value(key).StringValue;
        /// <summary>获取整数64。</summary>
        public long GetInt64(string key) => Value(key).LongValue;
        /// <summary>获取双精度浮点数。</summary>
        public double GetDouble(string key) => Value(key).DoubleValue;
        /// <summary>获取布尔值。</summary>
        public bool GetBoolean(string key) => Value(key).BooleanValue;

        /// <summary>根据传入参数取得值。</summary>
        private global::Firebase.RemoteConfig.ConfigValue Value(string key)
        {
            FirebaseManager.MainThread();
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Configuration key is required.", nameof(key));
            }
            return sdk.GetValue(key);
        }
    }
}
#endif
