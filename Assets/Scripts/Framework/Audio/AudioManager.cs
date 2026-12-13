using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Game.Framework.Audio
{
    /// <summary>音源统一管理和回收。AudioClip 由调用者或资源系统持有，播放期间必须保持有效。</summary>
    /// <remarks>集中管理播放实例、音量分组和 AudioSource 复用。</remarks>
    public sealed partial class AudioManager : MonoSingleton<AudioManager>
    {
        /// <summary>播放音频。无法播放时返回无效句柄。</summary>
        public static AudioHandle Play(
            AudioClip clip,
            AudioGroup group = AudioGroup.Sound,
            bool loop = false,
            float volume = 1,
            float pitch = 1,
            Vector3? position = null,
            Action<AudioHandle> completed = null)
        {
            return Play(new AudioOptions(clip, group, loop, volume, pitch, position, completed));
        }

        /// <summary>按指定参数播放音频。无法播放时返回无效句柄。</summary>
        public static AudioHandle Play(AudioOptions options)
        {
            if (!ValidateGroup(options.Group) || !ValidateVolume(options.Volume))
            {
                return default;
            }

            if (!(options.Pitch > 0 && options.Pitch <= 3))
            {
                Logger.Error("音频音高必须大于 0 且不超过 3。");
                return default;
            }

            return Instance?.PlayVoice(
                options.Clip,
                options.Group,
                options.Loop,
                options.Volume,
                options.Pitch,
                options.Position,
                options.Completed) ?? default;
        }

        /// <summary>读取指定分组的音量系数，范围为 0 到 1。</summary>
        public static float GetGroupVolume(AudioGroup group)
        {
            return ValidateGroup(group) ? Instance?.groupVolumes[(int)group] ?? 0 : 0;
        }

        /// <summary>修改分组音量并立即应用到已有播放，之后的新播放也使用该音量。</summary>
        public static void SetGroupVolume(AudioGroup group, float volume) => Instance?.SetOutputVolume(volume, group);

        /// <summary>暂停全部音源。全局暂停期间发起的新播放也会立即暂停。</summary>
        public static void PauseAll() => Instance?.SetPaused(true);

        /// <summary>解除全局暂停，单独暂停的播放继续保持暂停。</summary>
        public static void ResumeAll() => Instance?.SetPaused(false);

        /// <summary>停止指定分组的播放，group 为 null 时停止所有分组。主动停止不触发自然播放完成回调。</summary>
        public static void StopAll(AudioGroup? group = null)
        {
            if (!TryGetInstance(out var audio) || !audio.CanControl() || (group.HasValue && !ValidateGroup(group.Value)))
            {
                return;
            }

            foreach (long id in new List<long>(audio.voices.Keys))
            {
                if (!group.HasValue || audio.voices[id].Group == group.Value)
                {
                    audio.Stop(id);
                }
            }
        }

        /// <summary>路由同时作用于当前播放和之后的新播放，null 恢复直接输出。</summary>
        public static void SetMixerGroup(AudioGroup group, AudioMixerGroup mixerGroup) => Instance?.SetMixerGroupInternal(group, mixerGroup);

        /// <summary>在当前音频组件上切换音乐，返回的句柄绑定此次播放。</summary>
        public static AudioHandle PlayMusic(AudioClip clip, float fadeSeconds = 0.3f, float volume = 1, bool loop = true, AudioFadeCurve curve = AudioFadeCurve.EqualPower)
        {
            return Instance?.PlayMusicInternal(clip, fadeSeconds, volume, loop, curve) ?? default;
        }

        /// <summary>停止 PlayMusic 创建的音乐，包括正在淡出的旧音乐；不影响普通 Music 分组播放。</summary>
        public static void StopMusic(float fadeSeconds = 0, AudioFadeCurve curve = AudioFadeCurve.EqualPower)
        {
            if (TryGetInstance(out var audio) && audio.CanControl() && ValidateFade(fadeSeconds, curve))
            {
                audio.StopMusicVoices(fadeSeconds, curve);
            }
        }

        /// <summary>已占用的音源数，包括暂停和等待加载的播放。</summary>
        public static int VoiceCount => TryGetInstance(out var audio) ? audio.voices.Count : 0;

        public static int PooledCount => TryGetInstance(out var audio) ? audio.pool.Count : 0;

        public static bool IsPaused => TryGetInstance(out var audio) && audio.paused;

        public static int MaxVoices
        {
            get => Instance?.maxVoices ?? 0;
            set => Instance?.SetVoiceLimit(value);
        }

        /// <summary>管理器下所有音源的音量系数，范围为 0 到 1。</summary>
        public static float Volume
        {
            get => Instance?.masterVolume ?? 0;
            set => Instance?.SetOutputVolume(value);
        }

        public static AudioHandle CurrentMusic => TryGetInstance(out var audio) ? audio.GetCurrentMusic() : default;

        private readonly Dictionary<long, AudioVoice> voices = new Dictionary<long, AudioVoice>();
        private readonly Stack<AudioSource> pool = new Stack<AudioSource>();
        private readonly List<(long Id, bool Natural)> finished = new List<(long, bool)>();
        private readonly Stack<AudioVoice> voicePool = new Stack<AudioVoice>();
        private readonly float[] groupVolumes =
        {
            1,
            1,
            1,
            1
        };
        private long nextId;
        private bool paused;
        private float masterVolume = 1;
        private int maxVoices = 32;
        /// <summary>同时播放的数量上限。降低上限时回收闲置对象，运行中的播放数量必须小于或等于新上限。</summary>
        private void SetVoiceLimit(int value)
        {
            if (value < 1 || value < voices.Count)
            {
                Logger.Error("音源上限至少为 1，且不能低于正在播放的数量。");
                return;
            }

            maxVoices = value;
            while (pool.Count + voices.Count > maxVoices)
            {
                var source = pool.Pop();
                if (source != null)
                {
                    Destroy(source.gameObject);
                }
            }

            while (voicePool.Count + voices.Count > maxVoices)
            {
                voicePool.Pop();
            }
        }

        /// <summary>普通播放和音乐共用的音源申请与播放逻辑。</summary>
        private AudioHandle PlayVoice(
            AudioClip clip,
            AudioGroup group,
            bool loop,
            float volume,
            float pitch = 1,
            Vector3? position = null,
            Action<AudioHandle> completed = null,
            bool startImmediately = true)
        {
            if (!ValidateClip(clip) || voices.Count >= maxVoices)
            {
                return default;
            }

            AudioSource source = null;
            while (pool.Count != 0 && source == null)
            {
                source = pool.Pop();
            }

            if (source == null)
            {
                var child = new GameObject("Audio Voice");
                child.transform.SetParent(transform, false);
                source = child.AddComponent<AudioSource>();
            }

            source.playOnAwake = false;
            source.clip = clip;
            source.loop = loop;
            source.pitch = pitch;
            source.spatialBlend = position.HasValue ? 1 : 0;
            source.transform.position = position ?? transform.position;
            var voice = voicePool.Count == 0 ? new AudioVoice() : voicePool.Pop();
            voice.Source = source;
            voice.Group = group;
            voice.Volume = volume;
            voice.Completed = completed;
            voice.Paused = false;
            voice.Music = false;
            voice.Fade = default;
            source.outputAudioMixerGroup = mixerGroups[(int)group];
            // 音源可以重复使用，播放 ID 始终递增，旧句柄不会控制复用后的音源。
            long id = ++nextId;
            voices.Add(id, voice);
            ApplyVolume(voice);
            if (startImmediately)
            {
                source.Play();
                if (paused)
                {
                    source.Pause();
                }
            }

            return new AudioHandle(this, id);
        }

        private void SetPaused(bool value)
        {
            if (paused == value)
            {
                return;
            }

            paused = value;
            foreach (var voice in voices.Values)
            {
                if (voice.Source == null || voice.Paused)
                {
                    continue;
                }

                if (value)
                {
                    voice.Source.Pause();
                }
                else
                {
                    voice.Source.UnPause();
                }
            }
        }

        // 检查播放 ID 仍然有效。回收音源不会恢复旧 ID。
        internal bool Contains(long id) => voices.ContainsKey(id);
        // 结束指定播放，清掉剪辑和回调，再将音源与记录归还对象池。
        internal void Stop(long id)
        {
            if (voices.TryGetValue(id, out var voice))
            {
                voices.Remove(id);
                if (musicId == id)
                {
                    musicId = 0;
                }

                if (pendingMusic.Id == id)
                {
                    pendingMusic = default;
                }

                voice.Completed = null;
                voice.Fade = default;
                voice.Music = false;
                if (voice.Source != null)
                {
                    voice.Source.Stop();
                    voice.Source.clip = null;
                    voice.Source.outputAudioMixerGroup = null;
                    pool.Push(voice.Source);
                }

                voice.Source = null;
                voicePool.Push(voice);
            }
        }

        // 设置单次播放的暂停状态。恢复时仍需检查全局暂停。
        internal void Pause(long id, bool value)
        {
            if (!voices.TryGetValue(id, out var voice) || voice.Source == null)
            {
                return;
            }

            voice.Paused = value;
            if (value)
            {
                voice.Source.Pause();
            }
            else if (!paused)
            {
                voice.Source.UnPause();
            }
        }

        // 立即设置单次播放音量，并取消该播放之前的渐变。
        internal void SetVolume(long id, float volume)
        {
            if (voices.TryGetValue(id, out var voice) && ValidateVolume(volume))
            {
                voice.Fade = default;
                voice.Volume = volume;
                ApplyVolume(voice);
            }
        }

        // 音频更新使用不受 Time.timeScale 影响的帧时间。
        private void Update()
        {
            if (!IsDestroying)
            {
                Tick(Time.unscaledDeltaTime);
            }
        }

        // 修改总音量或分组音量后，立即更新正在播放的音源。
        private void SetOutputVolume(float volume, AudioGroup? group = null)
        {
            if (!ValidateVolume(volume) || (group.HasValue && !ValidateGroup(group.Value)))
            {
                return;
            }

            if (group.HasValue)
            {
                groupVolumes[(int)group.Value] = volume;
            }
            else
            {
                masterVolume = volume;
            }

            foreach (var voice in voices.Values)
            {
                ApplyVolume(voice);
            }
        }

        // 合成全局、分组和单个播放实例的音量，再写入 AudioSource。
        private void ApplyVolume(AudioVoice voice)
        {
            if (voice.Source != null)
            {
                voice.Source.volume = voice.Volume * masterVolume * groupVolumes[(int)voice.Group];
            }
        }

        // 句柄可能比管理器活得更久，释放后控制请求直接结束。
        internal bool CanControl()
        {
            if (IsDestroying)
            {
                return false;
            }

            if (!UnityThread.IsMainThread)
            {
                Logger.Error("请在 Unity 主线程操作音频。");
                return false;
            }

            return true;
        }

        private static bool ValidateClip(AudioClip clip)
        {
            if (clip != null && clip.loadState != AudioDataLoadState.Failed)
            {
                return true;
            }

            Logger.Error("音频剪辑为空或加载失败。");
            return false;
        }

        // 先检查下标，再访问分组配置。
        private static bool ValidateGroup(AudioGroup group)
        {
            if ((uint)group <= (uint)AudioGroup.UI)
            {
                return true;
            }

            Logger.Error("音频分组无效。");
            return false;
        }

        private static bool ValidateVolume(float volume)
        {
            if (volume >= 0 && volume <= 1)
            {
                return true;
            }

            Logger.Error("音量必须在 0 到 1 之间。");
            return false;
        }

        // 销毁在用和池中的音源，清理背景音乐与暂停状态。
        private void ClearPlayback()
        {
            foreach (var voice in voices.Values)
            {
                if (voice.Source != null)
                {
                    voice.Source.Stop();
                    Destroy(voice.Source.gameObject);
                }
            }

            voices.Clear();
            voicePool.Clear();
            musicId = 0;
            pendingMusic = default;
            while (pool.Count != 0)
            {
                var source = pool.Pop();
                if (source != null)
                {
                    Destroy(source.gameObject);
                }
            }

            paused = false;
        }

        /// <summary>组件生命周期结束时清理运行中播放及音源池。</summary>
        protected override void OnExit()
        {
            ClearPlayback();
        }

    }
}
