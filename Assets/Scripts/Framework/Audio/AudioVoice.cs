using System;
using UnityEngine;

namespace Game.Framework.Audio
{
    /// <summary>保存一次播放的音源、音量、分组和完成回调。播放结束后归还对象池。</summary>
    internal sealed class AudioVoice
    {
        internal AudioSource Source;
        internal AudioGroup Group;
        internal float Volume;
        internal bool Paused;
        internal Action<AudioHandle> Completed;
        internal FadeState Fade;
        internal bool Music;
    }

    /// <summary>保存单次音量渐变的起止音量、进度和结束行为。</summary>
    internal struct FadeState
    {
        internal bool Active;
        internal bool StopAtEnd;
        internal float Start;
        internal float Target;
        internal float Duration;
        internal float Elapsed;
        internal AudioFadeCurve Curve;
    }
}
