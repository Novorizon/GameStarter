using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Game.Framework;
using Game.Framework.Audio;
using Game.Framework.Input;
using Game.Framework.Storage;

namespace Game
{
    [Serializable]
    public sealed class GamePreferences
    {
        public float master = 1;
        public float music = 1;
        public float sound = 1;
        public float voice = 1;
        public float ui = 1;
        public string bindings = "";
    }

    public static class GameSettings
    {
        private const string FileName = "user-settings.json";
        private static bool initialized;
        private static bool restoreFailed;

        /// <summary>游戏设置是否已经载入并可供修改。</summary>
        public static bool IsInitialized => initialized;

#if UNITY_EDITOR
        /// <summary>关闭 Domain Reload 时结束上一轮设置生命周期。</summary>
        static GameSettings()
        {
            EditorStaticReset.Register(Shutdown);
        }
#endif

        public static void Initialize()
        {
            if (initialized)
            {
                return;
            }

            initialized = true;
            if (!LocalStorage.Exists(FileName))
            {
                return;
            }

            try
            {
                var value = LocalStorage.LoadJson<GamePreferences>(FileName);
                if (value == null)
                {
                    throw new InvalidDataException("Saved game settings are empty.");
                }

                Validate(value.master);
                Validate(value.music);
                Validate(value.sound);
                Validate(value.voice);
                Validate(value.ui);
                AudioManager.MasterVolume = value.master;
                AudioManager.SetGroupVolume(AudioGroup.Music, value.music);
                AudioManager.SetGroupVolume(AudioGroup.Sound, value.sound);
                AudioManager.SetGroupVolume(AudioGroup.Voice, value.voice);
                AudioManager.SetGroupVolume(AudioGroup.UI, value.ui);
                if (!string.IsNullOrWhiteSpace(value.bindings))
                {
                    InputManager.LoadBindingOverrides(value.bindings);
                }
            }
            catch (Exception error) when (error is IOException || error is ArgumentException || error is InvalidOperationException)
            {
                restoreFailed = true;
                Logger.Exception(error);
            }
        }

        public static void SetMasterVolume(float value, bool saveImmediately = true)
        {
            EnsureUsable();
            Validate(value);
            restoreFailed = false;
            AudioManager.MasterVolume = value;
            if (saveImmediately)
            {
                Save();
            }
        }

        public static void SetGroupVolume(AudioGroup group, float value, bool saveImmediately = true)
        {
            EnsureUsable();
            Validate(value);
            restoreFailed = false;
            AudioManager.SetGroupVolume(group, value);
            if (saveImmediately)
            {
                Save();
            }
        }

        public static async Task RebindAsync(string action, int bindingIndex, CancellationToken token = default)
        {
            EnsureUsable();
            await InputManager.RebindAsync(action, bindingIndex, token);
            token.ThrowIfCancellationRequested();
            restoreFailed = false;
            Save();
        }

        public static void Save()
        {
            if (!initialized || restoreFailed)
            {
                return;
            }

            if (string.IsNullOrEmpty(LocalStorage.RootDirectory))
            {
                return;
            }

            LocalStorage.SaveJson(FileName, new GamePreferences
            {
                master = AudioManager.MasterVolume,
                music = AudioManager.GetGroupVolume(AudioGroup.Music),
                sound = AudioManager.GetGroupVolume(AudioGroup.Sound),
                voice = AudioManager.GetGroupVolume(AudioGroup.Voice),
                ui = AudioManager.GetGroupVolume(AudioGroup.UI),
                bindings = InputManager.SaveBindingOverrides()
            });
        }

        private static void EnsureUsable()
        {
            if (!initialized)
            {
                throw new InvalidOperationException("Initialize GameSettings before changing preferences.");
            }
        }

        private static void Validate(float value)
        {
            if (float.IsNaN(value) || value < 0 || value > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        public static void Shutdown()
        {
            if (!initialized)
            {
                return;
            }

            try
            {
                Save();
            }
            finally
            {
                initialized = false;
                restoreFailed = false;
            }
        }
    }
}
