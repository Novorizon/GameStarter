using System;

namespace Game
{
    /// <summary>启动画面的布局数据，包含格式版本和按名称匹配的控件配置。</summary>
    [Serializable]
    public sealed class StartupLayout
    {
        public int version = 2;
        public StartupWidget[] widgets = Array.Empty<StartupWidget>();
    }

    /// <summary>单个启动控件的归一化锚点及可选文字样式。</summary>
    [Serializable]
    public sealed class StartupWidget
    {
        public string name;
        public float left;
        public float bottom;
        public float right;
        public float top;
        public int size;
        public string text;
        public string color;
    }
}
