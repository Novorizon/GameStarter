using Game.Framework.UI;

namespace Game
{
    /// <summary>主程序集拥有的类型化 UI 资源地址。</summary>
    public static class UIKeys
    {
        /// <summary>资源和代码准备完成后显示的 PC 登录页。</summary>
        public static readonly UIKey<LoginPage> Login = new UIKey<LoginPage>("Common/UI/LoginPC/LoginPage");
    }
}
