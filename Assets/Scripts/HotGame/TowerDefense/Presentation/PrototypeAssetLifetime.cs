using System;
using System.Collections.Generic;
using Game.Resource;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>原生 UI 销毁完成后再归还仍在绘制的资源和业务对象。</summary>
    public sealed class PrototypeAssetLifetime : MonoBehaviour
    {
        private readonly List<IDisposable> owned = new List<IDisposable>();
        private readonly List<UnityEngine.Object> assets = new List<UnityEngine.Object>();

        public void Own(List<IDisposable> owned)
        {
            this.owned.AddRange(owned);
            owned.Clear();
        }

        /// <summary>接管资源引用，组件销毁时逐个归还给 ResourceManager。</summary>
        public void OwnAssets(List<UnityEngine.Object> assets)
        {
            this.assets.AddRange(assets);
            assets.Clear();
        }

        private void OnDestroy()
        {
            foreach (var asset in assets)
            {
                ResourceManager.Release(asset);
            }

            assets.Clear();
            foreach (var item in owned)
            {
                item.Dispose();
            }

            owned.Clear();
        }
    }
}
