#nullable enable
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
        /// <summary>把窗口打开的取消令牌传给资源系统；取消或失败返回空，成功持有一次引用。</summary>
        public async Task<GameObject?> LoadAsync(string location, CancellationToken token = default)
        {
            return await ResourceManager.LoadAssetAsync<GameObject>(location, token);
        }

        /// <summary>归还 UI 工厂取得的一次 prefab 引用；缓存中仍存活的窗口不能提前调用。</summary>
        public void Release(GameObject prefab)
        {
            if (!ResourceManager.Release(prefab))
            {
                GameLog.Warn("UI prefab has no resource reference to release: " + (prefab == null ? "null" : prefab.name));
            }
        }
    }
}
