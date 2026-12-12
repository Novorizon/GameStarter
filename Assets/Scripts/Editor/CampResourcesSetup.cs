using System;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>配置营地地图与剧情文件的 YooAsset 采集规则。</summary>
    [InitializeOnLoad]
    public static class CampResourcesSetup
    {
        /// <summary>待 Editor 初始化完成后同步营地采集配置。</summary>
        static CampResourcesSetup()
        {
            EditorApplication.delayCall += EnsureConfigured;
        }

        /// <summary>将营地地图和各段剧情登记到默认资源包，仅在配置变化时保存。</summary>
        public static void EnsureConfigured()
        {
            var package = AssetBundleCollectorSettingData.Setting.Packages.Single(value => value.PackageName == GameResourceBuild.PackageName);
            bool changed = ResourceCollectorSetup.SetGroup(
                package,
                "CampMaps",
                "maps",
                "Assets/Arts/Camp/Art/Island.png",
                nameof(PackDirectory),
                nameof(CampAddressRule));
            changed |= ResourceCollectorSetup.SetGroup(
                package,
                "CampStory",
                "story",
                "Assets/GameAssets/Camp/Story/Arrival.json",
                nameof(PackDirectory),
                nameof(CampAddressRule));
            changed |= ResourceCollectorSetup.SetGroup(
                package,
                "CampStory",
                "story",
                "Assets/GameAssets/Camp/Story/Outpost.json",
                nameof(PackDirectory),
                nameof(CampAddressRule));
            changed |= ResourceCollectorSetup.SetGroup(
                package,
                "CampStory",
                "story",
                "Assets/GameAssets/Camp/Story/TideCampaign.json",
                nameof(PackDirectory),
                nameof(CampAddressRule));
            if (changed)
            {
                AssetBundleCollectorSettingData.SaveFile();
            }
        }
    }

    /// <summary>将营地源码路径转换成 Camp 目录下的 YooAsset 地址。</summary>
    public sealed class CampAddressRule : IAddressRule
    {
        /// <summary>保留 Camp 下的相对路径并去掉文件扩展名。</summary>
        public string GetAssetAddress(AddressRuleData data)
        {
            const string artRoot = "Assets/Arts/";
            const string contentRoot = "Assets/GameAssets/";
            string path = data.AssetPath.Replace('\\', '/');
            string prefix = path.StartsWith(artRoot + "Camp/Art/", StringComparison.Ordinal) ? artRoot : contentRoot;
            if (prefix == contentRoot && !path.StartsWith(contentRoot + "Camp/Story/", StringComparison.Ordinal))
            {
                throw new ArgumentException("Camp resources must be below Assets/Arts/Camp/Art or Assets/GameAssets/Camp/Story.");
            }

            string relative = path.Substring(prefix.Length);
            return relative.Substring(0, relative.Length - System.IO.Path.GetExtension(relative).Length);
        }
    }
}
