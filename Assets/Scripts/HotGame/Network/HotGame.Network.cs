using Game.Framework.Network;
using Game.HotUpdate.Client.Protocol;

namespace Game.HotUpdate
{
    public sealed partial class HotGame
    {
        /// <summary>游戏服参数随热更代码发布，通信密钥由调用方提供。</summary>
        internal static NetworkConfig CreateNetworkConfig(string keyBase64)
        {
            return new NetworkConfig
            {
                Host = "15000.top",
                Port = 22370,
                KeyBase64 = keyBase64,
                HeartbeatMessageId = (int)MessageId.Heartbeat
            };
        }
    }
}
