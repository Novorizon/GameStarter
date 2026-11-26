using UnityEngine;

namespace Game
{
    /// <summary>集中保存游戏服务器和 YooAsset CDN 的固定地址。</summary>
    public static class HotUpdateReleaseConfiguration
    {
        public const string DownloadRoot = "https://15000.top/game-updates/";
        public const string GameServerHost = "15000.top";
        public const int GameServerPort = 22370;
        private const string DefaultAppId = "com.Novorizon.GameStarter";

        /// <summary>使用 Unity 的应用标识。未配置时使用 GameStarter 的默认标识。</summary>
        public static string AppId
        {
            get
            {
                string identifier = Application.identifier;
                return string.IsNullOrWhiteSpace(identifier) ? DefaultAppId : identifier;
            }
        }

        /// <summary>按应用标识、平台和包名拼出 YooAsset 资源目录的 CDN 地址。</summary>
        public static string ResourceUrl(string platform, string package)
        {
            return DownloadRoot + "assets/" + AppId + "/" + platform + "/" + package + "/";
        }
    }
}
