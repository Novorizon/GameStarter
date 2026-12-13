using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Game.Framework.Firebase.Editor
{
    public sealed class FirebaseSdkSetup : IPreprocessBuildWithReport
    {
        private const string AppSymbol = "ENABLE_FIREBASE_APP";
        private const string AnalyticsSymbol = "ENABLE_FIREBASE_ANALYTICS";
        private const string CrashlyticsSymbol = "ENABLE_FIREBASE_CRASHLYTICS";
        private const string MessagingSymbol = "ENABLE_FIREBASE_MESSAGING";
        private static readonly Dictionary<string, string> Products = new Dictionary<string, string>
        {
            { AppSymbol, "Firebase.App.dll" },
            { "ENABLE_FIREBASE_AUTH", "Firebase.Auth.dll" },
            { AnalyticsSymbol, "Firebase.Analytics.dll" },
            { CrashlyticsSymbol, "Firebase.Crashlytics.dll" },
            { "ENABLE_FIREBASE_REMOTE_CONFIG", "Firebase.RemoteConfig.dll" },
            { MessagingSymbol, "Firebase.Messaging.dll" }
        };

        public int callbackOrder => 0;

        [MenuItem("Novorizon/Platform SDKs/Synchronize installed Firebase SDKs")]
        public static void Synchronize()
        {
            var target = EditorUserBuildSettings.activeBuildTarget;
            var group = BuildPipeline.GetBuildTargetGroup(target);
            if (group != BuildTargetGroup.Android && group != BuildTargetGroup.iOS)
            {
                Debug.LogWarning("Switch the active build target to Android or iOS before synchronizing Firebase SDKs.");
                return;
            }

            var symbols = GetSymbols(group);
            symbols.ExceptWith(Products.Keys);
            var installed = GetInstalledDlls(target);
            if (HasApp(installed))
            {
                symbols.UnionWith(Products.Where(product => installed.Contains(product.Value)).Select(product => product.Key));
            }
            else if (installed.Count > 0)
            {
                Debug.LogWarning("Firebase App and Platform DLLs are both required to enable Firebase adapters.");
            }

            if (!symbols.SetEquals(GetSymbols(group)))
            {
                PlayerSettings.SetScriptingDefineSymbolsForGroup(group, string.Join(";", symbols.OrderBy(symbol => symbol, StringComparer.Ordinal)));
            }
            Debug.Log("Firebase adapter symbols synchronized for " + group + ".");
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            var target = report.summary.platform;
            var group = BuildPipeline.GetBuildTargetGroup(target);
            var symbols = GetSymbols(group);
            var enabled = Products.Where(product => symbols.Contains(product.Key)).ToArray();
            if (enabled.Length == 0 || (group != BuildTargetGroup.Android && group != BuildTargetGroup.iOS))
            {
                return;
            }

            var plugins = GetInstalledPlugins(target).ToArray();
            var installed = new HashSet<string>(plugins.Select(plugin => Path.GetFileName(plugin.assetPath)), StringComparer.Ordinal);
            if (!symbols.Contains(AppSymbol) || !HasApp(installed) || enabled.Any(product => !installed.Contains(product.Value)))
            {
                throw new BuildFailedException("Firebase adapters require matching SDKs. Install the SDKs and synchronize the target symbols.");
            }
            var versions = plugins.SelectMany(plugin => AssetDatabase.GetLabels(plugin))
                .Where(label => label.StartsWith("gvh_version-", StringComparison.Ordinal));
            if (versions.Distinct(StringComparer.Ordinal).Skip(1).Any())
            {
                throw new BuildFailedException("Use the same Firebase Unity SDK version for all installed products.");
            }

            bool android = group == BuildTargetGroup.Android;
            bool supported = android ? (int)PlayerSettings.Android.minSdkVersion >= 24 :
                Version.TryParse(PlayerSettings.iOS.targetOSVersionString, out var iosVersion) && iosVersion.Major >= 15;
            if (!supported)
            {
                throw new BuildFailedException("The Firebase release SDK requires Android API 24 or iOS 15, depending on the build target.");
            }

            string appId = PlayerSettings.GetApplicationIdentifier(group);
            string configName = android ? "google-services.json" : "GoogleService-Info.plist";
            bool hasConfig = AssetDatabase.FindAssets("google", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Any(path => Path.GetFileName(path) == configName && File.Exists(path) && MatchesAppId(path, appId, android));
            if (!hasConfig)
            {
                throw new BuildFailedException($"Firebase requires a {configName} under Assets matching the application identifier {appId}.");
            }
        }

        private static bool MatchesAppId(string path, string appId, bool android)
        {
            try
            {
                if (android)
                {
                    var config = JsonUtility.FromJson<AndroidConfig>(File.ReadAllText(path));
                    return config?.client?.Any(client => client?.client_info?.android_client_info?.package_name == appId) == true;
                }
                var dictionary = XDocument.Load(path).Root?.Element("dict");
                return dictionary?.Elements("key").FirstOrDefault(key => key.Value == "BUNDLE_ID")?.ElementsAfterSelf().FirstOrDefault()?.Value == appId;
            }
            catch (Exception error) when (error is ArgumentException || error is System.Xml.XmlException || error is IOException)
            {
                return false;
            }
        }

        private static IEnumerable<PluginImporter> GetInstalledPlugins(BuildTarget target) => PluginImporter.GetAllImporters().Where(plugin =>
            !plugin.isNativePlugin && plugin.GetCompatibleWithPlatform(target) &&
            Path.GetFileName(plugin.assetPath).StartsWith("Firebase.", StringComparison.Ordinal));

        private static HashSet<string> GetInstalledDlls(BuildTarget target) => new HashSet<string>(
            GetInstalledPlugins(target).Select(plugin => Path.GetFileName(plugin.assetPath)), StringComparer.Ordinal);

        private static bool HasApp(HashSet<string> installed) => installed.Contains("Firebase.App.dll") && installed.Contains("Firebase.Platform.dll");

        private static HashSet<string> GetSymbols(BuildTargetGroup group) => new HashSet<string>(
            PlayerSettings.GetScriptingDefineSymbolsForGroup(group).Split(';'), StringComparer.Ordinal);

        internal static IEnumerable<(string Android, string Ios, bool Enabled)> NativeDefaults(BuildTargetGroup group)
        {
            var symbols = GetSymbols(group);
            if (symbols.Contains(CrashlyticsSymbol))
            {
                yield return ("firebase_crashlytics_collection_enabled", "FirebaseCrashlyticsCollectionEnabled", false);
            }
            if (symbols.Contains(AppSymbol))
            {
                yield return ("firebase_analytics_collection_enabled", "FIREBASE_ANALYTICS_COLLECTION_ENABLED", false);
            }
            if (symbols.Contains(MessagingSymbol))
            {
                yield return ("firebase_messaging_auto_init_enabled", "FirebaseMessagingAutoInitEnabled", false);
                yield return ("firebase_messaging_installation_id_enabled", "FirebaseMessagingInstallationIdEnabled", true);
            }
        }

        [UnityEditor.Callbacks.PostProcessBuild(100)]
        private static void ConfigureIos(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS)
            {
                return;
            }
            var defaults = NativeDefaults(BuildTargetGroup.iOS).ToArray();
            if (defaults.Length == 0)
            {
                return;
            }
            string file = Path.Combine(path, "Info.plist");
            var plist = XDocument.Load(file);
            var dictionary = plist.Root.Element("dict");
            foreach (var item in defaults)
            {
                var key = dictionary.Elements("key").FirstOrDefault(element => element.Value == item.Ios);
                var value = new XElement(item.Enabled ? "true" : "false");
                if (key == null)
                {
                    dictionary.Add(new XElement("key", item.Ios), value);
                }
                else
                {
                    key.ElementsAfterSelf().First().ReplaceWith(value);
                }
            }
            plist.Save(file);
        }

        // These field names match the Firebase Android configuration schema.
#pragma warning disable CS0649
        [Serializable]
        private sealed class AndroidConfig
        {
            public AndroidClient[] client;
        }

        [Serializable]
        private sealed class AndroidClient
        {
            public AndroidClientInfo client_info;
        }

        [Serializable]
        private sealed class AndroidClientInfo
        {
            public AndroidAppInfo android_client_info;
        }

        [Serializable]
        private sealed class AndroidAppInfo
        {
            public string package_name;
        }
#pragma warning restore CS0649
    }

#if UNITY_ANDROID
    internal sealed class FirebaseAndroidDefaults : UnityEditor.Android.IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 100;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var defaults = FirebaseSdkSetup.NativeDefaults(BuildTargetGroup.Android).ToArray();
            if (defaults.Length == 0)
            {
                return;
            }
            string file = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var manifest = XDocument.Load(file);
            var application = manifest.Root.Element("application");
            XNamespace android = "http://schemas.android.com/apk/res/android";
            foreach (var item in defaults)
            {
                var entry = application.Elements("meta-data").FirstOrDefault(element => (string)element.Attribute(android + "name") == item.Android);
                if (entry == null)
                {
                    entry = new XElement("meta-data", new XAttribute(android + "name", item.Android));
                    application.Add(entry);
                }
                entry.SetAttributeValue(android + "value", item.Enabled ? "true" : "false");
            }
            manifest.Save(file);
        }
    }
#endif
}
