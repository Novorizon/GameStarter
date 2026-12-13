using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Game.Framework;
using Game.Resource;
using UnityEngine.U2D;

namespace Game.HotUpdate
{
    public sealed partial class HotGame
    {
        // Unity 没有逐窗口的解绑通知，同一 Tag 在本次游戏期间共享一份加载引用。
        private readonly Dictionary<string, Task<Asset<SpriteAtlas>>> spriteAtlases = new Dictionary<string, Task<Asset<SpriteAtlas>>>();

        private void SubscribeSpriteAtlases()
        {
            SpriteAtlasManager.atlasRequested += RequestSpriteAtlas;
        }

        private void RequestSpriteAtlas(string tag, Action<SpriteAtlas> bind)
        {
            if (!spriteAtlases.TryGetValue(tag, out var loading) || (loading.IsCompleted && (!loading.IsCompletedSuccessfully || loading.Result == null)))
            {
                loading = ResourceManager.LoadAssetAsync<SpriteAtlas>($"Assets/Arts/Common/UI/Atlases/{tag}.spriteatlas");
                spriteAtlases[tag] = loading;
            }

            BindSpriteAtlasAsync(loading, bind).Forget();
        }

        private async Task BindSpriteAtlasAsync(Task<Asset<SpriteAtlas>> loading, Action<SpriteAtlas> bind)
        {
            var atlas = await loading;
            if (!stopped && atlas != null)
            {
                bind(atlas.Value);
            }
        }

        private void ReleaseSpriteAtlases()
        {
            SpriteAtlasManager.atlasRequested -= RequestSpriteAtlas;
            foreach (var loading in spriteAtlases.Values)
            {
                ReleaseSpriteAtlasAsync(loading).Forget();
            }
            // 尚未完成的加载由紧随其后的 ResourceManager.ShutdownAsync 统一取消。
            spriteAtlases.Clear();
        }

        private static async Task ReleaseSpriteAtlasAsync(Task<Asset<SpriteAtlas>> loading)
        {
            var atlas = await loading;
            atlas?.Dispose();
        }
    }
}
