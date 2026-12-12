using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Game.Framework.Firebase
{
    /// <summary>定义统计的调用契约。</summary>
    public interface IAnalytics
    {
        /// <summary>设置采集开启。</summary>
        void SetCollectionEnabled(bool enabled);
        /// <summary>设置用户标识。</summary>
        void SetUserId(string userId);
        /// <summary>记录事件。</summary>
        void LogEvent(string name, IReadOnlyDictionary<string, object> parameters = null);
    }

    public enum RemoteConfigResult
    {
        Success,
        Unchanged,
        Failed,
        Busy,
        Cancelled
    }

    /// <summary>读取已生效的配置。拉取成功后，由调用方选择激活时机。取消令牌只取消等待。</summary>
    public interface IRemoteConfiguration
    {
        Task<RemoteConfigResult> SetDefaultsAsync(IReadOnlyDictionary<string, object> defaults);
        Task<RemoteConfigResult> FetchAsync(TimeSpan cacheExpiration, CancellationToken cancellationToken = default);
        Task<RemoteConfigResult> ActivateAsync(CancellationToken cancellationToken = default);
        /// <summary>获取字符串。</summary>
        string GetString(string key);
        /// <summary>获取整数64。</summary>
        long GetInt64(string key);
        /// <summary>获取双精度浮点数。</summary>
        double GetDouble(string key);
        /// <summary>获取布尔值。</summary>
        bool GetBoolean(string key);
    }

    /// <summary>提供Push 消息的实现。</summary>
    public sealed class PushMessage
    {
        public string Id { get; }
        public string Title { get; }
        public string Body { get; }
        public IReadOnlyDictionary<string, string> Data { get; }

        /// <summary>使用调用方提供的id、title、body创建 PushMessage。</summary>
        public PushMessage(string id, string title, string body, IDictionary<string, string> data)
        {
            Id = id;
            Title = title;
            Body = body;
            Data = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(data ?? new Dictionary<string, string>(), StringComparer.Ordinal));
        }
    }

    public enum PushPermissionResult
    {
        Granted,
        Denied,
        Unavailable,
        Busy,
        Cancelled,
        Failed
    }

    /// <summary>设备注册、主题订阅和推送接收。</summary>
    public interface IPushMessaging : IDisposable
    {
        /// <summary>Firebase installation ID for the current device, not an authentication/session token.</summary>
        event Action<string> InstallationRegistered;
        event Action<PushMessage> MessageReceived;
        Task<PushPermissionResult> RequestPermissionAsync(CancellationToken cancellationToken);
        /// <summary>异步登记 IPush 推送。</summary>
        Task<bool> RegisterAsync(CancellationToken cancellationToken);
        /// <summary>异步撤销登记 IPush 推送。</summary>
        Task<bool> UnregisterAsync(CancellationToken cancellationToken);
        /// <summary>异步订阅 IPush 推送。</summary>
        Task<bool> SubscribeAsync(string topic, CancellationToken cancellationToken);
        /// <summary>异步取消订阅 IPush 推送。</summary>
        Task<bool> UnsubscribeAsync(string topic, CancellationToken cancellationToken);
    }
}
