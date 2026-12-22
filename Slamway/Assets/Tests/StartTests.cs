using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    /// <summary>The rolling start, the DJ, skipping songs, and roads with one lane each way.</summary>
    public class StartTests
    {
        static readonly string[] Scenes = { "MeridianCity", "SaltwindBay", "CinderHeights", "DrivingTest" };
        static readonly string[] Narrow = { "MeridianCity", "SaltwindBay", "CinderHeights" };

        [TearDown] public void Restore() { Time.captureDeltaTime = 0f; Announcer.Folder = null; GameChoice.Night = false; }

        static IEnumerator Run(float seconds) { float end = Time.time + seconds; while (Time.time < end) yield return null; }
        static bool Drawing => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;

        [UnityTest, Timeout(200000)]
        public IEnumerator EveryoneRollsUpToTheLine([ValueSource(nameof(Scenes))] string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene);
            Time.captureDeltaTime = 1f / 50f;
            var race = Object.FindAnyObjectByType<RaceManager>();
            var track = Object.FindAnyObjectByType<TrackPath>();
            CarController car = race.Player.Car;
            CarInputSource wheel = null;
            var counts = new List<int>();
            race.Counted += counts.Add;
            int touches = 0;
            race.Slam += (a, b, s) => touches++;
            float slowest = 999f, fastest = 0f, frontest = 0f, atCount = 999f, off = 0f, start = Time.time, biggestTurn = 0f, last = 999f;
            var shots = new Queue<float>(new[] { .3f, 2.6f, 3.6f, 3.9f, 4.2f, 5f, 7f });
            int n = 0;
            while (race.State == RaceState.Countdown)
            {
                yield return null;
                float t = Time.time - start;
                foreach (Racer r in race.Racers) { slowest = Mathf.Min(slowest, r.Car.Speed); fastest = Mathf.Max(fastest, r.Car.Speed); off = Mathf.Max(off, Mathf.Abs(r.Offset)); }
                Vector3 view = Vector3.ProjectOnPlane(Camera.main.transform.forward, Vector3.up), nose = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up);
                float turn = Vector3.SignedAngle(nose, view, Vector3.up);
                if (t > .1f && t < 2.8f) frontest = Mathf.Max(frontest, Mathf.Abs(Mathf.DeltaAngle(turn, 180f)));
                if (race.CountdownLeft < 2.9f) atCount = Mathf.Min(atCount, 90f - Mathf.Abs(turn));
                if (last < 900f) biggestTurn = Mathf.Max(biggestTurn, Mathf.Abs(Mathf.DeltaAngle(turn, last)));
                last = turn;
                if (Drawing && scene != "DrivingTest" && shots.Count > 0 && t > shots.Peek()) { shots.Dequeue(); yield return HandlingTests.Shot("start_" + scene + n++); }
            }
            Debug.Log($"[Measure] start {scene}: speeds {slowest:F0}-{fastest:F0} m/s, furthest from the middle {off:F1} m, at go {race.Player.Progress:F0} m from the line in place {race.PlayerPosition}, view off dead ahead by up to {frontest:F0}, biggest view step {biggestTurn:F1} degrees, counts {string.Join(" ", counts)}, slams {touches}");
            Assert.Greater(slowest, 32f, "everyone is moving");
            Assert.Less(off, 11.5f, "nobody wanders");
            Assert.AreEqual(0, touches);
            Assert.Less(frontest, 40f, "the front of the car is on screen first");
            Assert.Greater(atCount, 75f, "behind the car for the countdown");
            Assert.AreEqual(new[] { 3, 2, 1, 0 }, counts.ToArray());
            Assert.Less(Mathf.Abs(race.Player.Progress), 25f, "the race goes at the line");
            wheel = car.Input;
            Assert.IsInstanceOf<PlayerCarInput>(wheel, "the player has the wheel");
            Assert.IsFalse(car.GetComponent<RoadDriver>().enabled);
            yield return Run(1f);
            Assert.IsTrue(race.Racers.Where(r => !r.IsPlayer).All(r => r.Car.Speed > 38f), "rivals race off");
        }

        static void WriteWav(string path, float seconds, float loud)
        {
            int rate = 22050, count = (int)(rate * seconds);
            using var w = new BinaryWriter(File.Create(path));
            w.Write("RIFF".ToCharArray()); w.Write(36 + count * 2); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(count * 2);
            for (int i = 0; i < count; i++) w.Write((short)(Mathf.Sin(i * .06f) * loud * 32000f));
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator DjClipsTakeTurns()
        {
            string old = PlayerPrefs.GetString("DjPlayed", ""), folder = Path.Combine(Application.temporaryCachePath, "DjTest");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            PlayerPrefs.DeleteKey("DjPlayed");
            Announcer.Folder = folder;
            try
            {
                yield return SceneManager.LoadSceneAsync("DrivingTest");
                yield return new WaitForSecondsRealtime(.3f);
                Assert.IsNull(Object.FindAnyObjectByType<Announcer>().Playing, "an empty folder is fine");
                WriteWav(Path.Combine(folder, "quiet one.wav"), 1.5f, .02f);
                WriteWav(Path.Combine(folder, "loud #2.wav"), 1.5f, .9f);
                File.Copy("Tools/Audio/test_voice.mp3", Path.Combine(folder, "third.mp3"));
                File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a clip");
                var heard = new List<string>();
                var levels = new List<float>();
                for (int i = 0; i < 6; i++)
                {
                    yield return SceneManager.LoadSceneAsync("DrivingTest");
                    var dj = Object.FindAnyObjectByType<Announcer>();
                    float limit = Time.realtimeSinceStartup + 4f;
                    while (dj.Playing == null && Time.realtimeSinceStartup < limit) yield return null;
                    Assert.IsNotNull(dj.Playing);
                    Assert.IsTrue(dj.Voice.isPlaying);
                    heard.Add(dj.Playing);
                    var data = new float[dj.Voice.clip.samples];
                    dj.Voice.clip.GetData(data, 0);
                    levels.Add(Mathf.Sqrt(data.Average(s => s * s)));
                }
                Debug.Log("[Measure] DJ order: " + string.Join(", ", heard) + "; levels " + string.Join(" ", levels.Select(l => l.ToString("F2"))));
                Assert.AreEqual(3, heard.Take(3).Distinct().Count(), "all three before any repeats");
                Assert.AreEqual(3, heard.Skip(3).Distinct().Count());
                Assert.AreNotEqual(heard[2], heard[3]);
                Assert.Less(levels.Max() / levels.Min(), 1.25f, "quiet and loud recordings come out alike");
            }
            finally
            {
                PlayerPrefs.SetString("DjPlayed", old);
                Directory.Delete(folder, true);
            }
        }

        [UnityTest]
        public IEnumerator SkipsSongs([Values(false, true)] bool gamepad)
        {
            var behaviour = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            InputDevice device = gamepad ? InputSystem.AddDevice<Gamepad>() : InputSystem.AddDevice<Keyboard>();
            try
            {
                PlayerPrefs.SetString("SongsPlayed", "");
                yield return SceneManager.LoadSceneAsync("DrivingTest");
                var player = Object.FindAnyObjectByType<MusicPlayer>();
                var pause = Object.FindAnyObjectByType<PauseMenu>();
                var heard = new HashSet<AudioClip> { player.Playing };
                for (int i = 0; i < 3; i++)
                {
                    if (i == 2) pause.SetPaused(true);
                    if (gamepad) InputSystem.QueueStateEvent((Gamepad)device, new GamepadState().WithButton(GamepadButton.LeftShoulder));
                    else InputSystem.QueueStateEvent((Keyboard)device, new KeyboardState(Key.N));
                    for (int f = 0; f < 5; f++) yield return null; // held down: still only one skip
                    Assert.IsTrue(heard.Add(player.Playing), "a new song each press");
                    if (gamepad) InputSystem.QueueStateEvent((Gamepad)device, new GamepadState()); else InputSystem.QueueStateEvent((Keyboard)device, new KeyboardState());
                    yield return null; yield return null;
                }
                pause.SetPaused(false);
                Assert.AreEqual(4, heard.Count);
            }
            finally { InputSystem.RemoveDevice(device); InputSystem.settings.backgroundBehavior = behaviour; }
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator TrafficSharesOneLaneEachWay([ValueSource(nameof(Narrow))] string scene)
        {
            yield return SceneManager.LoadSceneAsync(scene);
            Time.captureDeltaTime = 1f / 50f;
            CarController car = FreeRoad.Player();
            var track = Object.FindAnyObjectByType<TrackPath>();
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            float first = -1f, last = 0f;
            for (float d = 0f; d < track.Length; d += 5f) if (track.Squeeze(d) > .99f) { if (first < 0f) first = d; if (d - first < 500f) last = d; }
            foreach (float d in new[] { first + 20f, (first + last) / 2f, last - 20f })
                foreach (int side in new[] { -1, 1 })
                {
                    track.Sample(d, 0f, out Vector3 p, out Quaternion r);
                    Assert.IsTrue(Physics.Raycast(p + Vector3.up, r * Vector3.right * side, out RaycastHit wall, 30f, 1 << 7), "a wall");
                    Debug.Log($"[Measure] {scene} at {d:F0} m, side {side}: wall {wall.distance:F1} m from the middle");
                    Assert.Less(wall.distance, 11f);
                    Assert.Greater(wall.distance, 6.8f);
                }

            // Park beside the way in and watch the traffic sort itself out.
            var input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car; input.track = track; car.Input = input;
            track.Sample(first - 60f, 11.5f, out Vector3 spot, out Quaternion way);
            car.Teleport(spot + Vector3.up * .05f, way, 0f);
            int passed = 0, overlaps = 0;
            float slowest = 99f, end = Time.time + 60f;
            var inside = new HashSet<TrafficVehicle>();
            while (Time.time < end)
            {
                yield return null;
                foreach (TrafficVehicle a in traffic.Active)
                {
                    if (a.Wrecked) continue;
                    slowest = Mathf.Min(slowest, a.Speed);
                    bool tight = track.Squeeze(a.Distance) > .99f;
                    if (tight) { if (inside.Add(a)) passed++; Assert.AreEqual(TrackPath.NarrowLane, Mathf.Abs(a.Offset), .05f); } else inside.Remove(a);
                    foreach (TrafficVehicle b in traffic.Active)
                        if (a != b && !b.Wrecked && Mathf.Abs(track.Gap(a.Distance, b.Distance)) < (a.Length + b.Length) / 2f && Mathf.Abs(a.Offset - b.Offset) < (a.Width + b.Width) / 2f) overlaps++;
                }
            }
            Debug.Log($"[Measure] {scene} narrow {first:F0}-{last:F0} m: {passed} vehicles went through, slowest {slowest:F0} m/s, overlaps {overlaps}");
            Assert.Greater(passed, 8);
            Assert.AreEqual(0, overlaps);
            if (!Drawing) yield break;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            input.followRoad = true; input.lane = 3f;
            foreach (bool night in new[] { false })
                foreach (var (at, name) in new[] { (first - 75f, "in"), ((first + last) / 2f - 40f, "mid"), (last - 10f, "out") })
                {
                    track.Sample(at, 3f, out Vector3 p, out Quaternion r);
                    car.Teleport(p + Vector3.up * .05f, r, 45f);
                    yield return Run(.5f);
                    yield return HandlingTests.Shot("maps/narrow_" + scene + "_" + name);
                }
        }
    }
}
