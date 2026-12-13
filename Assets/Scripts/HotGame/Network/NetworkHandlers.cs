using Game.Framework.Event;
using Game.Framework.Network;
using Game.HotUpdate.Client.Protocol;

namespace Game.HotUpdate
{
    /// <summary>全局通知只在启动时注册一次，切服保留，随 NetworkManager.Release 统一退订。</summary>
    internal static class NetworkHandlers
    {
        internal static void Register()
        {
            NetworkManager.Subscribe<ServerNotice>((int)MessageId.ServerNotice, OnServerNotice);
        }

        private static void OnServerNotice(ServerNotice notice)
        {
            EventManager.Notify(MessageId.ServerNotice, notice);
        }
    }
}
