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
    /// <summary>Shortcuts and detours: solid, driveable, fair to rivals and traffic, and honest about progress.</summary>
    public class BranchTests
    {
        CarController car;
        ScriptedInput input;
        TrackPath track;

        [TearDown] public void Restore() { Time.captureDeltaTime = 0f; GameChoice.Night = false; }

        static IEnumerator Run(float seconds) { float end = Time.time + seconds; while (Time.time < end) yield return null; }

        IEnumerator Load(bool alone, bool night = false)
        {
            GameChoice.Night = night;
            yield return SceneManager.LoadSceneAsync("MeridianCity");
            Time.captureDeltaTime = 1f / 50f;
            track = Object.FindAnyObjectByType<TrackPath>();
            if (!alone) yield break;
            car = FreeRoad.Player();
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            traffic.Clear();
            traffic.enabled = false;
            yield return Run(.3f);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator BranchesHaveFloorsAndWallsAllTheWay()
        {
            yield return Load(true);
            int road = 1 << 6, wall = 1 << 7, spots = 0;
            var bad = new List<string>();
            for (int k = 1; k <= track.Branches.Length; k++)
            {
                float from = track.From(k), to = track.To(k), clear = 0f;
                for (float at = from; at <= to; at += 1f)
                {
                    float edge = track.HalfWidthAt(at, k) - .2f;
                    for (float x = -edge; x <= edge; x += 1.2f)
                    {
                        track.Sample(at, x, k, out Vector3 p, out _);
                        spots++;
                        if (!Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 5f, road)) bad.Add($"{track.Branches[k - 1].name} {at:F0}, {x:F1}: no floor");
                        else if (Mathf.Abs(hit.point.y - p.y) > .2f) bad.Add($"{track.Branches[k - 1].name} {at:F0}, {x:F1}: {hit.collider.name} {hit.point.y - p.y:F2} m off");
                    }
                    // Nothing may stand across the way, and nobody may drive out of the side.
                    track.Sample(at, 0f, k, out Vector3 mid, out Quaternion q);
                    if (!track.Branches[k - 1].closed && track.PillarsOn(k).All(p => Mathf.Abs(track.Gap(at, p)) > 4f) && Physics.Raycast(mid + Vector3.up, q * Vector3.forward, out RaycastHit block, 2f, wall)) bad.Add($"{track.Branches[k - 1].name} {at:F0}: {block.collider.name} in the way");
                    foreach (float side in new[] { -1f, 1f })
                        if (!Physics.Raycast(mid + Vector3.up, q * new Vector3(side, 0f, 0f), 60f, wall)) bad.Add($"{track.Branches[k - 1].name} {at:F0}: no wall on side {side}");
                    clear += 1f;
                }
            }
            Debug.Log($"[Measure] branches: {spots} spots, {bad.Count} bad\n[Measure]   " + string.Join("\n[Measure]   ", bad.Take(25)));
            Assert.IsEmpty(bad);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator EachShortcutDrivesCleanAndSavesTime()
        {
            yield return Load(true);
            Camera.main.enabled = false;
            for (int k = 1; k <= track.Branches.Length; k++)
            {
                if (track.Branches[k - 1].closed) continue;
                var times = new float[2];
                for (int way = 0; way < 2; way++)
                {
                    input.route = way == 0 ? 0 : k;
                    input.followRoad = true;
                    input.lane = 5.6f;
                    float start = track.From(k) - 190f, end = track.To(k) + 120f, last = start, gone = 0f, worst = 0f, began = Time.time, on = 0f;
                    int hits = 0;
                    void Hit(float speed, Vector3 where) => hits++;
                    car.GetComponent<WallGlance>().WallHit += Hit;
                    track.Sample(start, 5.6f, out Vector3 p, out Quaternion q);
                    car.Teleport(p + Vector3.up * .05f, q, 62f);
                    while (gone < end - start && Time.time - began < 30f)
                    {
                        yield return null;
                        float now = track.Project(car.Body.position, out _, out int route);
                        float moved = track.Gap(last, now);
                        worst = Mathf.Max(worst, Mathf.Abs(moved));
                        gone += moved;
                        last = now;
                        if (route == k) on += Time.deltaTime;
                    }
                    car.GetComponent<WallGlance>().WallHit -= Hit;
                    times[way] = Time.time - began;
                    Debug.Log($"[Measure] {track.Branches[k - 1].name} {(way == 0 ? "main road" : "shortcut")}: {times[way]:F2} s, {hits} wall hits, biggest step {worst:F1} m, {on:F1} s on the branch, respawns {car.GetComponent<TrackRespawner>().RespawnCount}");
                    Assert.Less(worst, 14f, "progress never jumps");
                    if (way == 1) Assert.Greater(on, 2f, "took it");
                    Assert.AreEqual(0, car.GetComponent<TrackRespawner>().RespawnCount);
                }
                Assert.Less(times[1], times[0], "worth the risk");
                Assert.Greater(times[1], times[0] - 3.5f, "but not a cheat");
            }
        }

        /// <summary>In an ordinary race some rivals take each shortcut, some don't, and all of them come out of the far end.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RivalsTakeShortcutsAndNeverGetStuckThere([Values(1, 2)] int seed)
        {
            Random.InitState(seed * 17);
            yield return Load(false);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            Camera.main.cullingMask = 0; // nothing to look at, and much quicker
            var race = Object.FindAnyObjectByType<RaceManager>();
            while (race.State == RaceState.Countdown) yield return null;
            var pilot = race.Player.GetComponent<RoadDriver>();
            pilot.enabled = true;
            pilot.TakeOver();
            race.Player.Car.Input = pilot;
            race.Player.CanWreck = false;

            Racer[] rivals = race.Racers.Where(r => !r.IsPlayer).ToArray();
            int count = track.Branches.Length;
            int[] took = new int[count + 1], through = new int[count + 1], passed = new int[count + 1], wrecked = new int[count + 1];
            var on = new int[rivals.Length];
            var since = new float[rivals.Length];
            var slow = new float[rivals.Length];
            var last = rivals.Select(r => r.Distance).ToArray();
            var stuck = rivals.Select(r => r.TimesStuck).ToArray();
            var trouble = new List<string>();
            float still = 0f, end = Time.time + 150f;
            while (Time.time < end && race.State == RaceState.Racing)
            {
                yield return null;
                still = race.Player.Car.Speed < 3f ? still + Time.deltaTime : 0f;
                if (still > 2f) { still = 0f; race.Player.GetComponent<TrackRespawner>().Respawn(); }
                for (int i = 0; i < rivals.Length; i++)
                {
                    Racer r = rivals[i];
                    float before = last[i];
                    last[i] = r.Distance;
                    string where = $"{r.DriverName} on {(on[i] > 0 ? track.Branches[on[i] - 1].name : "main")} at {r.Distance:F0}/{r.Offset:F1}";
                    if (r.TimesStuck > stuck[i]) { stuck[i] = r.TimesStuck; if (on[i] > 0) trouble.Add(where + ": wedged"); on[i] = 0; continue; }
                    if (r.IsWrecked) { if (on[i] > 0) wrecked[on[i]]++; on[i] = 0; continue; }
                    if (on[i] == 0 && r.Route > 0 && !track.Branches[r.Route - 1].closed) { on[i] = r.Route; since[i] = Time.time; slow[i] = 0f; took[r.Route]++; }
                    for (int k = 1; k <= count; k++)
                        if (r.Route == 0 && on[i] == 0 && track.Gap(before, r.Distance) is > 0f and < 20f)
                        {
                            float middle = (track.From(k) + track.To(k)) / 2f;
                            if (track.Gap(before, middle) > 0f && track.Gap(r.Distance, middle) <= 0f) passed[k]++;
                        }
                    if (on[i] == 0) continue;
                    slow[i] = r.Car.Speed < 6f ? slow[i] + Time.deltaTime : 0f;
                    if (slow[i] > 2f) { trouble.Add(where + ": standing still"); slow[i] = -99f; }
                    if (Time.time - since[i] > 20f) { trouble.Add(where + ": still there after 20 s"); since[i] = Time.time + 999f; }
                    if (track.Gap(track.To(on[i]), r.Distance) is > 5f and < 200f) { through[on[i]]++; on[i] = 0; }
                }
            }
            for (int k = 1; k <= count; k++)
                if (!track.Branches[k - 1].closed) Debug.Log($"[Measure] {track.Branches[k - 1].name}, race {seed}: taken {took[k]} times, through {through[k]}, wrecked there {wrecked[k]}, stayed on the main road {passed[k]}");
            Debug.Log($"[Measure] shortcut trouble, race {seed}: {(trouble.Count == 0 ? "none" : string.Join("; ", trouble))}");
            Assert.IsEmpty(trouble);
            for (int k = 1; k <= count; k++)
            {
                if (track.Branches[k - 1].closed) continue;
                Assert.Greater(through[k], 0, track.Branches[k - 1].name + ": nobody took it");
                Assert.Greater(passed[k], 0, track.Branches[k - 1].name + ": nobody stayed on the main road");
            }
        }

        /// <summary>A map from straight above, for planning and for the report.</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator TopDownPicture()
        {
            yield return Load(true);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            RenderSettings.fog = false;
            var eye = new GameObject("Above").AddComponent<Camera>();
            Vector3 low = Vector3.one * 1e6f, high = -low;
            for (float at = 0f; at < track.Length; at += 5f) { track.Sample(at, 0f, out Vector3 p, out _); low = Vector3.Min(low, p); high = Vector3.Max(high, p); }
            Vector3 middle = (low + high) / 2f;
            eye.orthographic = true;
            eye.orthographicSize = (high.z - low.z) / 2f + 90f;
            eye.nearClipPlane = 1f; eye.farClipPlane = 1500f;
            eye.transform.SetPositionAndRotation(middle + Vector3.up * 900f, Quaternion.Euler(90f, 0f, 0f));
            var target = new RenderTexture(2048, 2048, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            eye.targetTexture = target;
            float lod = QualitySettings.lodBias; QualitySettings.lodBias = 30f;
            yield return null; yield return null;
            eye.Render();
            QualitySettings.lodBias = lod;
            RenderTexture.active = target;
            var image = new Texture2D(2048, 2048, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 2048, 2048), 0, 0);
            RenderTexture.active = null;
            eye.targetTexture = null;
            Directory.CreateDirectory("TestOutput/part3");
            File.WriteAllBytes("TestOutput/part3/top.png", image.EncodeToPNG());
            eye.aspect = 1f;
            // Where everything is on the picture, for the labels.
            var lines = new List<string>();
            void Add(string kind, float at, int route) { track.Sample(at, 0f, route, out Vector3 p, out _); Vector3 v = eye.WorldToViewportPoint(p); lines.Add($"{kind} {at:F0} {v.x:F4} {v.y:F4}"); }
            for (float at = 0f; at < track.Length; at += 10f) Add("main", at, 0);
            for (int k = 1; k <= track.Branches.Length; k++) for (float at = track.From(k); at <= track.To(k); at += 10f) Add("branch" + k, at, k);
            File.WriteAllLines("TestOutput/part3/top.txt", lines);
        }

        /// <summary>Set SLAMWAY_VIEWS to "distance:route:offset,..." for pictures from the driver's seat.</summary>
        [UnityTest, Explicit, Timeout(400000)]
        public IEnumerator Views()
        {
            string wanted = System.Environment.GetEnvironmentVariable("SLAMWAY_VIEWS") ?? "300";
            bool night = System.Environment.GetEnvironmentVariable("SLAMWAY_NIGHT") == "1";
            yield return Load(true, night);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            input.followRoad = true;
            Directory.CreateDirectory("TestOutput/part3");
            int n = 0;
            foreach (string view in wanted.Split(','))
            {
                string[] bits = view.Split(':');
                float at = float.Parse(bits[0]);
                int route = bits.Length > 1 ? int.Parse(bits[1]) : 0;
                float lane = bits.Length > 2 ? float.Parse(bits[2]) : route > 0 ? 0f : 5.6f;
                input.route = route;
                input.lane = lane;
                track.Sample(at, lane, route, out Vector3 p, out Quaternion q);
                car.Teleport(p + Vector3.up * .05f, q, 50f);
                yield return Run(.7f);
                yield return HandlingTests.Shot($"part3/view{n++}{(night ? "n" : "")}");
            }
        }
    }
}
