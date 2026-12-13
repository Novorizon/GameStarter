using System;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>配置共用界面、启动素材、字体和材质的 YooAsset 采集规则。</summary>
    [InitializeOnLoad]
    public static class ClientResourcesSetup
    {
        internal const string HudFontAssetPath = "Assets/Arts/Common/Fonts/BattleHudMedium.asset";
        internal const string HudBoldFontAssetPath = "Assets/Arts/Common/Fonts/BattleHudBold.asset";

        /// <summary>待 Editor 初始化完成后同步共用资源采集配置。</summary>
        static ClientResourcesSetup()
        {
            EditorApplication.delayCall += EnsureConfigured;
        }

        /// <summary>将共用界面、出征图像、已生成的字体和材质登记到默认资源包。</summary>
        public static void EnsureConfigured()
        {
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(value => value.PackageName == GameResourceBuild.PackageName);
            bool changed = false;
            var commonUiPaths = new[]
            {
                "UI/Icons.png", "UI/Panel.png", "UI/Avatar.png", "UI/AvatarShore.png", "UI/AvatarEmber.png", "UI/BattleHud.png", "UI/CampHud.png",
                "Startup/Background.bytes", "Startup/Layout.json"
            };
            foreach (var path in commonUiPaths)
            {
                changed |= ResourceCollectorSetup.SetGroup(
                    package,
                    "ClientUI",
                    "ui",
                    "Assets/Arts/Common/" + path,
                    nameof(PackDirectory),
                    nameof(ClientAddressRule));
            }

            const string atlasFolder = "Assets/Arts/Common/UI/Atlases";
            if (AssetDatabase.IsValidFolder(atlasFolder))
            {
                changed |= ResourceCollectorSetup.SetGroup(package, "ClientUI", "ui", atlasFolder, nameof(PackSeparately), nameof(ClientAddressRule));
            }

            foreach (string texture in new[] { "ExpeditionBackdrop", "ExpeditionBanner", "ExpeditionGlyphs" })
            {
                changed |= ResourceCollectorSetup.SetGroup(
                    package,
                    "ExpeditionUI",
                    "ui",
                    "Assets/Arts/Common/UI/" + texture + ".png",
                    nameof(PackSeparately),
                    nameof(ClientAddressRule));
            }

            changed |= ResourceCollectorSetup.SetGroup(
                package,
                "ClientFonts",
                "fonts",
                "Assets/Arts/Common/Fonts/GameUI.asset",
                nameof(PackSeparately),
                nameof(ClientAddressRule));
            foreach (string font in new[] { HudFontAssetPath, HudBoldFontAssetPath })
            {
                if (!string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(font)))
                {
                    changed |= ResourceCollectorSetup.SetGroup(package, "ClientFonts", "fonts", font, nameof(PackSeparately), nameof(ClientAddressRule));
                }
            }

            foreach (string material in new[] { "WorldLit", "WorldSprite" })
            {
                changed |= ResourceCollectorSetup.SetGroup(
                    package,
                    "ClientRendering",
                    "rendering",
                    "Assets/Arts/Common/Rendering/" + material + ".mat",
                    nameof(PackDirectory),
                    nameof(ClientAddressRule));
            }
            if (changed)
            {
                AssetBundleCollectorSettingData.SaveFile();
            }
        }
    }

    /// <summary>将共用资源路径转换成 Common 目录下的 YooAsset 地址。</summary>
    public sealed class ClientAddressRule : IAddressRule
    {
        /// <summary>保留 Common 下的相对路径并去掉文件扩展名。</summary>
        public string GetAssetAddress(AddressRuleData data)
        {
            const string prefix = "Assets/Arts/";
            string path = data.AssetPath.Replace('\\', '/');
            if (!path.StartsWith(prefix + "Common/", StringComparison.Ordinal))
            {
                throw new ArgumentException("Client resources must be below Assets/Arts/Common.");
            }

            string relative = path.Substring(prefix.Length);
            return relative.Substring(0, relative.Length - System.IO.Path.GetExtension(relative).Length);
        }
    }
}
