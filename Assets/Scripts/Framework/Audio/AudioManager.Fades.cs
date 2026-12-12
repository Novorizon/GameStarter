using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;

namespace Game.Framework.Audio
{
    /// <summary>定义音频淡化曲线可选的枚举值。</summary>
    public enum AudioFadeCurve
    {
        Linear,
        SmoothStep,
        EqualPower
    }

    /// <summary>音频对应的管理器。管理对应模块的状态和操作入口。</summary>
    public sealed partial class AudioManager
    {
        private readonly AudioMixerGroup[] mixerGroups = new AudioMixerGroup[4];
        private long musicId;
        private (long Id, float Seconds, AudioFadeCurve Curve) pendingMusic;

        private AudioHandle GetCurrentMusic()
        {
            long id = pendingMusic.Id != 0 ? pendingMusic.Id : musicId;
            return id != 0 ? new AudioHandle(this, id) : default;
        }

        /// <summary>路由同时作用于当前播放和之后的新播放，null 恢复直接输出。</summary>
        private void SetMixerGroupInternal(AudioGroup group, AudioMixerGroup mixerGroup)
        {
            if (!ValidateGroup(group))
            {
                return;
            }

            mixerGroups[(int)group] = mixerGroup;
            foreach (var voice in voices.Values)
            {
                if (voice.Group == group && voice.Source != null)
                {
                    voice.Source.outputAudioMixerGroup = mixerGroup;
                }
            }
        }

        /// <summary>播放唯一的主音乐。渐变切换需要两个音源槽位，容量不足时保持原音乐。</summary>
        /// <remarks>播放音乐并按指定曲线淡入；已有背景音乐时可交叉淡化。</remarks>
        private AudioHandle PlayMusicInternal(AudioClip clip, float fadeSeconds, float volume, bool loop, AudioFadeCurve curve)
        {
            if (!ValidateClip(clip) || !ValidateVolume(volume) || !ValidateFade(fadeSeconds, curve))
            {
                return default;
            }

            if (IsSameMusic(pendingMusic.Id, clip, loop))
            {
                pendingMusic = (pendingMusic.Id, fadeSeconds, curve);
                SetFade(pendingMusic.Id, volume, fadeSeconds, false, curve);
                return GetCurrentMusic();
            }

            if (pendingMusic.Id != 0)
            {
                Stop(pendingMusic.Id);
            }

            if (IsSameMusic(musicId, clip, loop))
            {
                SetFade(musicId, volume, fadeSeconds, false, curve);
                return GetCurrentMusic();
            }

            var loadState = clip.loadState;
            bool loading = loadState == AudioDataLoadState.Loading || (loadState == AudioDataLoadState.Unloaded && clip.loadInBackground);
            if (fadeSeconds == 0 && !loading)
            {
                StopMusicVoices(0, curve);
            }

            var next = PlayVoice(clip, AudioGroup.Music, loop, fadeSeconds == 0 ? volume : 0, startImmediately: !loading);
            if (!voices.TryGetValue(next.Id, out var voice))
            {
                return default;
            }

            if (loading && loadState == AudioDataLoadState.Unloaded && !clip.LoadAudioData() &&
                clip.loadState is AudioDataLoadState.Failed or AudioDataLoadState.Unloaded)
            {
                Logger.Error("背景音乐加载失败。");
                Stop(next.Id);
                return default;
            }

            voice.Music = true;
            if (fadeSeconds > 0)
            {
                SetFade(next.Id, volume, fadeSeconds, false, curve);
            }

            if (loading)
            {
                pendingMusic = (next.Id, fadeSeconds, curve);
            }
            else
            {
                SetFade(musicId, 0, fadeSeconds, true, curve);
                musicId = next.Id;
            }

            return next;
        }

        private bool IsSameMusic(long id, AudioClip clip, bool loop) => voices.TryGetValue(id, out var voice) && voice.Source != null && voice.Source.clip == clip && voice.Source.loop == loop;

        // 新音乐还在加载时保留原曲。加载失败或取消等待时原曲继续播放。
        private void UpdatePendingMusic()
        {
            var (id, seconds, curve) = pendingMusic;
            if (id == 0)
            {
                return;
            }

            var voice = voices[id];
            var clip = voice.Source != null ? voice.Source.clip : null;
            if (clip == null || clip.loadState == AudioDataLoadState.Failed)
            {
                Logger.Error("背景音乐加载失败。");
                Stop(id);
                return;
            }

            if (voice.Paused || clip.loadState != AudioDataLoadState.Loaded)
            {
                return;
            }

            voice.Source.Play();
            pendingMusic = default;
            if (seconds == 0)
            {
                StopMusicVoices(0, curve, id);
            }
            else
            {
                SetFade(musicId, 0, seconds, true, curve);
            }

            musicId = id;
        }

        private void StopMusicVoices(float fadeSeconds, AudioFadeCurve curve, long exceptId = 0)
        {
            if (pendingMusic.Id != 0)
            {
                Stop(pendingMusic.Id);
            }

            var ids = new List<long>();
            foreach (var pair in voices)
            {
                if (pair.Value.Music && pair.Key != exceptId)
                {
                    ids.Add(pair.Key);
                }
            }

            musicId = 0;
            foreach (long id in ids)
            {
                SetFade(id, 0, fadeSeconds, true, curve);
            }
        }

        // 为指定播放建立新的音量渐变。时长为零时立即生效，播放已结束时返回 false。
        internal bool FadeTo(long id, float volume, float seconds, bool stopAtEnd, AudioFadeCurve curve) => ValidateVolume(volume) && ValidateFade(seconds, curve) && SetFade(id, volume, seconds, stopAtEnd, curve);

        private bool SetFade(long id, float volume, float seconds, bool stopAtEnd, AudioFadeCurve curve)
        {
            if (!voices.TryGetValue(id, out var voice))
            {
                return false;
            }

            if (seconds == 0)
            {
                voice.Fade = default;
                voice.Volume = volume;
                ApplyVolume(voice);
                if (stopAtEnd)
                {
                    Stop(id);
                }

                return true;
            }

            voice.Fade = new FadeState
            {
                Active = true,
                Start = voice.Volume,
                Target = volume,
                Duration = seconds,
                StopAtEnd = stopAtEnd,
                Curve = curve
            };
            return true;
        }

        private void Tick(float deltaTime)
        {
            if (paused || AudioListener.pause)
            {
                return;
            }

            UpdatePendingMusic();
            finished.Clear();
            foreach (var pair in voices)
            {
                var voice = pair.Value;
                if (pair.Key == pendingMusic.Id || voice.Paused)
                {
                    continue;
                }

                if (voice.Source == null)
                {
                    finished.Add((pair.Key, false));
                }
                else if (!voice.Source.isPlaying)
                {
                    var loadState = voice.Source.clip != null ? voice.Source.clip.loadState : AudioDataLoadState.Failed;
                    if (loadState != AudioDataLoadState.Loading)
                    {
                        finished.Add((pair.Key, loadState == AudioDataLoadState.Loaded));
                    }
                }
                else if (voice.Fade.Active && AdvanceFade(voice, deltaTime))
                {
                    finished.Add((pair.Key, false));
                }
            }

            // 回调可以开始或停止其他声音，先结束遍历再执行。
            foreach (var item in finished)
            {
                if (!voices.TryGetValue(item.Id, out var voice))
                {
                    continue;
                }

                var callback = item.Natural ? voice.Completed : null;
                Stop(item.Id);
                try
                {
                    callback?.Invoke(new AudioHandle(this, item.Id));
                }
                catch (Exception error)
                {
                    Logger.Exception(error);
                }

                if (IsDestroying)
                {
                    break;
                }
            }
        }

        // 按累计时间计算当前音量，达到目标时结束这次淡化。
        private bool AdvanceFade(AudioVoice voice, float deltaTime)
        {
            var fade = voice.Fade;
            fade.Elapsed = Math.Min(fade.Duration, fade.Elapsed + deltaTime);
            float t = fade.Elapsed / fade.Duration;
            float factor = fade.Curve == AudioFadeCurve.SmoothStep ? t * t * (3 - 2 * t) : t;
            voice.Volume = fade.Curve == AudioFadeCurve.EqualPower ? (float)Math.Sqrt((1 - t) * fade.Start * fade.Start + t * fade.Target * fade.Target) : fade.Start + (fade.Target - fade.Start) * factor;
            if (fade.Elapsed >= fade.Duration)
            {
                voice.Volume = fade.Target;
                fade.Active = false;
            }

            voice.Fade = fade;
            ApplyVolume(voice);
            return !fade.Active && fade.StopAtEnd;
        }

        // 淡化时长必须是有限的非负数，曲线必须是已定义的枚举值。
        private static bool ValidateFade(float seconds, AudioFadeCurve curve)
        {
            if (seconds >= 0 && !float.IsInfinity(seconds) && (uint)curve <= (uint)AudioFadeCurve.EqualPower)
            {
                return true;
            }

            Logger.Error("音频淡化参数无效。");
            return false;
        }
    }
}
