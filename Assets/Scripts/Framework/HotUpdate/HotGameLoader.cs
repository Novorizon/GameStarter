using System;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using HybridCLR;

namespace Game.Framework.HotUpdate
{
    /// <summary>用项目准备好的字节启动 HotGame，或启动已编译到当前进程的游戏。</summary>
    public static class HotGameLoader
    {
        /// <summary>先加载 AOT 元数据，再按给定顺序加载 DLL。成功后由调用方持有游戏并负责关闭。</summary>
        public static Task<IGame> LoadAndStartAsync(
            byte[][] aotMetadata,
            byte[][] assemblies,
            string entryType,
            object startupContext = null,
            CancellationToken token = default) =>
            StartAsync(() => LoadEntry(aotMetadata, assemblies, entryType, token), startupContext, token);

        /// <summary>从当前进程的程序集查找游戏入口并启动。</summary>
        public static Task<IGame> StartCompiledAsync(string entryType, object startupContext = null, CancellationToken token = default) =>
            StartAsync(() => FindCompiledEntry(entryType), startupContext, token);

        private static Type LoadEntry(byte[][] aotMetadata, byte[][] assemblies, string entryType, CancellationToken token)
        {
            if (aotMetadata == null || assemblies == null || assemblies.Length == 0 || string.IsNullOrWhiteSpace(entryType))
            {
                Logger.Error("Provide the AOT metadata list, the HotGame DLLs and the game entry type.");
                return null;
            }

            // 在开始不可逆的原生加载之前检查调用方是否传齐了字节。
            if (Array.Exists(aotMetadata, Empty) || Array.Exists(assemblies, Empty))
            {
                Logger.Error("An AOT metadata or HotGame DLL buffer is empty.");
                return null;
            }

            foreach (byte[] metadata in aotMetadata)
            {
                if (token.IsCancellationRequested)
                {
                    return null;
                }
                var code = RuntimeApi.LoadMetadataForAOTAssembly(metadata, HomologousImageMode.SuperSet);
                if (code != LoadImageErrorCode.OK)
                {
                    Logger.Error("AOT metadata load failed: " + code);
                    return null;
                }
            }

            Type entry = null;
            foreach (byte[] bytes in assemblies)
            {
                if (token.IsCancellationRequested)
                {
                    return null;
                }
                var assembly = System.Reflection.Assembly.Load(bytes);
                entry ??= assembly.GetType(entryType, false);
            }
            return entry;
        }

        private static bool Empty(byte[] bytes) => bytes == null || bytes.Length == 0;

        private static Type FindCompiledEntry(string entryType)
        {
            if (!string.IsNullOrWhiteSpace(entryType))
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var entry = assembly.GetType(entryType, false);
                    if (entry != null)
                    {
                        return entry;
                    }
                }
            }
            return null;
        }

        private static async Task<IGame> StartAsync(Func<Type> findEntry, object startupContext, CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                return null;
            }
            if (UnityThread.IsInitialized && !UnityThread.IsMainThread)
            {
                Logger.Error("Start HotGame on the Unity main thread.");
                return null;
            }

            var host = new GameHost(startupContext, token);
            IGame game = null;
            bool started = false;
            try
            {
                var entry = findEntry();
                if (token.IsCancellationRequested)
                {
                    return null;
                }
                if (entry == null || !typeof(IGame).IsAssignableFrom(entry))
                {
                    Logger.Error("The game entry must be a compiled type implementing IGame.");
                    return null;
                }

                game = (IGame)Activator.CreateInstance(entry);
                await TaskUtil.WaitAsync(game.InitializeAsync(host, token), token);
                if (token.IsCancellationRequested)
                {
                    return null;
                }
                if (!host.Ready)
                {
                    Logger.Error("The game finished initialization without calling ReportReady.");
                    return null;
                }

                started = true;
                return game;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                return null;
            }
            catch (Exception error)
            {
                Logger.Exception(error);
                return null;
            }
            finally
            {
                host.Close();
                if (!started && game != null)
                {
                    try
                    {
                        game.Shutdown();
                    }
                    catch (Exception error)
                    {
                        Logger.Exception(error);
                    }
                }
            }
        }

        private sealed class GameHost : IGameContextHost
        {
            private readonly CancellationToken token;
            private bool closed;

            internal GameHost(object context, CancellationToken token)
            {
                StartupContext = context;
                this.token = token;
            }

            public object StartupContext { get; }
            internal bool Ready { get; private set; }

            public void Log(string message)
            {
                if (!token.IsCancellationRequested)
                {
                    Logger.Info(message);
                }
            }

            public void ReportReady(string moduleVersion)
            {
                if (!closed && !token.IsCancellationRequested && !string.IsNullOrWhiteSpace(moduleVersion))
                {
                    Ready = true;
                }
            }

            internal void Close() => closed = true;
        }
    }
}
