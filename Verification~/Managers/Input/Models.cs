// Test-only Manager API models. The package implementations and native Unity lifecycle are not replaced in the project.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using Game.Framework;

namespace Game.Framework.Input
{
    public sealed class InputManager : Singleton<InputManager>, IDisposable
    {
        public static bool Initialized => TryGetInstance(out var current) && current.configured;

        private bool configured
        {
            get;
            set;
        }

        public UnityEngine.InputSystem.InputActionAsset Source
        {
            get;
            private set;
        }

        public string InitialMap
        {
            get;
            private set;
        }

        public override void Initialize()
        {
            Initialize(null, null);
        }

        public void Initialize(UnityEngine.InputSystem.InputActionAsset source = null, string initialMap = null)
        {
            Source = source;
            InitialMap = initialMap;
            configured = true;
            ManagerContracts.Calls.Add("input");
        }

        private string bindings = "";
        public static string SaveBindingOverrides() => Instance.bindings;
        public static void LoadBindingOverrides(string value) => Instance.bindings = value;
        public static Task<string> RebindAsync(string action, int index, CancellationToken token = default)
        {
            token.ThrowIfCancellationRequested();
            Instance.bindings = "test-binding";
            return Task.FromResult(Instance.bindings);
        }

        public void Dispose()
        {
            ManagerContracts.Cleanup.Add("input");
            ReleaseInstance(this);
        }

        public static void Reset() => ResetInstance(null);
    }
}
