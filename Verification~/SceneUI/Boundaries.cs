using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEngine
{
    public sealed class TextAsset : Object
    {
        public string text;
        public byte[] bytes;
    }
    public static class JsonUtility
    {
        public static T FromJson<T>(string json) => throw new NotSupportedException("Download parsing is outside this lifecycle probe.");
    }
}

// 仅替代下载与资源包边界；被测 HotUpdateManager 和 UI 工厂使用生产源码。
namespace Game.Resource
{
    public struct ResourceDownloadProgress
    {
        public int TotalCount, CompletedCount;
        public long TotalBytes, CompletedBytes;
        public float Fraction;
    }
    public enum ResourceDownloadStatus { Cancelled }
    public struct DownloadResult { public bool IsReady; public ResourceDownloadStatus Status; }
    public sealed class RemoteDownloadSetting
    {
        public IProgress<ResourceDownloadProgress> Progress;
    }
    public sealed class Asset<T> : IDisposable where T : UnityEngine.Object
    {
        public T Value { get; private set; }
        public void Dispose() => Value = null;
    }

    public static class ResourceManager
    {
        public static int Shutdowns;
        public static Action OnShutdown;
        public static bool IsReady => true;
        public static ResourceDownloadProgress? DownloadProgress => null;
        public static Task<DownloadResult> DownloadAsync(RemoteDownloadSetting setting, CancellationToken token) => Task.FromResult(default(DownloadResult));
        public static Task<Asset<T>> LoadAssetAsync<T>(string path, CancellationToken token) where T : UnityEngine.Object => Task.FromResult<Asset<T>>(null);
        public static Task<bool> ShutdownAsync()
        {
            OnShutdown?.Invoke();
            Shutdowns++;
            return Task.FromResult(true);
        }
    }
}
namespace Game.Framework.HotUpdate
{
    public interface IGame { void Shutdown(); }
    public interface IGameApplicationEvents
    {
        void OnApplicationPause(bool paused);
        void OnApplicationFocus(bool focused);
    }
    public sealed class HotGameCodeLayout
    {
        public const string Address = "unused";
        public string entryType;
        public string[] aotMetadata, assemblies;
    }
    public static class HotGameLoader
    {
        public static Task<IGame> LoadAndStartAsync(byte[][] metadata, byte[][] assemblies, string type, CancellationToken token) => Task.FromResult<IGame>(null);
    }
}
