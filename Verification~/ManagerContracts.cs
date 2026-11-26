// Test-only Manager API models. The package implementations and native Unity lifecycle are not replaced in the project.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using Game.Framework;
using Game;
using static ManagerContracts;

internal static class ManagerModels
{
    internal static void Reset()
    {
        HotCalls.Clear();
        HotInitialization = _ => Task.CompletedTask;
        LastUpdateSettings = null;
        SelectedRelease = null;
        Calls.Clear();
        StartupSteps.Clear();
        AssetsReleased = 0;
        DataAcquisitions.Clear();
        LoadDataBytes = (location, token) => Task.FromResult(System.IO.File.ReadAllBytes(
            GameDataPaths.AssetRoot + "/" + location + (location.EndsWith("/manifest", StringComparison.Ordinal) ? ".json" : ".bytes")));
        Cleanup.Clear();
        UIShutdown = Task.CompletedTask;
        UIRelease = Task.CompletedTask;
        CleanupFailure = null;
        ModuleFailure = ModuleTickFailure = null;
        ModuleShutdown = null;
        Game.Resource.ResourceManager.ResetForTest();
        Game.Framework.Storage.LocalStorage.Reset();
        Game.Framework.Storage.LocalStorage.Files.Clear();
        UIFailure = null;
        ResourceInitialization = Task.FromResult(true);
        ResourcePackageInitialization = Task.FromResult(true);
        UnityEngine.Resources.Assets.Clear();
        Game.Framework.Network.NetworkManager.Reset();
        Game.Framework.Scenes.SceneManager.Reset();
        Game.Framework.Data.DataManager.Reset();
        Game.Framework.Input.InputManager.Reset();
    }
}
