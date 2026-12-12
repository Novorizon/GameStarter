using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Game.Framework.Firebase
{
    /// <summary>SDK 缺失或拉取失败时，提供项目的本地配置值。</summary>
    internal sealed class LocalRemoteConfiguration : IRemoteConfiguration
    {
        internal IReadOnlyDictionary<string, object> Values { get; private set; }

        internal LocalRemoteConfiguration(IReadOnlyDictionary<string, object> defaults)
        {
            Values = Copy(defaults);
        }

        public Task<RemoteConfigResult> SetDefaultsAsync(IReadOnlyDictionary<string, object> defaults)
        {
            Values = Copy(defaults);
            return Task.FromResult(RemoteConfigResult.Success);
        }

        public Task<RemoteConfigResult> FetchAsync(TimeSpan cacheExpiration, CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Task.FromResult(RemoteConfigResult.Cancelled);
            }

            return Task.FromResult(cacheExpiration < TimeSpan.Zero ? RemoteConfigResult.Failed : RemoteConfigResult.Unchanged);
        }

        public Task<RemoteConfigResult> ActivateAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(cancellationToken.IsCancellationRequested ? RemoteConfigResult.Cancelled : RemoteConfigResult.Unchanged);

        public string GetString(string key) => Get<string>(key) ?? string.Empty;

        public long GetInt64(string key) => Get<long>(key);

        public double GetDouble(string key) => Get<double>(key);

        public bool GetBoolean(string key) => Get<bool>(key);

        private T Get<T>(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Configuration key is required.", nameof(key));
            }

            if (!Values.TryGetValue(key, out var value) || value == null)
            {
                return default;
            }

            try
            {
                return (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
            }
            catch (Exception error) when (error is FormatException || error is InvalidCastException || error is OverflowException)
            {
                return default;
            }
        }

        private static IReadOnlyDictionary<string, object> Copy(IReadOnlyDictionary<string, object> defaults) =>
            defaults == null ? new Dictionary<string, object>(StringComparer.Ordinal) : new Dictionary<string, object>(defaults, StringComparer.Ordinal);
    }
}
