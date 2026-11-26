using Game.Framework.Ads.AppLovin;
using UnityEngine;

namespace Game.PlatformServices.AppLovin
{
    /// <summary>为当前发行版本创建广告服务，调用方负责初始化和释放。</summary>
    public static class AdFactory
    {
        /// <summary>广告渠道配置完整且用户同意隐私政策时创建广告服务。</summary>
        public static AdManager Create(bool sdkKeyConfigured, AdPlacement placement, bool privacyConsent, string rewardUserId = "")
        {
            bool isMobilePlayer = Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer;
            if (!isMobilePlayer || !sdkKeyConfigured || placement == null || !privacyConsent)
            {
                return null;
            }

            return new AdManager(privacyConsent, rewardUserId);
        }
    }
}
