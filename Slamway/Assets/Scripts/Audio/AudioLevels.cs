using UnityEngine;

namespace Slamway
{
    /// <summary>The player's volume settings. Effects go through the listener; music has its own level.</summary>
    public static class AudioLevels
    {
        const float DefaultMusic = .3f, DefaultEffects = .7f;

        public static float Music { get; private set; } = DefaultMusic;
        public static float Effects { get; private set; } = DefaultEffects;
        /// <summary>Automated runs stay silent, so nobody has to listen to them.</summary>
        static bool Silent => Application.isBatchMode || (Debug.isDebugBuild && !Application.isEditor);
        // Ears hear steps in loudness, not in power, so the bottom half of a slider needs finer control.
        static float Heard(float slider) => Silent ? 0f : slider * slider;

        static float roomUntil = -10f;
        /// <summary>Engines step back for a big moment.</summary>
        public static void MakeRoom(float seconds) => roomUntil = Mathf.Max(roomUntil, Time.unscaledTime + seconds);
        public static float EngineRoom => Mathf.Lerp(0.5f, 1f, (Time.unscaledTime - roomUntil) / 0.4f);

        public static float MusicVolume => Heard(Music);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Load()
        {
            roomUntil = -10f;
            Music = PlayerPrefs.GetFloat("MusicLevel", DefaultMusic);
            Effects = PlayerPrefs.GetFloat("EffectsLevel", DefaultEffects);
            AudioListener.volume = Heard(Effects);
        }

        public static void SetMusic(float level) { Music = Mathf.Clamp01(level); PlayerPrefs.SetFloat("MusicLevel", Music); }
        public static void SetEffects(float level) { Effects = Mathf.Clamp01(level); PlayerPrefs.SetFloat("EffectsLevel", Effects); AudioListener.volume = Heard(Effects); }
        public static void Save() => PlayerPrefs.Save();
    }
}
