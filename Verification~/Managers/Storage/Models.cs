// Test-only Manager API models. The package implementations and native Unity lifecycle are not replaced in the project.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using Game.Framework;

namespace Game.Framework.Storage
{
    public static class LocalStorage
    {
        public static string RootDirectory
        {
            get;
            private set;
        }

        public static void Initialize(string directory = null)
        {
            if (RootDirectory != null)
            {
                return;
            }

            RootDirectory = directory ?? "test";
            ManagerContracts.Calls.Add("storage");
        }

        public static readonly Dictionary<string, string> Files = new Dictionary<string, string>();
        public static bool Exists(string name) => Files.ContainsKey(name);
        public static void SaveJson<T>(string name, T data, int version = 1) where T : class => Files[name] = UnityEngine.JsonUtility.ToJson(data);
        public static T LoadJson<T>(string name, int version = 1, Func<int, string, string> migrate = null) where T : class => UnityEngine.JsonUtility.FromJson<T>(Files[name]);

        public static void Reset()
        {
            if (RootDirectory == null)
            {
                return;
            }

            RootDirectory = null;
            ManagerContracts.Cleanup.Add("storage");
            if (ManagerContracts.CleanupFailure != null)
            {
                throw ManagerContracts.CleanupFailure;
            }
        }
    }
}
