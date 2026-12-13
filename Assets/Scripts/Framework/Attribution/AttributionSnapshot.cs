using System;

namespace Game.Framework.Attribution
{
    /// <summary>归因结果的快照，包含广告来源、活动、广告组、素材和自然量标记。</summary>
    public sealed class AttributionSnapshot
    {
        public string Provider { get; }
        public string Network { get; }
        public string Campaign { get; }
        public string Adgroup { get; }
        public string Creative { get; }
        public bool? IsOrganic { get; }

        public AttributionSnapshot(string provider, string network, string campaign, string adgroup, string creative, bool? isOrganic)
        {
            Provider = provider ?? throw new ArgumentNullException(nameof(provider));
            Network = network;
            Campaign = campaign;
            Adgroup = adgroup;
            Creative = creative;
            IsOrganic = isOrganic;
        }
    }
}
