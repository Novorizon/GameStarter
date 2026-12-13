using System;

namespace Game.Framework.HotUpdate
{
    /// <summary>YooAsset 中随资源发布的代码清单。地址顺序即加载顺序。</summary>
    [Serializable]
    public sealed class HotGameCodeLayout
    {
        public const string Address = "HotUpdate/code.json";
        public const string EntryType = "Game.HotUpdate.HotGame";
        public string entryType;
        public string[] aotMetadata;
        public string[] assemblies;
    }
}
