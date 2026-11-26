using System;
using System.IO;
using System.Linq;
using System.Text;
using Game;
using Game.Editor;
using Game.Framework.HotUpdate;
using Game.Framework.Audio;
using Game.Framework.Input;
using Game.Framework.Storage;
using Game.HotUpdate;
using UnityEngine;

internal static partial class Program
{
    private static void RemoteReleaseScenarios()
    {
        Check("code collector preserves assembly names and excludes plugin/meta files", () =>
        {
            var rule = new GameCodeAddressRule();
            Equal("HotUpdate/baseline/Game.HotUpdate.dll.bytes", rule.GetAssetAddress(new YooAsset.Editor.AddressRuleData
            {
                AssetPath = GameCodeResources.Output + "/baseline/Game.HotUpdate.dll.bytes"
            }));
            var filter = new GameCodeFilterRule();
            Equal("TextAsset", filter.FindAssetType);
            True(filter.IsCollectAsset(new YooAsset.Editor.FilterRuleData { AssetPath = "Game.dll.bytes" }));
            True(!filter.IsCollectAsset(new YooAsset.Editor.FilterRuleData { AssetPath = "Game.dll" }));
            True(!filter.IsCollectAsset(new YooAsset.Editor.FilterRuleData { AssetPath = "Game.dll.bytes.meta" }));
        });
        Check("staging code verifies compiled bytes, preserves GUIDs and removes obsolete payloads", () =>
        {
            string temp = Path.Combine(Path.GetTempPath(), "stage-code-" + Guid.NewGuid().ToString("N"));
            string baseline = "model-stage-" + Guid.NewGuid().ToString("N");
            string targetDirectory = Path.Combine(GameCodeResources.Output, baseline);
            Directory.CreateDirectory(temp);
            string previousDirectory = Directory.GetCurrentDirectory();
            try
            {
                Directory.SetCurrentDirectory(temp);
                byte[] code = { 1, 2, 3 };
                byte[] metadata = { 4, 5 };
                File.WriteAllBytes(Path.Combine(temp, "Game.dll"), code);
                File.WriteAllBytes(Path.Combine(temp, "Core.dll"), metadata);
                var manifest = new ReleaseManifest
                {
                    appId = "app", platform = "windows-x64", channel = "development", baselineId = baseline, version = 1,
                    assemblies = new[] { new ReleaseFile { assemblyName = "Game", fileName = "Game.dll.bytes", size = code.Length, sha256 = ReleasePolicy.Sha256(code) } },
                    aotMetadata = new[] { new ReleaseFile { assemblyName = "Core", fileName = "Core.dll.bytes", size = metadata.Length, sha256 = ReleasePolicy.Sha256(metadata) } }
                };
                GameCodeResources.Stage(manifest, temp, temp);
                string target = Path.Combine(targetDirectory, "Game.dll.bytes");
                True(code.SequenceEqual(File.ReadAllBytes(target)));
                True(metadata.SequenceEqual(File.ReadAllBytes(Path.Combine(targetDirectory, "Core.dll.bytes"))));
                File.WriteAllText(target + ".meta", "stable GUID");
                string obsolete = Path.Combine(targetDirectory, "Old.dll.bytes");
                File.WriteAllBytes(obsolete, code);
                GameCodeResources.Stage(manifest, temp, temp);
                Equal("stable GUID", File.ReadAllText(target + ".meta"));
                True(!File.Exists(obsolete));
                File.WriteAllBytes(Path.Combine(temp, "Game.dll"), new byte[] { 7 });
                Throws<InvalidDataException>(() => GameCodeResources.Stage(manifest, temp, temp));
            }
            finally
            {
                Directory.SetCurrentDirectory(previousDirectory);
                Directory.Delete(temp, true);
            }
        });
        Check("packaged resource fallback resets the online package and uses offline resources", () =>
        {
            ResetEntry();
            var content = new SelectedRelease("windows-x64", new ReleaseContent
            {
                packageName = "DefaultPackage",
                version = "baseline-resources"
            }, true);
            ManagerContracts.SelectedRelease = content;
            Game.HotUpdateManager.Initialize();
            Complete(Game.Resource.ResourceManager.InitializeAsync(ResourceMode.Online));
            var result = Game.HotUpdateManager.HotUpdateAsync(System.Threading.CancellationToken.None);
            Complete(result);
            Equal(HotUpdateResult.Ready, result.Result);
            Equal(ResourceMode.Offline, Game.Resource.ResourceManager.LastMode);
            Equal("baseline-resources", content.PackageVersion);
            ResetEntry();
        });
        Check("AOT entry has no reference to hot Tables or the Luban runtime", () =>
        {
            var references = typeof(GameEntry).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
            True(!references.Contains("Game.Data.Generated") && !references.Contains("Game.HotUpdate") && !references.Contains("Luban.Runtime"));
            Equal("Game.Data.Generated", typeof(cfg.Tables).Assembly.GetName().Name);
        });
        Check("HTTPS file roots are separated from the game TCP endpoint", () =>
        {
            var settings = HotUpdateReleaseConfiguration.CreateHotUpdateSettings();
            True(settings.remoteBaseUrl.StartsWith("https://15000.top/game-updates/manifests/"));
            True(string.IsNullOrEmpty(settings.remoteFilesBaseUrl));
            True(HotUpdateReleaseConfiguration.ResourceUrl("windows-x64", "DefaultPackage").StartsWith("https://15000.top/game-updates/assets/"));
            Equal(443, new Uri(settings.remoteBaseUrl).Port);
            Equal(22370, HotUpdateReleaseConfiguration.GameServerPort);
        });
        Check("volume and binding settings restore after an entry restart", () =>
        {
            ResetEntry();
            var entry = CreateEntry();
            GameSettings.SetMasterVolume(.4f);
            GameSettings.SetGroupVolume(AudioGroup.Music, .25f);
            Complete(GameSettings.RebindAsync("Move", 0));
            Complete(entry.ShutdownAsync());
            var next = CreateEntry();
            Equal(.4f, AudioManager.MasterVolume);
            Equal(.25f, AudioManager.GetGroupVolume(AudioGroup.Music));
            Equal("test-binding", InputManager.SaveBindingOverrides());
            Complete(next.ShutdownAsync());
            ResetEntry();
        });
        Check("pause and focus callbacks save current preferences", () =>
        {
            ResetEntry();
            var entry = CreateEntry();
            AudioManager.MasterVolume = .6f;
            UnityEngine.Object.Invoke(entry, "OnApplicationPause", true);
            Equal(.6f, LocalStorage.LoadJson<GamePreferences>("user-settings.json").master);
            AudioManager.MasterVolume = .8f;
            UnityEngine.Object.Invoke(entry, "OnApplicationFocus", false);
            Equal(.8f, LocalStorage.LoadJson<GamePreferences>("user-settings.json").master);
            ResetEntry();
        });
        Check("quit saves preferences before centralized service release without recreating managers", () =>
        {
            ResetEntry();
            var entry = CreateEntry();
            AudioManager.MasterVolume = .63f;
            UnityEngine.Object.Invoke(entry, "OnApplicationQuit");
            var saved = JsonUtility.FromJson<GamePreferences>(LocalStorage.Files["user-settings.json"]);
            Equal(.63f, saved.master);
            True(!InputManager.TryGetInstance(out _));
            True(string.IsNullOrEmpty(LocalStorage.RootDirectory));
            ResetEntry();
        });
        Check("bad preferences remain intact until an explicit settings change", () =>
        {
            ResetEntry();
            LocalStorage.Files["user-settings.json"] = "{\"master\":2,\"music\":1,\"sound\":1,\"voice\":1,\"ui\":1,\"bindings\":\"\"}";
            string bad = LocalStorage.Files["user-settings.json"];
            var entry = CreateEntry();
            GameSettings.Save();
            Equal(bad, LocalStorage.Files["user-settings.json"]);
            GameSettings.SetMasterVolume(.5f);
            Equal(.5f, LocalStorage.LoadJson<GamePreferences>("user-settings.json").master);
            Complete(entry.ShutdownAsync());
            ResetEntry();
        });
        Check("signed publication binds DLL bytes to the exact resource version", () =>
        {
            string temp = Path.Combine(Path.GetTempPath(), "signed-game-update-" + Guid.NewGuid().ToString("N"));
            string unsigned = Path.Combine(temp, "unsigned");
            string assets = Path.Combine(temp, "assets");
            string published = Path.Combine(temp, "published");
            Directory.CreateDirectory(unsigned);
            Directory.CreateDirectory(assets);
            try
            {
                GameReleaseBuild.EnsureSigningKey();
                GameReleaseBuild.RecordResources("resources-7", assets);
                byte[] bytes = { 1, 2, 3 };
                string dll = Path.Combine(unsigned, "Game.HotUpdate.dll.bytes");
                File.WriteAllBytes(dll, bytes);
                File.WriteAllText(Path.Combine(assets, "DefaultPackage_resources-7.bytes"), "resource manifest");
                File.WriteAllText(Path.Combine(assets, "OutputCache"), "Unity debug manifest");
                File.WriteAllText(Path.Combine(assets, "OutputCache.manifest"), "Unity debug text");
                File.WriteAllText(Path.Combine(assets, "DefaultPackage.version"), "resources-7");
                var manifest = new ReleaseManifest
                {
                    appId = Application.identifier,
                    platform = "windows-x64",
                    channel = HotUpdateReleaseConfiguration.Channel,
                    baselineId = "native-baseline",
                    version = 2,
                    assemblies = new[]
                    {
                        new ReleaseFile
                        {
                            assemblyName = "Game.HotUpdate", fileName = "Game.HotUpdate.dll.bytes",
                            size = bytes.Length, sha256 = ReleasePolicy.Sha256(bytes)
                        }
                    },
                    aotMetadata = Array.Empty<ReleaseFile>(),
                    content = new ReleaseContent
                    {
                        packageName = "DefaultPackage",
                        version = "resources-7",
                        codeInResources = true
                    }
                };
                File.WriteAllText(Path.Combine(unsigned, "manifest.json"), JsonUtility.ToJson(manifest));
                GameReleaseBuild.PublishUnsigned(unsigned, assets, published);
                string latest = Directory.GetFiles(Path.Combine(published, "manifests"), "release.json", SearchOption.AllDirectories).Single();
                string envelopeText = File.ReadAllText(latest);
                var envelope = JsonUtility.FromJson<SignedEnvelope>(envelopeText);
                byte[] payload = ReleasePolicy.VerifyEnvelope(envelope, GameReleaseBuild.CreateBuildSettings().trustedKeys);
                Equal("resources-7", JsonUtility.FromJson<ReleaseManifest>(Encoding.UTF8.GetString(payload)).content.version);
                True(!Directory.Exists(Path.Combine(published, "patches")));
                True(Directory.GetFiles(published, "*.xml", SearchOption.AllDirectories).Length == 0);
                True(Directory.GetFiles(published, "OutputCache*", SearchOption.AllDirectories).Length == 0);
                True(Directory.GetFiles(published, "*.version", SearchOption.AllDirectories).Length == 0);
                File.WriteAllBytes(dll, new byte[] { 9 });
                Throws<InvalidDataException>(() => GameReleaseBuild.PublishUnsigned(unsigned, assets, published));
                Equal(envelopeText, File.ReadAllText(latest));
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        });
    }
}
