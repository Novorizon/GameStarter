using System;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Game;
using Game.Framework.HotUpdate;
using Game.Resource;
using UI;
using UnityEngine;
using Object = UnityEngine.Object;

internal static class Program
{
    private static readonly UIKey<Probe> ProbeKey = new("probe");

    private static async Task Main(string[] args)
    {
        bool late = args.Length > 0 && string.Equals(args[0], "late", StringComparison.OrdinalIgnoreCase);
        await VerifyAsync(late);
        Console.WriteLine(late
            ? "PASS late UI load is released before resource shutdown"
            : "PASS deferred UI destroy is released before resource shutdown");
    }

    private static async Task VerifyAsync(bool late)
    {
        Object.ResetTestState();
        ResourceManager.Shutdowns = 0;
        var prefab = new GameObject("UI lifetime probe");
        prefab.SetActive(false);
        prefab.AddComponent<Probe>();
        var loader = new Loader(prefab, late);
        Require(UIManager.Initialize(loader), "UI manager failed to initialize");
        var opening = UIManager.Popups.OpenAsync(ProbeKey);
        if (!late)
        {
            Require((await opening).IsValid, "window failed to open");
        }

        Object.DeferGameObjectDestructionForTest = true;
        HotUpdateManager.Initialize();
        typeof(HotUpdateManager).GetField("game", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, new GameProbe());
        ResourceManager.OnShutdown = () => Require(loader.Releases == 1, "resource shutdown preceded prefab release");
        var closing = HotUpdateManager.ShutdownAsync();
        Require(ReferenceEquals(closing, HotUpdateManager.ShutdownAsync()), "shutdown task changed");
        Require(!closing.IsCompleted && ResourceManager.Shutdowns == 0, "shutdown failed to wait");
        Require(!UIManager.TryGetInstance(out _), "game shutdown did not release UI singleton");
        if (late)
        {
            loader.Pending.SetResult(prefab);
            Require(!(await opening).IsValid, "late window was published after shutdown");
        }
        Object.FlushDestroyQueueForTest();
        await closing.WaitAsync(TimeSpan.FromSeconds(5));
        Require(loader.Releases == 1 && ResourceManager.Shutdowns == 1, "unbalanced release");
        Require(ReferenceEquals(closing, HotUpdateManager.ShutdownAsync()), "completed shutdown task changed");
        ResourceManager.OnShutdown = null;
        Object.ResetTestState();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private sealed class GameProbe : IGame
    {
        public void Shutdown() => UIManager.Release();
    }

    private sealed class Probe : UIPopup { }

    private sealed class Loader : IUIAssetLoader
    {
        internal readonly TaskCompletionSource<GameObject> Pending = new();
        internal int Releases;
        private readonly GameObject prefab;
        private readonly bool late;
        internal Loader(GameObject prefab, bool late)
        {
            this.prefab = prefab;
            this.late = late;
        }
        public Task<GameObject> LoadAsync(string location, CancellationToken token = default) =>
            late ? Pending.Task : Task.FromResult(prefab);

        public void Release(GameObject value) => Releases++;
    }
}
