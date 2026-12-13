using System.Threading;
using System.Threading.Tasks;
using Game.Framework.UI;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>打开游戏登录页；真实账号系统接入前只负责进入 Rabbit 展示场景。</summary>
    public static class GameLogin
    {
        /// <summary>使用 UI 框架把登录页设为当前根页面。</summary>
        public static async Task<bool> OpenAsync(CancellationToken token = default)
        {
            var pages = UIManager.Pages;
            if (pages == null)
            {
                GameLog.Error("UIManager is unavailable for the login page.");
                return false;
            }

            var handle = await pages.ResetToAsync(UIKeys.Login, cancellationToken: token);
            return handle.IsValid;
        }
    }
}
