using System;
using System.Linq;
using UnityEditor;
using YooAsset.Editor;

namespace Game.Editor
{
    /// <summary>把 HotGame DLL、AOT 元数据和代码清单采集到普通 YooAsset 资源包。</summary>
    public static class GameCodeResources
    {
        public const string Output = "Assets/GameAssets/HotUpdate";

        /// <summary>设置代码资源分组和逐文件打包规则，返回采集配置是否发生变化。</summary>
        public static bool EnsureCollector(AssetBundleCollectorPackage package)
        {
            bool changed = false;
            var group = package.Groups.SingleOrDefault(value => value.GroupName == "GameStarterCode");
            if (group == null)
            {
                group = new AssetBundleCollectorGroup { GroupName = "GameStarterCode", AssetTags = "code" };
                package.Groups.Add(group);
                changed = true;
            }

            var collector = group.Collectors.SingleOrDefault(value => value.CollectPath == Output);
            if (collector == null)
            {
                collector = new AssetBundleCollector { CollectPath = Output };
                group.Collectors.Add(collector);
                changed = true;
            }

            string guid = AssetDatabase.AssetPathToGUID(Output);
            if (collector.AddressRuleName != nameof(GameCodeAddressRule)
                || collector.FilterRuleName != nameof(GameCodeFilterRule)
                || collector.PackRuleName != nameof(PackSeparately)
                || collector.CollectorType != ECollectorType.MainAssetCollector
                || collector.CollectorGUID != guid)
            {
                collector.AddressRuleName = nameof(GameCodeAddressRule);
                collector.FilterRuleName = nameof(GameCodeFilterRule);
                collector.PackRuleName = nameof(PackSeparately);
                collector.CollectorType = ECollectorType.MainAssetCollector;
                collector.CollectorGUID = guid;
                changed = true;
            }

            return changed;
        }
    }

    /// <summary>为随 YooAsset 发布的 DLL 和 AOT 元数据提供稳定地址。</summary>
    public sealed class GameCodeAddressRule : IAddressRule
    {
        /// <summary>将基线目录与文件名映射到 HotUpdate 地址，保留 .dll.bytes 后缀。</summary>
        public string GetAssetAddress(AddressRuleData data)
        {
            string path = data.AssetPath.Replace('\\', '/');
            if (!path.StartsWith(GameCodeResources.Output + "/", StringComparison.Ordinal))
            {
                throw new ArgumentException("Code resources must be beneath " + GameCodeResources.Output);
            }

            return "HotUpdate/" + path.Substring(GameCodeResources.Output.Length + 1);
        }
    }

    /// <summary>限制代码资源分组只采集代码清单、DLL 和 AOT 元数据。</summary>
    public sealed class GameCodeFilterRule : IFilterRule
    {
        /// <summary>使用 TextAsset 类型查找候选代码文件。</summary>
        public string FindAssetType => "TextAsset";
        /// <summary>采集 code.json 和 .dll.bytes 文件。</summary>
        public bool IsCollectAsset(FilterRuleData data)
        {
            return data.AssetPath.EndsWith(".dll.bytes", StringComparison.Ordinal)
                || data.AssetPath.EndsWith("/code.json", StringComparison.Ordinal);
        }
    }
}
