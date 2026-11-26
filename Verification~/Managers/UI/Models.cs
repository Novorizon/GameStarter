// Test-only Manager API models. The package implementations and native Unity lifecycle are not replaced in the project.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using Game.Framework;

namespace UI
{
    public interface IUIAssetLoader
    {
        Task<UnityEngine.GameObject> LoadAsync(string location, CancellationToken token = default);
        void Release(UnityEngine.GameObject prefab);
    }

    public sealed class UIManager : MonoSingleton<UIManager>
    {
        private bool initialized;
        public static bool IsInitialized => TryGetInstance(out var current) && current.initialized;
        public static bool Initialize(IUIAssetLoader loader)
        {
            var current = Instance;
            if (current == null || current.initialized || loader == null)
            {
                return false;
            }

            if (ManagerContracts.UIFailure != null)
            {
                throw ManagerContracts.UIFailure;
            }

            current.initialized = true;
            ManagerContracts.Calls.Add("ui");
            return true;
        }

        protected override void OnExit()
        {
            ManagerContracts.UIRelease = ShutdownInternalAsync();
        }

        public static Task ShutdownAsync() => TryGetInstance(out var current)
            ? current.ShutdownInternalAsync()
            : Task.CompletedTask;

        private async Task ShutdownInternalAsync()
        {
            await ManagerContracts.UIShutdown;
            initialized = false;
            ManagerContracts.Cleanup.Add("ui");
        }

    }

    public sealed class TestUIAssetLoader : IUIAssetLoader
    {
        public Task<UnityEngine.GameObject> LoadAsync(string location, CancellationToken token = default)
        {
            return Task.FromResult<UnityEngine.GameObject>(null);
        }

        public void Release(UnityEngine.GameObject prefab) { }
    }
}
