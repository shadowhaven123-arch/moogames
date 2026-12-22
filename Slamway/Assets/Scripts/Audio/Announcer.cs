using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace Slamway
{
    /// <summary>
    /// Plays one voice clip at the start of each race from the DJ folder next to the game. Clips go round in a
    /// shuffled order, so none comes back until all the others have been heard, even after closing the game.
    /// </summary>
    public class Announcer : MonoBehaviour
    {
        const string Remembered = "DjPlayed";

        [SerializeField] RaceManager race;
        [SerializeField] MusicPlayer music;
        [SerializeField] AudioSource voice;
        [Tooltip("How far the music drops while someone is talking.")]
        [Range(0f, 1f)] [SerializeField] float musicUnderVoice = 0.3f;
        [Tooltip("Every recording is brought to this average level, so quiet and loud ones match.")]
        [SerializeField] float level = 0.2f;

        static string folder;
        /// <summary>Tests point this somewhere else.</summary>
        public static string Folder
        {
            get => folder ??= Path.GetFullPath(Path.Combine(Application.dataPath, Application.isEditor ? "../Builds/Windows/DJ" : "../DJ"));
            set => folder = value;
        }
        public string Playing { get; private set; }
        public AudioSource Voice => voice;

        IEnumerator Start()
        {
            if (race.State != RaceState.Countdown) yield break;
            string path = Next();
            if (path == null) yield break;
            string kind = Path.GetExtension(path).ToLowerInvariant();
            AudioType type = kind == ".mp3" ? AudioType.MPEG : kind == ".ogg" ? AudioType.OGGVORBIS : AudioType.WAV;
            using UnityWebRequest load = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
            yield return load.SendWebRequest();
            AudioClip clip = load.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(load) : null;
            if (!clip || clip.samples == 0) { Debug.LogWarning("Could not play " + path); yield break; }
            Even(clip, level);
            voice.clip = clip;
            voice.Play();
            Playing = Path.GetFileName(path);
        }

        void Update() { if (voice.isPlaying) music.Duck(musicUnderVoice, 0.3f); }

        void OnDestroy() { if (voice && voice.clip) Destroy(voice.clip); }

        static string Next()
        {
            if (!Directory.Exists(Folder)) return null;
            var names = new List<string>();
            foreach (string file in Directory.GetFiles(Folder))
                if (Path.GetExtension(file).ToLowerInvariant() is ".wav" or ".mp3" or ".ogg") names.Add(Path.GetFileName(file));
            if (names.Count == 0) return null;
            var played = new List<string>(PlayerPrefs.GetString(Remembered, "").Split('|'));
            string pick = Choose(names, played, UnityEngine.Random.Range(0, int.MaxValue));
            PlayerPrefs.SetString(Remembered, string.Join("|", played));
            return Path.Combine(Folder, pick);
        }

        /// <summary>Picks a clip not heard this time round, and notes it in played, latest last.</summary>
        public static string Choose(List<string> names, List<string> played, int roll)
        {
            List<string> fresh = names.FindAll(n => !played.Contains(n));
            if (fresh.Count == 0)
            {
                string last = played[played.Count - 1];
                played.Clear();
                // A new round never opens with the clip that ended the last one.
                fresh = names.Count > 1 ? names.FindAll(n => n != last) : names;
            }
            string pick = fresh[roll % fresh.Count];
            played.Add(pick);
            return pick;
        }

        /// <summary>Brings a recording to an even loudness, judged by its spoken parts and without clipping.</summary>
        public static void Even(AudioClip clip, float level)
        {
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return;
            float peak = 0f;
            foreach (float s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
            if (peak < 0.0005f) return;
            double sum = 0;
            int heard = 0;
            foreach (float s in data) if (Mathf.Abs(s) > peak * 0.05f) { sum += s * s; heard++; }
            float gain = Mathf.Min(level / Mathf.Sqrt((float)(sum / heard)), 20f);
            // Loud syllables are rounded off instead of holding the whole clip down.
            for (int i = 0; i < data.Length; i++)
            {
                float s = data[i] * gain, a = Mathf.Abs(s);
                data[i] = a < 0.6f ? s : Mathf.Sign(s) * (0.6f + 0.38f * (float)Math.Tanh((a - 0.6f) / 0.38f));
            }
            clip.SetData(data, 0);
        }
    }
}
