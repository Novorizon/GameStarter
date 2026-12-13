#if UNITY_ANDROID && ENABLE_PANGLE
using System.IO;
using UnityEditor.Android;

namespace Game.Editor
{
    public sealed class PangleAndroidBuild : IPostGenerateGradleAndroidProject
    {
        private const string RulesSource = "Assets/Plugins/Pangle/Android/PangleBridge.androidlib/consumer-rules.pro";

        public int callbackOrder => 1000;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            const string rules = "pangle-bridge.pro";
            string entry = $"consumerProguardFiles '{rules}'";
            File.Copy(RulesSource, Path.Combine(path, rules), overwrite: true);
            string gradle = Path.Combine(path, "build.gradle");
            if (!File.ReadAllText(gradle).Contains(entry))
            {
                File.AppendAllText(gradle, "\nandroid { defaultConfig { " + entry + " } }\n");
            }
        }
    }
}
#endif
