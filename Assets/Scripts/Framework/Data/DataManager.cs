using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Game.Resource;
using Luban;
using UnityEngine;

namespace Game.Framework.Data
{
    /// <summary>加载 Luban 配置表，并按 Tables 类型保存最近一次成功加载的结果。</summary>
    public static class DataManager
    {
        public const string DefaultManifestLocation = "Assets/Datas/Luban/manifest.json";

        private static readonly Dictionary<Type, object> tables = new Dictionary<Type, object>();
        private static readonly Dictionary<Type, long> requests = new Dictionary<Type, long>();
        private static CancellationTokenSource lifetime;
        private static Func<string, CancellationToken, Task<byte[]>> loadBytes;
        private static long revision;

        public static int Count => tables.Count;
        public static bool Initialized => loadBytes != null;

        /// <summary>指定清单和表文件的读取方式。默认使用 ResourceManager。</summary>
        public static void Initialize(Func<string, CancellationToken, Task<byte[]>> loader = null)
        {
            if (loadBytes != null)
            {
                if (loader != null && loadBytes != loader)
                {
                    Logger.Error("DataManager 已使用另一个加载器初始化。");
                }

                return;
            }

            lifetime = new CancellationTokenSource();
            loadBytes = loader ?? LoadAssetBytesAsync;
        }

        /// <summary>全部读取并构造成功后替换旧表。失败或取消时返回 null。</summary>
        public static async Task<TTables> LoadAsync<TTables>(
            Func<Func<string, ByteBuf>, TTables> createTables,
            string manifestLocation = DefaultManifestLocation,
            CancellationToken token = default) where TTables : class
        {
            if (!UnityThread.IsMainThread)
            {
                Logger.Error("请在 Unity 主线程加载 Luban 配置表。");
                return null;
            }

            var loader = loadBytes;
            if (loader == null)
            {
                Logger.Error("请先初始化 DataManager。");
                return null;
            }

            if (createTables == null)
            {
                Logger.Error("缺少 Luban Tables 构造函数。");
                return null;
            }

            if (string.IsNullOrWhiteSpace(manifestLocation))
            {
                Logger.Error("缺少 Luban 清单地址。");
                return null;
            }

            if (token.IsCancellationRequested)
            {
                return null;
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
            var active = linked.Token;
            var type = typeof(TTables);
            long request = ++revision;
            requests[type] = request;
            try
            {
                byte[] manifestBytes = await TaskUtil.WaitAsync(loader(manifestLocation, active), active);
                if (!IsCurrent(type, request, active))
                {
                    return null;
                }

                if (manifestBytes == null || manifestBytes.Length == 0)
                {
                    Logger.Error("读取 Luban 清单失败：" + manifestLocation);
                    return null;
                }

                string text = Encoding.UTF8.GetString(manifestBytes).TrimStart('\uFEFF');
                var manifest = JsonUtility.FromJson<LubanManifest>(text);
                if (manifest == null || manifest.version != 1 || manifest.format != "bin" || manifest.files == null)
                {
                    Logger.Error("Luban 清单格式无效：" + manifestLocation);
                    return null;
                }

                // 先检查清单中的全部表名和地址，再读表文件。
                var buffers = new Dictionary<string, byte[]>(manifest.files.Length, StringComparer.Ordinal);
                foreach (var file in manifest.files)
                {
                    if (file == null || string.IsNullOrWhiteSpace(file.name) || string.IsNullOrWhiteSpace(file.location)
                        || !buffers.TryAdd(file.name, null))
                    {
                        Logger.Error("Luban 清单中有无效或重复的表项：" + manifestLocation);
                        return null;
                    }
                }

                foreach (var file in manifest.files)
                {
                    byte[] bytes = await TaskUtil.WaitAsync(loader(file.location, active), active);
                    if (!IsCurrent(type, request, active))
                    {
                        return null;
                    }

                    if (bytes == null || bytes.Length == 0)
                    {
                        Logger.Error("读取 Luban 表失败：" + file.location);
                        return null;
                    }

                    buffers[file.name] = bytes;
                }

                var snapshot = createTables(name => new ByteBuf(buffers[name]));
                if (!IsCurrent(type, request, active))
                {
                    return null;
                }

                if (snapshot == null)
                {
                    Logger.Error("Luban Tables 构造失败：" + manifestLocation);
                    return null;
                }

                tables[type] = snapshot;
                return snapshot;
            }
            catch (Exception error)
            {
                if (IsCurrent(type, request, active))
                {
                    Logger.Error($"Luban 表加载失败（{manifestLocation}）：{error.Message}");
                }

                return null;
            }
        }

        /// <summary>读取最近加载成功的配置表。未加载时返回 null。</summary>
        public static TTables Get<TTables>() where TTables : class => TryGet<TTables>(out var value) ? value : null;

        /// <summary>读取该表类型的当前快照，尚未加载时返回 false。</summary>
        public static bool TryGet<TTables>(out TTables value) where TTables : class
        {
            value = tables.TryGetValue(typeof(TTables), out var snapshot) ? (TTables)snapshot : null;
            return value != null;
        }

        /// <summary>清空已加载的表，使尚未完成的加载失效。</summary>
        public static void Clear()
        {
            requests.Clear();
            tables.Clear();
        }

        // 用请求序号阻止过期的异步加载覆盖后发请求的结果。
        private static bool IsCurrent(Type type, long request, CancellationToken token) =>
            !token.IsCancellationRequested && requests.TryGetValue(type, out var current) && current == request;

        /// <summary>取消旧请求并清空配置表。下一次 Initialize 会创建新的生命周期令牌。</summary>
        public static void Reset()
        {
            var previous = lifetime;
            lifetime = null;
            loadBytes = null;
            Clear();
            if (previous == null)
            {
                return;
            }

            try
            {
                previous.Cancel();
            }
            catch (AggregateException error)
            {
                Logger.Exception(error);
            }
            finally
            {
                previous.Dispose();
            }
        }

        private static async Task<byte[]> LoadAssetBytesAsync(string location, CancellationToken token)
        {
            var asset = await ResourceManager.LoadAssetAsync<TextAsset>(location, token);
            if (asset == null)
            {
                return null;
            }

            try
            {
                return asset.bytes;
            }
            finally
            {
                ResourceManager.Release(asset);
            }
        }
    }
}
