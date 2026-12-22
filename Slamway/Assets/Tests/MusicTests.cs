using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    public class MusicTests
    {
        string before;
        /// <summary>Tests in the built game run from somewhere else, so they are told where the project is.</summary>
        static string Project => System.Environment.GetEnvironmentVariable("SLAMWAY_PROJECT") ?? Path.GetFullPath(".");

        [SetUp] public void Remember() { before = PlayerPrefs.GetString("SongsPlayed", ""); PlayerPrefs.SetString("SongsPlayed", ""); }
        [TearDown] public void Restore() { PlayerPrefs.SetString("SongsPlayed", before); MusicPlayer.Folder = null; }

        /// <summary>The player's own songs: every one loads and plays, shuffled, in races and in the menu.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator OwnSongsShuffle()
        {
            string place = Path.GetFullPath("Builds/Windows/Music");
            if (!Directory.Exists(place) || Directory.GetFiles(place, "*.ogg").Length < 2) Assert.Ignore("no songs in the folder");
            MusicPlayer.Folder = place;
            IEnumerator Next(MusicPlayer player, string was)
            {
                float limit = Time.realtimeSinceStartup + 5f;
                while ((player.Title == was || player.Title == null) && Time.realtimeSinceStartup < limit) yield return null;
                Assert.AreNotEqual(was, player.Title);
            }
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            var music = Object.FindAnyObjectByType<MusicPlayer>();
            AudioSource source = music.GetComponent<AudioSource>();
            var heard = new List<string>();
            float slowest = 0f, shortest = 9999f;
            string last = null;
            for (int i = 0; i < music.Songs; i++)
            {
                float start = Time.realtimeSinceStartup;
                if (i > 0) music.PlayNext();
                yield return Next(music, last);
                slowest = Mathf.Max(slowest, Time.realtimeSinceStartup - start);
                last = music.Title;
                heard.Add(last);
                shortest = Mathf.Min(shortest, source.clip.length);
                yield return new WaitForSecondsRealtime(.15f);
                Assert.IsTrue(source.isPlaying, last);
                Assert.Greater(source.time, 0f, last);
            }
            Debug.Log($"[Measure] own songs: {heard.Count} played, slowest to start {slowest:F2} s, shortest {shortest:F0} s, first five: {string.Join(", ", heard.Take(5))}");
            Assert.AreEqual(music.Songs, heard.Distinct().Count(), "all of them before any repeat");
            CollectionAssert.AreNotEqual(heard.OrderBy(h => h), heard, "shuffled");
            CollectionAssert.DoesNotContain(heard, "Menu Music");

            // Running out moves on by itself.
            source.time = source.clip.length - .5f;
            yield return Next(music, last);

            int songs = music.Songs;
            PlayerPrefs.SetString("SongsPlayed", "");
            var menu = new HashSet<string>();
            for (int i = 0; i < 5; i++)
            {
                yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
                music = Object.FindAnyObjectByType<MusicPlayer>();
                Assert.AreEqual(songs + 1, music.Songs, "the menu theme joins in");
                yield return Next(music, null);
                menu.Add(music.Title);
            }
            Debug.Log("[Measure] menu songs: " + string.Join(", ", menu));
            Assert.AreEqual(5, menu.Count, "a new song each visit");
        }

        /// <summary>What a tester would do: drop MP3s in the folder. Also run in the built game.</summary>
        [UnityTest]
        public IEnumerator OwnMp3sPlay()
        {
            string place = Path.Combine(Project, "TestOutput/mp3");
            if (!Directory.Exists(place)) Assert.Ignore("no test songs");
            MusicPlayer.Folder = place;
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            var music = Object.FindAnyObjectByType<MusicPlayer>();
            Assert.AreEqual(2, music.Songs, "text files are left alone");
            var heard = new HashSet<string>();
            for (int i = 0; i < 2; i++)
            {
                string was = music.Title;
                if (i > 0) music.PlayNext();
                float limit = Time.realtimeSinceStartup + 5f;
                while ((music.Title == was || music.Title == null) && Time.realtimeSinceStartup < limit) yield return null;
                yield return new WaitForSecondsRealtime(1f);
                AudioSource source = music.GetComponent<AudioSource>();
                Assert.IsTrue(source.isPlaying);
                Assert.Greater(source.time, .5f);
                Assert.Greater(source.clip.length, 20f);
                heard.Add(music.Title);
                Debug.Log($"[Measure] mp3: {music.Title}, {source.clip.length:F0} s long, playing at {source.time:F1} s, showing \"{Object.FindAnyObjectByType<SongPopup>().Song}\"");
            }
            Assert.AreEqual(2, heard.Count);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator PopupNamesTheSong()
        {
            foreach ((string file, string by, string name) in new[] { ("Some Band - A Song - Live", "Some Band", "A Song - Live"), ("GuardrailKiss", "", "Guardrail Kiss"), ("Menu Music", "", "Menu Music") })
            {
                SongPopup.Split(file, out string a, out string s);
                Assert.AreEqual(by, a); Assert.AreEqual(name, s);
            }
            string place = Path.GetFullPath("Builds/Windows/Music");
            bool own = Directory.Exists(place) && Directory.GetFiles(place, "*.ogg").Length > 1;
            MusicPlayer.Folder = own ? place : "";
            bool drawing = SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
            yield return SceneManager.LoadSceneAsync("MeridianCity");
            // In real time: the popups ignore slow motion, and so ignore a sped-up test too.
            try
            {
                var popup = Object.FindAnyObjectByType<SongPopup>();
                var music = Object.FindAnyObjectByType<MusicPlayer>();
                var help = GameObject.Find("Help").GetComponent<CanvasGroup>();
                var around = help.transform.parent.GetComponent<CanvasGroup>();
                float start = Time.realtimeSinceStartup, controls = 0f, popups = 0f, late = 0f;
                bool shot = false, both = false;
                while (Time.realtimeSinceStartup - start < 11f)
                {
                    yield return null;
                    if (help.alpha * around.alpha > .01f) { controls += Time.unscaledDeltaTime; late = Time.realtimeSinceStartup - start; }
                    if (popup.Showing) popups += Time.unscaledDeltaTime;
                    if (popups > 1.2f && !shot) { shot = true; if (drawing) yield return HandlingTests.Shot("song_start"); }
                    if (help.alpha * around.alpha > .9f && !both)
                    {
                        both = true;
                        music.PlayNext();
                        float end = Time.realtimeSinceStartup + .8f;
                        while (Time.realtimeSinceStartup < end) { yield return null; controls += Time.unscaledDeltaTime; }
                        if (drawing) yield return HandlingTests.Shot("song_controls");
                    }
                }
                Debug.Log($"[Measure] popup: \"{popup.Song}\" by \"{popup.Artist}\", controls up for {controls:F1} s and gone {late:F1} s after the race loads");
                Assert.IsTrue(both);
                Assert.Less(controls, 3f);
                Assert.IsFalse(popup.Showing, "slides away again");
                SongPopup.Split(music.Title, out _, out string playing);
                Assert.AreEqual(playing.ToUpperInvariant(), popup.Song);
                if (own)
                {
                    // The longest name has to fit.
                    float limit = Time.realtimeSinceStartup + 20f;
                    while (!music.Title.StartsWith("Fall Out Boy") && Time.realtimeSinceStartup < limit) { string was = music.Title; music.PlayNext(); while (music.Title == was) yield return null; }
                    float end = Time.realtimeSinceStartup + 1f;
                    while (Time.realtimeSinceStartup < end) yield return null;
                    if (drawing) yield return HandlingTests.Shot("song_long");
                }
                yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
                yield return new WaitForSecondsRealtime(1.2f);
                Assert.IsTrue(Object.FindAnyObjectByType<SongPopup>().Showing);
                if (drawing) yield return HandlingTests.Shot("song_menu");
            }
            finally { Time.captureDeltaTime = 0f; }
        }

        /// <summary>In the built game: changing song must not make the picture stutter.</summary>
        [UnityTest]
        public IEnumerator SkippingKeepsFrameRate()
        {
            string place = Path.GetFullPath("Builds/Windows/Music");
            if (!Directory.Exists(place)) place = Path.Combine(Project, "Builds/Windows/Music");
            if (!Directory.Exists(place)) Assert.Ignore("no songs in the folder");
            MusicPlayer.Folder = place;
            QualitySettings.vSyncCount = 0;
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            var music = Object.FindAnyObjectByType<MusicPlayer>();
            yield return new WaitForSecondsRealtime(3f);
            float worst = 0f, longest = 0f;
            for (int i = 0; i < 15; i++)
            {
                string was = music.Title;
                float start = Time.realtimeSinceStartup;
                music.PlayNext();
                while (music.Title == was && Time.realtimeSinceStartup < start + 5f) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
                longest = Mathf.Max(longest, Time.realtimeSinceStartup - start);
                for (int f = 0; f < 20; f++) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
            }
            Debug.Log($"[Measure] skipping: worst frame {worst * 1000f:F0} ms, longest wait {longest:F2} s");
            if (!Application.isEditor) Assert.Less(worst, .07f); // a song change itself takes about 2 ms; unpacking one whole took 300
        }

        [UnityTest]
        public IEnumerator PlaylistMovesOnAndMenuLoops()
        {
            MusicPlayer.Folder = "";
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            AudioSource music = GameObject.Find("Music").GetComponent<AudioSource>();
            var player = music.GetComponent<MusicPlayer>();
            Assert.AreEqual(4, player.Songs);
            AudioClip first = player.Playing;
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsTrue(music.isPlaying);
            float start = music.time;
            Assert.Greater(start, 0f, "playback moves");
            music.time = music.clip.length - 1f;
            yield return new WaitForSecondsRealtime(2.5f);
            Assert.AreNotEqual(first, player.Playing, "on to the next song");
            Debug.Log($"[Measure] music: {start:F2}s in after 1 s; {music.time:F2}s after passing the end");
            Assert.IsTrue(music.isPlaying);
            Assert.Less(music.time, 5f, "from its start");

            yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
            music = GameObject.Find("Music").GetComponent<AudioSource>();
            AudioClip menu = music.clip;
            Assert.AreEqual(1, music.GetComponent<MusicPlayer>().Songs);
            yield return new WaitForSecondsRealtime(.5f);
            music.time = menu.length - .5f;
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsTrue(music.isPlaying);
            Assert.AreEqual(menu, music.clip);
            Assert.Less(music.time, 5f, "the menu song loops");
        }
    }
}
