using System;
using UnityEngine;

namespace Game.Framework.Audio
{
    /// <summary>一次普通音频播放的参数。</summary>
    public readonly struct AudioOptions
    {
        public AudioOptions(
            AudioClip clip,
            AudioGroup group = AudioGroup.Sound,
            bool loop = false,
            float volume = 1,
            float pitch = 1,
            Vector3? position = null,
            Action<AudioHandle> completed = null)
        {
            Clip = clip;
            Group = group;
            Loop = loop;
            Volume = volume;
            Pitch = pitch;
            Position = position;
            Completed = completed;
        }

        public AudioClip Clip { get; }
        public AudioGroup Group { get; }
        public bool Loop { get; }
        public float Volume { get; }
        public float Pitch { get; }
        public Vector3? Position { get; }
        public Action<AudioHandle> Completed { get; }
    }
}
