using System;

namespace Game.Framework.Data
{
    /// <summary>DataManager 的表文件清单，字段对应 manifest.json。</summary>
    [Serializable]
    public sealed class LubanManifest
    {
        public int version;
        public string format;
        public LubanFile[] files;
    }

    /// <summary>一张表的 Luban 文件名和 ResourceManager 加载地址。</summary>
    [Serializable]
    public sealed class LubanFile
    {
        public string name;
        public string location;
    }
}
