using System;
using System.IO;
using UnityEngine;
using GameLog = Game.Framework.Logger;

namespace Game
{
    /// <summary>已通过资源系统加载的启动图片可供下次启动使用；不缓存或执行代码。</summary>
    public static class StartupArtwork
    {
        private static string CachedPath => Path.Combine(Application.persistentDataPath, "GameStarterStartup", "background.png");
        private static string LayoutPath => Path.Combine(Application.persistentDataPath, "GameStarterStartup", "layout.json");

        /// <summary>将图片字节解码为运行时纹理。调用方负责销毁成功创建的纹理，解码失败时返回空值。</summary>
        public static Texture2D CreateTexture(byte[] bytes)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (bytes == null || bytes.Length == 0 || !ImageConversion.LoadImage(texture, bytes, true))
            {
                UnityEngine.Object.Destroy(texture);
                GameLog.Warn("The background is not a supported image.");
                return null;
            }

            return texture;
        }

        /// <summary>优先读取上次缓存的背景，失败时使用内置图片。owned 表示调用方是否拥有纹理。</summary>
        public static Texture2D LoadBackground(out bool owned)
        {
            owned = false;
            try
            {
                if (File.Exists(CachedPath))
                {
                    var texture = CreateTexture(File.ReadAllBytes(CachedPath));
                    if (texture != null)
                    {
                        owned = true;
                        return texture;
                    }
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                GameLog.Warn("Could not load the previous startup picture: " + error.Message);
            }

            return Resources.Load<Texture2D>("Bootstrap/Background");
        }

        /// <summary>读取缓存或内置的布局配置，缺失、损坏或版本不兼容时返回默认布局。</summary>
        public static StartupLayout LoadLayout()
        {
            try
            {
                var builtin = Resources.Load<TextAsset>("Bootstrap/Layout");
                if (File.Exists(LayoutPath))
                {
                    var cached = JsonUtility.FromJson<StartupLayout>(File.ReadAllText(LayoutPath));
                    if (cached != null && cached.version == 2 && cached.widgets != null)
                    {
                        return cached;
                    }
                }

                var layout = string.IsNullOrWhiteSpace(builtin?.text) ? null : JsonUtility.FromJson<StartupLayout>(builtin.text);
                return layout != null && layout.version == 2 && layout.widgets != null ? layout : new StartupLayout();
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                GameLog.Warn("Could not load the startup layout: " + error.Message);
                return new StartupLayout();
            }
        }

        /// <summary>保存本次启动主题供下次使用。遇到不支持的布局版本时保留现有缓存。</summary>
        public static void CacheTheme(byte[] bytes, string layoutJson)
        {
            try
            {
                var layout = JsonUtility.FromJson<StartupLayout>(layoutJson);
                if (layout == null || layout.version != 2)
                {
                    GameLog.Warn("Unsupported startup layout version; the previous startup theme was preserved.");
                    return;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(CachedPath));
                string temporary = CachedPath + ".pending";
                File.WriteAllBytes(temporary, bytes);
                File.Copy(temporary, CachedPath, true);
                File.Delete(temporary);
                File.WriteAllText(LayoutPath, layoutJson);
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is ArgumentException)
            {
                GameLog.Warn("Could not preserve the startup picture: " + error.Message);
            }
        }
    }
}
