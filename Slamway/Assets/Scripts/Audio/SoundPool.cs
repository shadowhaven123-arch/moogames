using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Random = UnityEngine.Random;

namespace Slamway
{
    /// <summary>Plays one-off sounds, each with its own pitch and side, and never the same version twice in a row.</summary>
    public class SoundPool : MonoBehaviour
    {
        [SerializeField] int voices = 28;
        [Tooltip("How far to the side a sound can go. 1 is one speaker only.")]
        [Range(0f, 1f)] [SerializeField] float widest = 0.65f;
        [Tooltip("Effects get echo and slow-motion muffling. Clean sounds skip both.")]
        [SerializeField] AudioMixerGroup effects, clean;

        AudioSource[] sources;
        readonly Dictionary<AudioClip[], int> last = new Dictionary<AudioClip[], int>();
        Transform ears;
        int next;

        /// <summary>What was just played and how loud.</summary>
        public event Action<AudioClip, float> Played;

        void Awake()
        {
            sources = new AudioSource[voices];
            for (int i = 0; i < voices; i++)
            {
                sources[i] = gameObject.AddComponent<AudioSource>();
                sources[i].playOnAwake = false;
                sources[i].spatialBlend = 0f;
            }
        }

        public void Play(AudioClip clip, float loud, float pitch = 1f, float side = 0f, float delay = 0f) => Play(clip, loud, pitch, side, delay, effects, 110);

        /// <summary>For the big stings: no echo, no muffling, and nothing can push them out.</summary>
        public void PlayClean(AudioClip clip, float loud) => Play(clip, loud, 1f, 0f, 0f, clean, 0);

        void Play(AudioClip clip, float loud, float pitch, float side, float delay, AudioMixerGroup group, int priority)
        {
            if (!clip || loud < 0.02f) return;
            // Oldest first, but leave anything still sounding alone if there is a free one, and never cut off a sting.
            for (int i = 0; i < voices && sources[next].isPlaying; i++) next = (next + 1) % voices;
            for (int i = 0; i < voices && sources[next].isPlaying && sources[next].priority == 0; i++) next = (next + 1) % voices;
            AudioSource source = sources[next];
            next = (next + 1) % voices;
            source.outputAudioMixerGroup = group;
            source.priority = priority;
            source.clip = clip;
            source.volume = Mathf.Clamp01(loud);
            source.pitch = pitch;
            source.panStereo = Mathf.Clamp(side, -1f, 1f) * widest;
            if (delay > 0f) source.PlayDelayed(delay); else source.Play();
            Played?.Invoke(clip, loud);
        }

        /// <summary>A random version, slightly higher or lower each time, heard from where it happened.</summary>
        public void PlayAny(AudioClip[] versions, float loud, Vector3 where, float pitch = 1f, float delay = 0f)
        {
            if (versions.Length == 0 || loud < 0.02f) return;
            int pick = Random.Range(0, versions.Length);
            if (versions.Length > 1 && last.TryGetValue(versions, out int before) && pick == before) pick = (pick + 1) % versions.Length;
            last[versions] = pick;
            if (!ears) ears = Camera.main ? Camera.main.transform : transform;
            Vector3 to = where - ears.position;
            Play(versions[pick], loud, pitch * Random.Range(0.92f, 1.08f), Vector3.Dot(to, ears.right) / Mathf.Max(to.magnitude, 4f), delay);
        }
    }
}
