using System.Collections.Generic;
using Game.Framework.Payments;
using Game.Framework.Payments.UnityIap;
using UnityEngine;

namespace Game.PlatformServices.UnityIap
{
    /// <summary>在受支持商店的移动平台创建 IAP 服务。</summary>
    public static class IapFactory
    {
        /// <summary>商品表和验单发货服务配置完整时，创建并持有相应的原生商店。</summary>
        public static IapManager Create(NativeStore store, IReadOnlyCollection<StoreProduct> catalog, IPurchaseFulfillment fulfillment)
        {
            bool supportedStore = (store == NativeStore.Apple && Application.platform == RuntimePlatform.IPhonePlayer)
                || (store == NativeStore.GooglePlay && Application.platform == RuntimePlatform.Android);
            if (!supportedStore || catalog == null || catalog.Count == 0 || fulfillment == null)
            {
                return null;
            }

            return new IapManager(new UnityIapStore(store, catalog), fulfillment, ownsStore: true);
        }
    }
}
