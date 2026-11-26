using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Game;
using Game.Editor;
using Game.Framework;
using Game.Framework.HotUpdate;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;
using UObject = UnityEngine.Object;

internal static partial class Program
{
    private static int passed;
    private static readonly ModelContext context = new ModelContext();
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private static void Main()
    {
        SynchronizationContext.SetSynchronizationContext(context);
        Logger.Sink = new ModelLogger();
        Environment.SetEnvironmentVariable(
            "NOVORIZON_SIGNING_KEY_PATH",
            Path.Combine(Path.GetTempPath(), "novorizon-verification-keys", Guid.NewGuid().ToString("N") + ".xml"));
        GameDataScenarios();
        TowerDefenseDataScenarios();
        JourneyScenarios();
        CampScenarios();
        ExpeditionScenarios();
        RemoteReleaseScenarios();
        Check("entry uses actual Framework singleton and rejects duplicates", EntrySingleton);
        Check("a recreated scene entry starts through Awake after editor reset", EntryRestart);
        Check("entry delegates manager startup to the hot game and initializes once", EntryManagers);
        Check("entry leaves the optional game server connection to the client flow", EntryNetwork);
        Check("failed resource initialization blocks manager creation", EntryResourceFailure);
        Check("closing while resources initialize prevents later manager creation", EntryResourceCancellation);
        Check("manager failure reports failed startup before tables are loaded", EntryManagerFailure);
        Check("OnExit releases hot game managers before resources", EntryShutdownOrder);
        Check("manager initialization failure does not roll back other managers in GameEntry", EntryRollback);
        Check("a cleanup failure cannot skip later manager releases", EntryCleanupFailure);
        Check("manager asynchronous cleanup stays inside managers", EntryRestartWaitsForCleanup);
        Check("entry releases global managers without ownership bookkeeping", EntryBorrowsManagers);
        Check("HotGame loads its input asset and releases each data asset", EntryInputAndData);
        Check("UI adapter retains each prefab reference until the UI factory releases it", UIResourceOwnership);
        Check("quit and destroy do not rerun OnExit or create unused managers", EntryCleanupAfterReferenceReset);
        Check("exit reentry does not run cleanup twice", EntryShutdownReentry);
        Check("hot startup owns ordinary manager creation", HotOwnsManagers);
        Check("hot code is a separate assembly and AOT has no hot reference", HotAssemblyBoundary);
        Check("hot entry reports health without waiting for GameEntry", HotEntryReady);
        Check("resource preparation completes before game module initialization", HotEntryWaits);
        Check("cancelled hot startup cannot report readiness", HotEntryCancelled);
        Check("ordinary manager failure prevents game readiness", HotEntryFailure);
        Check("stopped hot entry cannot initialize or report readiness", HotEntryStopped);
        Check("startup stays pending until hot initialization finishes", EntryWaitsForHot);
        Check("GameEntry can select the compiled game module path", EntryHotDisabled);
        Check("GameEntry exit cancels hot startup before releasing services", EntryHotCancellation);
        Check("hot initialization failure fails GameEntry", EntryHotFailure);
        Check("central entry shutdown precedes editor reset and fresh scene startup", EntryAutomaticReset);
        Check("release configuration has no update or business side effects", IndependentHotUpdateStartup);
        Check("unavailable packaged resources prevent entering the game", PackagedResourceFailure);
        Check("release startup waits for resource preparation before entering the game", ResourcePreparationOrdering);
        Check("entry cancels pending resource preparation and allows a fresh run", IndependentStartupCancellation);
        Check("resource-only startup uses packaged resources when the CDN is unconfigured", UnconfiguredResourceCdn);
        Check("late download progress cannot replace Ready or alter a restarted startup owner", IndependentStartupProgress);
        Check("catalog resolves dependencies once and before consumers", CatalogOrder);
        Check("catalog detects missing and circular dependencies", InvalidCatalog);
        Check("installer resumes after request handles are lost on reload", InstallerReload);
        Check("installer retains installed packages after an add failure", InstallerFailure);
        Check("installer verifies the resolved version", InstallerVersion);
        Check("HybridCLR embed request completes before installing consumers", InstallerEmbed);
        Check("installer waits for compilation and play mode", InstallerWaits);
        Check("optional installer migrates an old package identifier", InstallerMigration);
        Check("installer configures only after all dependencies exist", InstallerSetup);
        Console.WriteLine($"PASS {passed} lifecycle, package planning and installer scenarios (Unity/UPM API models; not native Unity).");
    }

    // Test orchestration only: production startup is driven by GameEntry.OnStart.
    private static async Task WaitForEntryReadyAsync(GameEntry entry)
    {
        var task = entry.StartupTask;
        if (task == null)
        {
            throw new InvalidOperationException("Entry has not started.");
        }

        var result = await task;
        if (!ReferenceEquals(task, entry.StartupTask))
        {
            throw new OperationCanceledException("Entry lifetime ended.");
        }

        if (result != HotUpdateResult.Ready)
        {
            throw new InvalidOperationException("Entry did not become ready.");
        }
    }

    private static bool StartupReady(GameEntry entry) =>
        entry.StartupTask != null && entry.StartupTask.IsCompletedSuccessfully && entry.StartupTask.Result == HotUpdateResult.Ready;

    private static bool StartupFailed(GameEntry entry) =>
        entry.StartupTask != null && entry.StartupTask.IsCompleted && entry.StartupTask.Result != HotUpdateResult.Ready;

    private static void Check(string name, Action test)
    {
        try
        {
            test();
            passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + name + ": " + ex);
            Environment.Exit(1);
        }
    }

    private static void True(bool value)
    {
        if (!value)
        {
            throw new Exception("Assertion failed");
        }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new Exception($"Expected {expected}, got {actual}");
        }
    }

    private static void Throws<T>(Action action)
        where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }

        throw new Exception("Expected " + typeof(T).Name);
    }

    private sealed class ModelLogger : ILogger
    {
        public void Info(string value) => Debug.Log(value);
        public void Warn(string value) => Debug.Log(value);
        public void Error(string value) => Debug.Log(value);
        public void Exception(Exception error) => Debug.LogException(error);
    }

    private static void ResetEntry()
    {
        UObject.ClearForTest();
        UObject.ResetSingletonsForPlay();
        UnityThread.Reset();
        UnityThread.InitializeManual();
        ManagerModels.Reset();
        ManagerContracts.HotGameFactory = () => new Game.HotUpdate.HotGame();
    }

    private static void EntrySingleton()
    {
        ResetEntry();
        var first = new GameObject().AddComponent<GameEntry>();
        True(StartupReady(first));
        True(ReferenceEquals(first, GameEntry.Instance));
        var second = new GameObject().AddComponent<GameEntry>();
        True(second == null);
        True(ReferenceEquals(first, GameEntry.Instance));
        UObject.Destroy(first.gameObject);
        True(!GameEntry.TryGetInstance(out _));
        ResetEntry();
    }

    private static void EntryRestart()
    {
        ResetEntry();
        var entry = new GameObject().AddComponent<GameEntry>();
        // Unity Stop destroys the DontDestroyOnLoad entry; reopening Bootstrap creates a fresh component.
        UObject.Invoke(entry, "OnApplicationQuit");
        UObject.Destroy(entry.gameObject);
        UObject.ResetSingletonsForPlay();
        True(entry == null);
        var next = new GameObject().AddComponent<GameEntry>();
        True(!ReferenceEquals(entry, next));
        True(ReferenceEquals(next, GameEntry.Instance));
        Complete(WaitForEntryReadyAsync(next));
        True(StartupReady(next));
        ResetEntry();
    }

    private static GameEntry CreateEntry(bool enableHotGame = true, ResourceMode resourceMode = ResourceMode.Online, string resourceCdnUrl = null)
    {
        var go = new GameObject { activeInHierarchy = false };
        var entry = go.AddComponent<GameEntry>();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(GameEntry).GetField("enableHotGame", flags).SetValue(entry, enableHotGame);
        typeof(GameEntry).GetField("resourceMode", flags).SetValue(entry, resourceMode);
        typeof(GameEntry).GetField("simulateResourcesInEditor", flags).SetValue(entry, false);
        typeof(GameEntry).GetField("resourceCdnUrl", flags).SetValue(entry, resourceCdnUrl);
        go.activeInHierarchy = true;
        UObject.Invoke(entry, "Awake");
        return entry;
    }

    private static void EntryManagers()
    {
        ResetEntry();
        var entry = CreateEntry();
        True(StartupReady(entry));
        Equal("resources,storage,input,scenes,audio,ui,gpu,entities,worlds,tables", string.Join(",", ManagerContracts.Calls));
        True(Game.Framework.Event.EventManager.IsCreated && Game.Framework.Timing.TimerManager.IsCreated);
        _ = GameEntry.Instance;
        _ = GameEntry.Instance;
        Equal("resources,storage,input,scenes,audio,ui,gpu,entities,worlds,tables", string.Join(",", ManagerContracts.Calls));
        ResetEntry();
    }

    private static void EntryNetwork()
    {
        ResetEntry();
        UnityEngine.Resources.Assets["NetworkSettings"] = new Game.Framework.Network.Unity.NetworkSettings();
        var entry = CreateEntry();
        True(StartupReady(entry));
        Equal("resources,storage,input,scenes,audio,ui,gpu,entities,worlds,tables", string.Join(",", ManagerContracts.Calls));
        ResetEntry();
    }

    private static void EntryResourceFailure()
    {
        ResetEntry();
        ManagerContracts.ResourceInitialization = Task.FromResult(false);
        int errors = Debug.Exceptions.Count;
        var entry = CreateEntry();
        True(StartupFailed(entry));
        Equal("resources", string.Join(",", ManagerContracts.Calls));
        Equal(errors, Debug.Exceptions.Count);
        True(HotUpdateManager.StartupMessage.Contains("游戏资源不可用"));
        ResetEntry();
    }

    private static void EntryResourceCancellation()
    {
        ResetEntry();
        var pending = new TaskCompletionSource<bool>();
        ManagerContracts.ResourceInitialization = pending.Task;
        var entry = CreateEntry();
        True(!entry.StartupTask.IsCompleted);
        UObject.Destroy(entry.gameObject);
        pending.SetResult(true);
        Equal("resources", string.Join(",", ManagerContracts.Calls));
        True(!UI.UIManager.TryGetInstance(out _));
        ResetEntry();
    }

    private static void EntryManagerFailure()
    {
        ResetEntry();
        ManagerContracts.UIFailure = new InvalidOperationException("UI initialization failed");
        var entry = CreateEntry();
        True(StartupFailed(entry));
        True(!ManagerContracts.Calls.Contains("tables"));
        ResetEntry();
    }

    private static void EntryShutdownOrder()
    {
        ResetEntry();
        var entry = CreateEntry();
        Complete(entry.ShutdownAsync());
        Equal("hot,worlds,entities,gpu,ui,audio,scenes,input,storage,resources", string.Join(",", ManagerContracts.Cleanup));
        Complete(entry.ShutdownAsync());
        True(!UI.UIManager.TryGetInstance(out _));
        True(!Game.Framework.Data.DataManager.Initialized);
        True(!Game.Resource.ResourceManager.Initialized);
        ResetEntry();
    }

    private static void EntryRollback()
    {
        ResetEntry();
        ManagerContracts.UIFailure = new InvalidOperationException("UI init");
        var entry = CreateEntry();
        True(StartupFailed(entry));
        True(Game.Framework.Audio.AudioManager.TryGetInstance(out _));
        True(!string.IsNullOrEmpty(Game.Framework.Storage.LocalStorage.RootDirectory));
        True(!ManagerContracts.Cleanup.Contains("audio") && !ManagerContracts.Cleanup.Contains("storage"));
        Complete(entry.ShutdownAsync());
        True(ManagerContracts.Cleanup.Contains("audio") && ManagerContracts.Cleanup.Contains("storage"));
        True(!Game.Framework.Data.DataManager.Initialized);
        True(!Game.Framework.Scenes.SceneManager.IsCreated);
        ResetEntry();
    }

    private static void EntryCleanupFailure()
    {
        ResetEntry();
        var entry = CreateEntry();
        ManagerContracts.CleanupFailure = new InvalidOperationException("cleanup");
        int errors = Debug.Exceptions.Count;
        Complete(entry.ShutdownAsync());
        True(Debug.Exceptions.Count > errors);
        Equal("resources", ManagerContracts.Cleanup.Last());
        True(ManagerContracts.Cleanup.Contains("storage"));
        ResetEntry();
    }

    private static void EntryRestartWaitsForCleanup()
    {
        ResetEntry();
        var previous = CreateEntry();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ManagerContracts.UIShutdown = release.Task;
        var stopping = previous.ShutdownAsync();
        True(stopping.IsCompleted);
        True(!ManagerContracts.UIRelease.IsCompleted);
        var next = CreateEntry();
        True(StartupReady(next));
        True(UI.UIManager.TryGetInstance(out var activeUI));
        var oldRelease = ManagerContracts.UIRelease;
        release.SetResult();
        Complete(oldRelease);
        True(UI.UIManager.TryGetInstance(out var retained) && ReferenceEquals(activeUI, retained));
        Complete(next.ShutdownAsync());
        ResetEntry();
    }

    private static void EntryBorrowsManagers()
    {
        ResetEntry();
        UI.UIManager.Initialize(new UI.TestUIAssetLoader());
        Game.Framework.Data.DataManager.Initialize();
        Game.Framework.Input.InputManager.Instance.Initialize();
        var entry = CreateEntry();
        Complete(entry.ShutdownAsync());
        True(!UI.UIManager.TryGetInstance(out _));
        True(!Game.Framework.Data.DataManager.Initialized);
        True(!Game.Framework.Input.InputManager.IsCreated);
        True(ManagerContracts.Cleanup.Contains("input") && ManagerContracts.Cleanup.Contains("ui"));
        ResetEntry();
    }

    private static void EntryInputAndData()
    {
        ResetEntry();
        var asset = new UnityEngine.InputSystem.InputActionAsset();
        UnityEngine.Resources.Assets["InputActions"] = asset;
        var entry = CreateEntry();
        True(StartupReady(entry));
        True(Game.Framework.Input.InputManager.TryGetInstance(out var input));
        True(ReferenceEquals(asset, input.Source));
        Equal("Gameplay", input.InitialMap);
        Equal("示例配置", Game.Framework.Data.DataManager.Get<cfg.Tables>().TbExample.Get(1).Name);
        True(ManagerContracts.DataAcquisitions.Contains("Data/Luban/tbtdstage") && ManagerContracts.DataAcquisitions.Contains("Data/Luban/tbtdcard"));
        Equal(15, ManagerContracts.DataAcquisitions.Count);
        Equal(15, ManagerContracts.AssetsReleased);
        Complete(entry.ShutdownAsync());
        True(ManagerContracts.Cleanup.Contains("input"));
        ResetEntry();
    }

    private static void UIResourceOwnership()
    {
        ResetEntry();
        Complete(Game.Resource.ResourceManager.InitializeAsync(ResourceMode.Offline));
        var loader = new YooAssetUIAssetLoader();
        var loading = loader.LoadAsync("window");
        Complete(loading);
        var prefab = loading.GetAwaiter().GetResult();
        Equal(0, ManagerContracts.AssetsReleased);
        loader.Release(prefab);
        Equal(1, ManagerContracts.AssetsReleased);
        ResetEntry();
    }

    private static void EntryCleanupAfterReferenceReset()
    {
        ResetEntry();
        var entry = CreateEntry();
        int calls = ManagerContracts.Calls.Count;
        Complete(entry.ShutdownAsync());
        UObject.Invoke(entry, "OnApplicationQuit");
        UObject.Invoke(entry, "OnDestroy");
        Equal(calls, ManagerContracts.Calls.Count);
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "ui"));
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "worlds"));
        True(!Game.Framework.Network.NetworkManager.IsCreated);
        ResetEntry();
    }

    private static void EntryShutdownReentry()
    {
        ResetEntry();
        var hotGame = new ReentrantHotGame();
        ManagerContracts.HotGameFactory = () => hotGame;
        var entry = CreateEntry();
        Task reentered = null;
        hotGame.OnShutdown = () => reentered = entry.ShutdownAsync();
        Complete(entry.ShutdownAsync());
        True(reentered != null && reentered.IsCompleted);
        Equal(1, hotGame.ShutdownCount);
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "hot"));
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "ui"));
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "resources"));
        ResetEntry();
    }

    private sealed class ReentrantHotGame : Game.Framework.HotUpdate.IGame
    {
        private readonly Game.HotUpdate.HotGame inner = new Game.HotUpdate.HotGame();
        internal Action OnShutdown;
        internal int ShutdownCount;

        public Task InitializeAsync(Game.Framework.HotUpdate.IGameHost host, CancellationToken token)
        {
            return inner.InitializeAsync(host, token);
        }

        public void Shutdown()
        {
            ShutdownCount++;
            OnShutdown?.Invoke();
            inner.Shutdown();
        }
    }

    private sealed class HotHost : Game.Framework.HotUpdate.IGameHost
    {
        internal readonly List<string> Logs = new List<string>();
        internal int ReadyCount;
        internal string Version;
        public void Log(string message)
        {
            Logs.Add(message);
        }

        public void ReportReady(string moduleVersion)
        {
            ReadyCount++;
            Version = moduleVersion;
        }
    }

    private sealed class BareHotGame : Game.Framework.HotUpdate.IGame
    {
        internal object ObservedStartupContext;

        public Task InitializeAsync(Game.Framework.HotUpdate.IGameHost host, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var contextHost = (Game.Framework.HotUpdate.IGameContextHost)host;
            ObservedStartupContext = contextHost.StartupContext;
            True(!ManagerContracts.Calls.Contains("ui") && !ManagerContracts.Calls.Contains("input"));
            host.ReportReady("bare");
            return Task.CompletedTask;
        }

        public void Shutdown()
        {
        }
    }

    private static void HotOwnsManagers()
    {
        ResetEntry();
        var hotGame = new BareHotGame();
        ManagerContracts.HotGameFactory = () => hotGame;
        var entry = CreateEntry();
        Complete(WaitForEntryReadyAsync(entry));
        True(StartupReady(entry));
        True(hotGame.ObservedStartupContext == null);
        True(!ManagerContracts.Calls.Contains("ui") && !ManagerContracts.Calls.Contains("input"));
        Complete(entry.ShutdownAsync());
        ResetEntry();
    }

    private static void HotAssemblyBoundary()
    {
        Equal("Game.HotUpdate", typeof(Game.HotUpdate.HotGame).Assembly.GetName().Name);
        Equal("Game.HotUpdate", typeof(Game.HotUpdate.Game).Assembly.GetName().Name);
        Equal("GameStarter.Runtime", typeof(GameEntry).Assembly.GetName().Name);
        True(!typeof(GameEntry).Assembly.GetReferencedAssemblies().Any(a => a.Name == "Game.HotUpdate"));
        True(typeof(Game.Framework.HotUpdate.IGame).IsAssignableFrom(typeof(Game.HotUpdate.HotGame)));
        True(typeof(Game.Framework.HotUpdate.IGame).IsAssignableFrom(typeof(Game.HotUpdate.Game)));
    }

    private static void HotEntryReady()
    {
        ResetEntry();
        var host = new HotHost();
        var module = new Game.HotUpdate.HotGame();
        Complete(Game.Resource.ResourceManager.InitializeAsync(ResourceMode.Offline));
        Complete(module.InitializeAsync(host, CancellationToken.None));
        True(!GameEntry.TryGetInstance(out _));
        Equal(1, host.ReadyCount);
        Equal("1.0.0", host.Version);
        True(host.Logs.Contains("GAME_READY 1.0.0"));
        module.Shutdown();
        module.Shutdown();
        Equal(1, host.Logs.Count(s => s == "GAME_STOPPED"));
        ResetEntry();
    }

    private static void HotEntryWaits()
    {
        ResetEntry();
        var pending = new TaskCompletionSource<bool>();
        ManagerContracts.ResourceInitialization = pending.Task;
        var entry = CreateEntry();
        True(!entry.StartupTask.IsCompleted);
        Equal("start", string.Join(",", ManagerContracts.HotCalls));
        True(!ManagerContracts.Calls.Contains("ui"));
        pending.SetResult(true);
        Complete(WaitForEntryReadyAsync(entry));
        Equal("start", string.Join(",", ManagerContracts.HotCalls));
        ResetEntry();
    }

    private static void HotEntryCancelled()
    {
        ResetEntry();
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var host = new HotHost();
        var module = new Game.HotUpdate.HotGame();
        Complete(module.InitializeAsync(host, stop.Token));
        Equal(0, host.ReadyCount);
        module.Shutdown();
        ResetEntry();
    }

    private static void HotEntryFailure()
    {
        ResetEntry();
        ManagerContracts.UIFailure = new InvalidOperationException("UI initialization failed");
        var entry = CreateEntry();
        Throws<InvalidOperationException>(() => Complete(WaitForEntryReadyAsync(entry)));
        Equal("start", string.Join(",", ManagerContracts.HotCalls));
        ResetEntry();
    }

    private static void HotEntryStopped()
    {
        ResetEntry();
        var host = new HotHost();
        var module = new Game.HotUpdate.HotGame();
        module.Shutdown();
        Complete(module.InitializeAsync(host, CancellationToken.None));
        Equal(0, host.ReadyCount);
        ResetEntry();
    }

    private static void EntryWaitsForHot()
    {
        ResetEntry();
        var pending = new TaskCompletionSource<bool>();
        ManagerContracts.HotInitialization = token =>
        {
            True(!ManagerContracts.Calls.Contains("ui") && !ManagerContracts.Calls.Contains("input"));
            return pending.Task;
        };
        var entry = CreateEntry();
        True(!entry.StartupTask.IsCompleted);
        Task ready = WaitForEntryReadyAsync(entry);
        True(!ready.IsCompleted);
        _ = GameEntry.Instance;
        Equal("start", string.Join(",", ManagerContracts.HotCalls));
        pending.SetResult(true);
        Complete(ready);
        True(StartupReady(entry));
        ResetEntry();
    }

    private static void EntryHotDisabled()
    {
        ResetEntry();
        var entry = CreateEntry(enableHotGame: false);
        True(StartupReady(entry));
        Equal("start", string.Join(",", ManagerContracts.HotCalls));
        Equal("hot-configure,resources-initialize,content-prepare,hot-start,hot-game", string.Join(",", ManagerContracts.StartupSteps));
        ResetEntry();
    }

    private static void EntryHotCancellation()
    {
        ResetEntry();
        CancellationToken hotToken = default;
        ManagerContracts.HotInitialization = token =>
        {
            hotToken = token;
            return Task.Delay(Timeout.Infinite, token);
        };
        var entry = CreateEntry();
        True(!entry.StartupTask.IsCompleted);
        Complete(entry.ShutdownAsync());
        True(hotToken.IsCancellationRequested);
        Equal("start,stop", string.Join(",", ManagerContracts.HotCalls));
        Equal("hot", ManagerContracts.Cleanup.First());
        ResetEntry();
    }

    private static void EntryHotFailure()
    {
        ResetEntry();
        ManagerContracts.HotInitialization = _ => Task.FromException(new InvalidOperationException("hot failed"));
        var entry = CreateEntry();
        True(StartupFailed(entry));
        Throws<InvalidOperationException>(() => Complete(WaitForEntryReadyAsync(entry)));
        True(!UI.UIManager.TryGetInstance(out _));
        Complete(entry.ShutdownAsync());
        Equal("hot", ManagerContracts.Cleanup.First());
        ResetEntry();
    }

    private static void EntryAutomaticReset()
    {
        ResetEntry();
        var entry = CreateEntry();
        for (int run = 0; run < 2; run++)
        {
            True(StartupReady(entry));
            ManagerContracts.Cleanup.Clear();
            UObject.Invoke(entry, "OnApplicationQuit");
            UObject.Destroy(entry.gameObject);
            UObject.ResetSingletonsForPlay();
            True(entry == null);
            True(!GameEntry.TryGetInstance(out _));
            Equal("hot", ManagerContracts.Cleanup.First());
            True(!UI.UIManager.TryGetInstance(out _));
            var next = CreateEntry();
            Complete(WaitForEntryReadyAsync(next));
            True(!ReferenceEquals(entry, next));
            True(ReferenceEquals(next, GameEntry.Instance));
            entry = next;
        }

        ResetEntry();
    }

    private static void IndependentHotUpdateStartup()
    {
        ResetEntry();
        var hotGame = new BareHotGame();
        ManagerContracts.HotGameFactory = () => hotGame;
        Game.HotUpdateManager.Initialize("https://resources.test");
        True(Game.HotUpdateManager.IsInitialized);
        Equal(0, ManagerContracts.Calls.Count);
        Equal(0, ManagerContracts.HotCalls.Count);
        True(!Game.Resource.ResourceManager.PackageInitialized);
        Equal(0, ManagerContracts.StartupSteps.Count);
        var resources = Game.HotUpdateManager.HotUpdateAsync(CancellationToken.None);
        Complete(resources);
        Equal(HotUpdateResult.Ready, resources.Result);
        var startup = Game.HotUpdateManager.StartHotGameAsync(CancellationToken.None);
        Complete(startup);
        Equal(HotUpdateResult.Ready, startup.Result);
        Equal(1f, Game.HotUpdateManager.ReadStartup().Fraction);
        True(!GameEntry.TryGetInstance(out _));
        True(hotGame.ObservedStartupContext == null);
        True(Game.Resource.ResourceManager.Initialized);
        Equal(0, ManagerContracts.Cleanup.Count);
        Complete(Game.HotUpdateManager.ShutdownAsync());
        Complete(Game.HotUpdateManager.ShutdownAsync());
        True(!Game.Resource.ResourceManager.Initialized);
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "hot"));
        Equal(1, ManagerContracts.Cleanup.Count(name => name == "resources"));
        ResetEntry();
    }

    private static void PackagedResourceFailure()
    {
        ResetEntry();
        ManagerContracts.ResourcePackageInitialization = Task.FromResult(false);
        int errors = Debug.Exceptions.Count;
        var entry = CreateEntry();
        True(StartupFailed(entry));
        Throws<InvalidOperationException>(() => Complete(WaitForEntryReadyAsync(entry)));
        Equal(errors, Debug.Exceptions.Count);
        True(HotUpdateManager.StartupMessage.Contains("游戏资源不可用"));
        Equal("hot-configure,resources-initialize", string.Join(",", ManagerContracts.StartupSteps));
        Equal(0, ManagerContracts.Calls.Count);
        Equal(0, ManagerContracts.HotCalls.Count);
        True(!UI.UIManager.TryGetInstance(out _));
        ResetEntry();
    }

    private static void ResourcePreparationOrdering()
    {
        ResetEntry();
        var pending = new TaskCompletionSource<bool>();
        ManagerContracts.ResourcePackageInitialization = pending.Task;
        var entry = CreateEntry();
        True(!entry.StartupTask.IsCompleted);
        Equal("hot-configure,resources-initialize", string.Join(",", ManagerContracts.StartupSteps));
        Equal(0, ManagerContracts.HotCalls.Count);
        Equal(0, ManagerContracts.Calls.Count);
        pending.SetResult(true);
        Complete(WaitForEntryReadyAsync(entry));
        True(StartupReady(entry));
        Equal("hot-configure,resources-initialize,content-prepare,hot-start,hot-game", string.Join(",", ManagerContracts.StartupSteps));
        ResetEntry();
    }

    private static void IndependentStartupCancellation()
    {
        ResetEntry();
        var pending = new TaskCompletionSource<bool>();
        ManagerContracts.ResourcePackageInitialization = pending.Task;
        var first = CreateEntry();
        True(!first.StartupTask.IsCompleted);
        var ready = WaitForEntryReadyAsync(first);
        Equal(0, ManagerContracts.HotCalls.Count);
        Complete(first.ShutdownAsync());
        pending.SetResult(true);
        Throws<OperationCanceledException>(() => Complete(ready));
        FlushModelCallbacks();
        Equal(0, ManagerContracts.HotCalls.Count);
        True(!UI.UIManager.TryGetInstance(out _));
        ManagerContracts.ResourcePackageInitialization = Task.FromResult(true);
        var next = CreateEntry();
        Complete(WaitForEntryReadyAsync(next));
        True(StartupReady(next));
        Complete(next.ShutdownAsync());
        ResetEntry();
    }

    private static void UnconfiguredResourceCdn()
    {
        foreach (string cdnUrl in new[] { null, "invalid-cdn-url" })
        {
            ResetEntry();
            Game.HotUpdateManager.Initialize(cdnUrl);
            Complete(Game.Resource.ResourceManager.InitializeAsync(ResourceMode.Online));
            var startup = Game.HotUpdateManager.HotUpdateAsync();
            Complete(startup);
            Equal(HotUpdateResult.ResourcesUnavailable, startup.Result);
            Complete(Game.HotUpdateManager.ShutdownAsync());
        }

        ResetEntry();
    }

    private static void IndependentStartupProgress()
    {
        ResetEntry();
        var first = CreateEntry(enableHotGame: false, resourceCdnUrl: "https://resources.test");
        Complete(WaitForEntryReadyAsync(first));
        var progress = Game.Resource.ResourceManager.LastRemoteDownloadSetting.Progress;
        string readyMessage = HotUpdateManager.StartupMessage;
        int totalCount = HotUpdateManager.DownloadProgress.TotalCount;
        progress.Report(new Game.Resource.ResourceDownloadProgress(7, 3, 100, 30));
        FlushModelCallbacks();
        True(StartupReady(first));
        Equal(readyMessage, HotUpdateManager.StartupMessage);
        Equal(totalCount, HotUpdateManager.DownloadProgress.TotalCount);
        Complete(first.ShutdownAsync());
        progress.Report(new Game.Resource.ResourceDownloadProgress(9, 4, 200, 70));
        var next = CreateEntry(enableHotGame: false, resourceCdnUrl: "https://resources.test");
        Complete(WaitForEntryReadyAsync(next));
        FlushModelCallbacks();
        True(StartupReady(next));
        Equal("准备完成", HotUpdateManager.StartupMessage);
        Equal(totalCount, HotUpdateManager.DownloadProgress.TotalCount);
        Complete(next.ShutdownAsync());
        ResetEntry();
    }

    private static void FlushModelCallbacks()
    {
        bool flushed = false;
        context.Post(_ => flushed = true, null);
        context.Until(() => flushed);
    }


    private static ModuleSpec Spec(string id, params string[] dependencies) => new ModuleSpec
    {
        id = id,
        title = id,
        version = "1.0.0",
        source = "git:" + id,
        dependencies = dependencies
    };
    private static void CatalogOrder()
    {
        var c = ModuleInstaller.ReadCatalog();
        var plan = c.Plan(new[] { "com.novorizon.framework.hybridclr", "com.novorizon.framework.ui" });
        Equal("com.novorizon.framework", plan[0].id);
        True(Array.FindIndex(plan, m => m.id == "com.code-philosophy.hybridclr") < Array.FindIndex(plan, m => m.id == "com.novorizon.framework.hybridclr"));
        Equal(4, plan.Length);
        True(c.Plan(new[] { "com.novorizon.ability" }).All(m => !m.id.Contains("ecs")));
    }

    private static void InvalidCatalog()
    {
        var c = new ModuleCatalog
        {
            modules = new[]
            {
                Spec("a", "missing")
            }
        };
        Throws<InvalidDataException>(() => c.Plan(new[] { "a" }));
        c.modules = new[]
        {
            Spec("a", "b"),
            Spec("b", "a")
        };
        Throws<InvalidDataException>(() => c.Plan(new[] { "a" }));
        c.modules = new[]
        {
            Spec("a"),
            Spec("a")
        };
        Throws<InvalidDataException>(() => c.Plan(new[] { "a" }));
    }

    private static void InProject(Action action)
    {
        string original = Directory.GetCurrentDirectory(), temp = Path.Combine(Path.GetTempPath(), "starter-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(temp, "Assets/Settings"));
        SessionState.ClearForTest();
        Client.ClearForTest();
        try
        {
            Directory.SetCurrentDirectory(temp);
            action();
        }
        finally
        {
            typeof(ModuleInstaller).GetField("job", Static).SetValue(null, null);
            typeof(ModuleInstaller).GetField("adding", Static).SetValue(null, null);
            typeof(ModuleInstaller).GetField("listing", Static).SetValue(null, null);
            typeof(ModuleInstaller).GetField("embedding", Static).SetValue(null, null);
            EditorApplication.isCompiling = EditorApplication.isPlayingOrWillChangePlaymode = false;
            Directory.SetCurrentDirectory(original);
            Directory.Delete(temp, true);
        }
    }

    private static void WriteCatalog(params ModuleSpec[] specs)
    {
        File.WriteAllText(ModuleInstaller.CatalogPath, JsonUtility.ToJson(new ModuleCatalog { modules = specs }));
        foreach (var spec in specs)
        {
            Client.Sources[spec.source] = new PackageInfo
            {
                name = spec.id,
                version = spec.version
            };
        }
    }

    private static void Drain()
    {
        for (int i = 0; i < 60 && ModuleInstaller.Busy; i++)
        {
            EditorApplication.TickForTest();
        }

        True(!ModuleInstaller.Busy);
    }

    private static void InstallerReload() => InProject(() =>
    {
        WriteCatalog(Spec("base"), Spec("feature", "base"));
        ModuleInstaller.Install(new[] { "feature" });
        EditorApplication.TickForTest();
        EditorApplication.TickForTest(); // Add succeeded; its request handle is about to be lost.
        var job = typeof(ModuleInstaller).GetField("job", Static);
        var reloaded = typeof(JsonUtility).GetMethod(nameof(JsonUtility.FromJson)).MakeGenericMethod(job.FieldType)
            .Invoke(null, new object[] { SessionState.GetString("Novorizon.GameStarter.InstallJob", "") });
        job.SetValue(null, reloaded);
        typeof(ModuleInstaller).GetField("adding", Static).SetValue(null, null);
        typeof(ModuleInstaller).GetField("listing", Static).SetValue(null, null);
        Drain();
        Equal(2, Client.Installed.Count);
        Equal(2, Client.Added.Count);
    });
    private static void InstallerFailure() => InProject(() =>
    {
        WriteCatalog(Spec("base"), Spec("feature", "base"));
        ModuleInstaller.Install(new[] { "feature" });
        while (!Client.Installed.ContainsKey("base"))
        {
            EditorApplication.TickForTest();
        }

        Client.FailNext = true;
        Drain();
        Equal(1, Client.Installed.Count);
        True(ModuleInstaller.Message.Contains("中止"));
        ModuleInstaller.Install(new[] { "feature" });
        Drain();
        Equal(2, Client.Installed.Count);
    });
    private static void InstallerVersion() => InProject(() =>
    {
        WriteCatalog(Spec("feature"));
        Client.Sources["git:feature"].version = "0.9.0";
        ModuleInstaller.Install(new[] { "feature" });
        Drain();
        True(ModuleInstaller.Message.Contains("mismatch"));
        Equal(1, Client.Added.Count);
    });
    private static void InstallerEmbed() => InProject(() =>
    {
        var spec = Spec("official");
        spec.embed = true;
        WriteCatalog(spec);
        string source = Path.GetFullPath("Cache/official");
        Directory.CreateDirectory(Path.Combine(source, "Data~"));
        File.WriteAllText(Path.Combine(source, "Data~/native.txt"), "native");
        File.WriteAllText(Path.Combine(source, "native.dll.meta"), "guid: original");
        Client.Sources[spec.source].resolvedPath = source;
        Client.HoldEmbed = true;
        ModuleInstaller.Install(new[] { "official" });
        for (int i = 0; i < 30 && Client.PendingEmbed == null; i++)
        {
            EditorApplication.TickForTest();
        }

        True(Client.PendingEmbed != null && ModuleInstaller.Busy);
        for (int i = 0; i < 3; i++)
        {
            EditorApplication.TickForTest();
        }

        True(ModuleInstaller.Busy);
        Client.PendingEmbed.IsCompleted = true;
        Drain();
        Equal("native", File.ReadAllText("Packages/official/Data~/native.txt"));
        Equal("guid: original", File.ReadAllText("Packages/official/native.dll.meta"));
    });
    private static void InstallerWaits() => InProject(() =>
    {
        WriteCatalog(Spec("a"));
        ModuleInstaller.Install(new[] { "a" });
        EditorApplication.isCompiling = true;
        EditorApplication.TickForTest();
        Equal(0, Client.Added.Count);
        EditorApplication.isCompiling = false;
        EditorApplication.isPlayingOrWillChangePlaymode = true;
        EditorApplication.TickForTest();
        Equal(0, Client.Added.Count);
        EditorApplication.isPlayingOrWillChangePlaymode = false;
        Drain();
        Equal(1, Client.Added.Count);
    });
    private static void InstallerMigration() => InProject(() =>
    {
        var module = Spec("feature");
        module.replaces = new[]
        {
            "old-feature"
        };
        WriteCatalog(module);
        Client.Installed["old-feature"] = new PackageInfo
        {
            name = "old-feature",
            version = "old"
        };
        ModuleInstaller.Install(new[] { "feature" });
        Drain();
        True(Client.Installed.ContainsKey("feature"));
        True(!Client.Installed.ContainsKey("old-feature"));
    });
    private static void InstallerSetup() => InProject(() =>
    {
        var module = Spec("feature", "base");
        module.setupType = typeof(SetupProbe).FullName;
        module.setupMethod = nameof(SetupProbe.Configure);
        WriteCatalog(Spec("base"), module);
        SetupProbe.Called = false;
        ModuleInstaller.Install(new[] { "feature" });
        Drain();
        True(SetupProbe.Called);
    });
    public static class SetupProbe
    {
        internal static bool Called;
        public static void Configure()
        {
            True(Client.Installed.ContainsKey("base") && Client.Installed.ContainsKey("feature"));
            Called = true;
        }
    }

    private static void Complete(Task task)
    {
        context.Until(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
    }

    private sealed class ModelContext : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback callback, object state)> callbacks = new();
        public override void Post(SendOrPostCallback callback, object state) => callbacks.Enqueue((callback, state));
        internal void Until(Func<bool> condition)
        {
            var deadline = System.Diagnostics.Stopwatch.StartNew();
            while (!condition())
            {
                if (deadline.ElapsedMilliseconds > 10000)
                {
                    throw new TimeoutException("Unity main-thread model timed out.");
                }

                if (callbacks.TryDequeue(out var callback))
                {
                    callback.callback(callback.state);
                }
                else
                {
                    Thread.Sleep(1);
                }
            }
        }
    }
}
