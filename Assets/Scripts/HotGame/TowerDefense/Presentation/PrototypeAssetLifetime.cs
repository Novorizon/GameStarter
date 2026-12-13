using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.HotUpdate
{
    /// <summary>原生 UI 销毁完成后再归还仍在绘制的资源和业务对象。</summary>
    public sealed class PrototypeAssetLifetime : MonoBehaviour
    {
        private readonly List<IDisposable> owned = new List<IDisposable>();

        public void Own(List<IDisposable> owned)
        {
            this.owned.AddRange(owned);
            owned.Clear();
        }

        private void OnDestroy()
        {
            foreach (var item in owned)
            {
                item.Dispose();
            }

            owned.Clear();
        }
    }
}
