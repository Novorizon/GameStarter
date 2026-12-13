#nullable enable
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Game.Resource;
using Game.Framework.UI;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>连接独立 UI 包与资源系统，转发取消和引用归还；窗口实例及缓存仍由 UI 工厂管理。</summary>
    public sealed class YooAssetUIAssetLoader : IUIAssetLoader
    {
        // IUIAssetLoader 只传递 GameObject，每次成功打开的独立引用保留到工厂归还 prefab。
        private readonly List<Asset<GameObject>> prefabs = new List<Asset<GameObject>>();

        /// <summary>把窗口打开的取消令牌传给资源系统；取消或失败返回空，成功持有一次引用。</summary>
        public async Task<GameObject?> LoadAsync(string location, CancellationToken token = default)
        {
            var asset = await ResourceManager.LoadAssetAsync<GameObject>(location, token);
            if (asset == null)
            {
                return null;
            }

            prefabs.Add(asset);
            return asset.Value;
        }

        /// <summary>归还 UI 工厂取得的一次 prefab 引用；缓存中仍存活的窗口不能提前调用。</summary>
        public void Release(GameObject prefab)
        {
            for (int i = prefabs.Count - 1; i >= 0; i--)
            {
                var asset = prefabs[i];
                if (ReferenceEquals(asset.Value, prefab))
                {
                    prefabs.RemoveAt(i);
                    asset.Dispose();
                    return;
                }
            }

            GameLog.Warn("UI prefab has no resource reference to release: " + (prefab == null ? "null" : prefab.name));
        }
    }
}
