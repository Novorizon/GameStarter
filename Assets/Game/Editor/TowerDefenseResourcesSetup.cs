using System;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>配置塔防地图贴图和关卡目标文件的采集规则。</summary>
    [InitializeOnLoad]
    public static class TowerDefenseResourcesSetup
    {
        /// <summary>待 Editor 初始化完成后同步塔防资源采集配置。</summary>
        static TowerDefenseResourcesSetup()
        {
            EditorApplication.delayCall += EnsureConfigured;
        }

        /// <summary>将塔防地图和目标配置登记到默认资源包，按各自分包规则打包。</summary>
        public static void EnsureConfigured()
        {
            var package = AssetBundleCollectorSettingData.Setting.Packages.SingleOrDefault(value => value.PackageName == GameDataPaths.PackageName);
            if (package == null)
            {
                GameDataSetup.EnsureConfigured();
                package = AssetBundleCollectorSettingData.Setting.Packages.Single(value => value.PackageName == GameDataPaths.PackageName);
            }

            bool changed = false;
            foreach (string map in new[] { "Map", "Sluice", "Ridge", "Lighthouse", "PondTerrace", "CliffCrossing", "WaterfallRidge", "TwinApproach" })
            {
                changed |= ResourceCollectorSetup.SetGroup(
                    package,
                    "TowerDefenseMaps",
                    "maps",
                    "Assets/GameAssets/TowerDefense/Art/" + map + ".png",
                    nameof(PackSeparately),
                    nameof(TowerDefenseAddressRule));
            }

            changed |= ResourceCollectorSetup.SetGroup(
                package,
                "TowerDefenseObjectives",
                "maps",
                "Assets/GameAssets/TowerDefense/Maps",
                nameof(PackDirectory),
                nameof(TowerDefenseAddressRule));

            if (changed)
            {
                AssetBundleCollectorSettingData.SaveFile();
            }
        }


    }

    /// <summary>将塔防源码路径转换成 TowerDefense 目录下的 YooAsset 地址。</summary>
    public sealed class TowerDefenseAddressRule : IAddressRule
    {
        /// <summary>保留 TowerDefense 下的相对路径并去掉文件扩展名。</summary>
        public string GetAssetAddress(AddressRuleData data)
        {
            const string prefix = "Assets/GameAssets/";
            string path = data.AssetPath.Replace('\\', '/');
            if (!path.StartsWith(prefix + "TowerDefense/", StringComparison.Ordinal))
            {
                throw new ArgumentException("Tower defense resources must be below Assets/GameAssets/TowerDefense");
            }

            string relative = path.Substring(prefix.Length);
            return relative.Substring(0, relative.Length - System.IO.Path.GetExtension(relative).Length);
        }
    }
}
