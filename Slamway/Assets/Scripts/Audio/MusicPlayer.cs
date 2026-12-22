using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace Slamway
{
    /// <summary>
    /// Plays songs in a shuffled order, in the menu and in races. Songs come from the Music folder next to the
    /// game, or from the built-in ones when that is empty. None comes back until all the others have been heard,
    /// even after closing the game. Songs in Music/Menu only play in the menu.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class MusicPlayer : MonoBehaviour
    {
        [SerializeField] AudioClip[] songs = new AudioClip[0];
        [Tooltip("Loudness with the slider all the way up.")]
        [Range(0f, 1f)] [SerializeField] float loudest = .7f;

        const string Remembered = "SongsPlayed";

        static string folder;
        /// <summary>Tests point this somewhere else. Automated runs use the built-in songs unless told otherwise.</summary>
        public static string Folder
        {
            get => folder ??= Application.isBatchMode ? "" : Path.GetFullPath(Path.Combine(Application.dataPath, Application.isEditor ? "../Builds/Windows/Music" : "../Music"));
            set => folder = value;
        }

        readonly Dictionary<string, string> files = new Dictionary<string, string>();
        readonly List<string> names = new List<string>();
        AudioSource source;
        AudioClip loaded;
        UnityWebRequest feed;
        bool loading;
        float duck = 1f, duckTo = 1f, duckTimer;

        public AudioClip Playing => source.clip;
        public int Songs => names.Count;
        /// <summary>The song's name, as the file is called.</summary>
        public string Title { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => folder = null;

        void Awake()
        {
            source = GetComponent<AudioSource>();
            source.ignoreListenerVolume = true;
            // Keeps going while paused, so the slider can be set by ear.
            source.ignoreListenerPause = true;
            FindSongs();
            source.loop = names.Count == 1;
            PlayNext();
        }

        /// <summary>Drops the music to a share of its loudness for a moment, so a big hit has room.</summary>
        public void Duck(float share, float seconds)
        {
            duckTo = duckTimer > 0f ? Mathf.Min(duckTo, share) : share;
            duckTimer = Mathf.Max(duckTimer, seconds);
        }

        void FindSongs()
        {
            void Look(string place)
            {
                if (!Directory.Exists(place)) return;
                foreach (string file in Directory.GetFiles(place))
                    if (Path.GetExtension(file).ToLowerInvariant() is ".wav" or ".mp3" or ".ogg") files[Path.GetFileNameWithoutExtension(file)] = file;
            }
            if (!string.IsNullOrEmpty(Folder))
            {
                Look(Folder);
                if (gameObject.scene.name == GameChoice.MenuScene) Look(Path.Combine(Folder, "Menu"));
            }
            names.AddRange(files.Keys);
            if (names.Count == 0) foreach (AudioClip song in songs) names.Add(song.name);
        }

        public void PlayNext()
        {
            if (names.Count == 0 || loading) return;
            string pick = names[0];
            if (names.Count > 1)
            {
                var played = new List<string>(PlayerPrefs.GetString(Remembered, "").Split('|'));
                pick = Announcer.Choose(names, played, UnityEngine.Random.Range(0, int.MaxValue));
                PlayerPrefs.SetString(Remembered, string.Join("|", played));
            }
            if (files.TryGetValue(pick, out string file)) StartCoroutine(Load(pick, file));
            else Play(pick, Array.Find(songs, s => s.name == pick));
        }

        void Play(string title, AudioClip song)
        {
            source.clip = song;
            source.volume = loudest * AudioLevels.MusicVolume * duck;
            source.Play();
            Title = title;
        }

        /// <summary>The song before keeps playing until this one is ready.</summary>
        IEnumerator Load(string title, string file)
        {
            loading = true;
            string kind = Path.GetExtension(file).ToLowerInvariant();
            AudioType type = kind == ".mp3" ? AudioType.MPEG : kind == ".ogg" ? AudioType.OGGVORBIS : AudioType.WAV;
            UnityWebRequest load = UnityWebRequestMultimedia.GetAudioClip(new Uri(file).AbsoluteUri, type);
            // Unpacked as it plays. Unpacking it all at once freezes the picture for a third of a second.
            ((DownloadHandlerAudioClip)load.downloadHandler).streamAudio = true;
            yield return load.SendWebRequest();
            {
                AudioClip song = load.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(load) : null;
                if (song && song.length > 1f)
                {
                    AudioClip old = loaded;
                    UnityWebRequest oldFeed = feed;
                    Play(title, loaded = song);
                    feed = load; // a streamed song reads from its request, so that has to stay open
                    if (old) Destroy(old);
                    oldFeed?.Dispose();
                }
                else
                {
                    load.Dispose();
                    // Leave a broken file out from now on.
                    Debug.LogWarning("Could not play " + file);
                    names.Remove(title);
                    files.Remove(title);
                    if (names.Count == 0) foreach (AudioClip song2 in songs) names.Add(song2.name);
                }
            }
            loading = false;
            source.loop = names.Count == 1;
        }

        void OnDestroy()
        {
            if (loaded) Destroy(loaded);
            feed?.Dispose();
        }

        void Update()
        {
            // Read here, not with the driving controls, so it also works while paused.
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            bool skip = (keys != null && keys.nKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame);
            if (skip && names.Count > 1) PlayNext();
            float dt = Time.unscaledDeltaTime;
            duckTimer -= dt;
            duck = Mathf.MoveTowards(duck, duckTimer > 0f ? duckTo : 1f, dt * (duckTimer > 0f ? 9f : 1.1f));
            source.volume = loudest * AudioLevels.MusicVolume * duck;
            if (!source.isPlaying) PlayNext();
        }
    }
}
