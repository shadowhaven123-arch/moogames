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
    /// <summary>Drives, races and photographs every map, day and night.</summary>
    public class MapTests
    {
        static readonly string[] Scenes = { "MeridianCity", "SaltwindBay", "CinderHeights", "DrivingTest" };
        // Distance, lane, speed for each picture. The first is the one the menu uses.
        static readonly Dictionary<string, float[]> Views = new Dictionary<string, float[]>
        {
            ["MeridianCity"] = new[] { 380f, 820f, 1080f, 1560f, 1780f, 2760f, 3080f, 3700f, 4080f },
            ["SaltwindBay"] = new[] { 300f, 640f, 860f, 1250f, 2700f, 2850f, 3270f },
            ["CinderHeights"] = new[] { 290f, 120f, 640f, 1150f, 1590f, 3240f, 4060f },
            ["DrivingTest"] = new[] { 180f, 560f, 1050f, 1400f, 1900f, 2560f }
        };

        CarController car;
        ScriptedInput input;
        TrackPath track;

        [TearDown] public void Restore() { Time.captureDeltaTime = 0f; GameChoice.Night = false; }

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        IEnumerator Load(string scene, bool night, bool alone)
        {
            GameChoice.Night = night;
            yield return SceneManager.LoadSceneAsync(scene);
            Time.captureDeltaTime = 1f / 50f;
            track = Object.FindAnyObjectByType<TrackPath>();
            if (!alone) yield break;
            car = FreeRoad.Player();
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            yield return Run(.3f);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator Pictures([ValueSource(nameof(Scenes))] string scene, [Values(false, true)] bool night)
        {
            Directory.CreateDirectory("TestOutput/maps");
            yield return Load(scene, night, true);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            input.followRoad = true;
            input.lane = 5.6f;
            int n = 0;
            foreach (float at in Views[scene])
            {
                track.Sample(at, 5.6f, out Vector3 p, out Quaternion r);
                car.Teleport(p + Vector3.up * .05f, r, 58f);
                yield return Run(.9f);
                yield return HandlingTests.Shot("maps/" + scene + (night ? "_night" : "_day") + n++);
            }
        }

        /// <summary>A clean lap on each side of the road with the boost held down and nobody else about. Lists every jump.</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator CleanLapsFlatOut([ValueSource(nameof(Scenes))] string scene)
        {
            yield return Load(scene, false, true);
            Object.FindAnyObjectByType<TrafficManager>().gameObject.SetActive(false);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            Camera.main.enabled = false;
            var boost = car.GetComponent<BoostSystem>();
            input.followRoad = input.boost = true;
            var jumps = new List<string>();
            float worst = 0f;
            foreach (float lane in new[] { 5.6f, -5.6f })
            {
                input.lane = lane;
                track.Sample(60f, lane, out Vector3 p, out Quaternion r);
                car.Teleport(p + Vector3.up * .05f, r, 70f);
                float gone = 0f, last = 60f, end = Time.time + 110f, air = 0f, top = 0f, off = 0f, fast = 0f, still = 0f;
                int pillars = 0;
                while (gone < track.Length && Time.time < end)
                {
                    boost.SetAmount(100f);
                    float at = track.Project(car.Body.position, out float side);
                    gone += track.Gap(last, at); last = at;
                    // This driver does not look out for pillars, so one may stop it. Nothing else ever should.
                    still = car.Speed < 3f ? still + Time.deltaTime : 0f;
                    if (still > 1f)
                    {
                        still = 0f; pillars++;
                        string by = string.Join(",", Physics.OverlapSphere(car.Body.position + Vector3.up, 5f, 1 << 7).Select(c => c.name));
                        jumps.Add($"lane {lane}: stopped at {at:F0} m, {side:F1} across, by {by}");
                        Assert.IsTrue(by.Contains("Pillar") && pillars < 3, $"trapped at {at:F0} m, {side:F1} across, by {by}");
                        car.GetComponent<TrackRespawner>().Respawn();
                    }
                    track.Sample(at, 0f, out Vector3 road, out _);
                    float high = car.Body.position.y - road.y;
                    if (!car.Suspension.Grounded)
                    {
                        if (air == 0f) { off = at; fast = car.Speed; top = 0f; }
                        air += Time.deltaTime; top = Mathf.Max(top, high);
                    }
                    else if (air > 0f)
                    {
                        if (air > .35f) jumps.Add($"lane {lane}: off at {off:F0} m doing {fast * 2.237f:F0} mph, {air:F2} s in the air, {top:F1} m up, down at {at:F0} m, {side:F1} across");
                        worst = Mathf.Max(worst, top); air = 0f;
                    }
                    yield return null;
                }
                jumps.Add($"lane {lane}: {gone / track.Length:F1} laps");
                Assert.Greater(gone, track.Length * .97f, "saw the whole lap");
            }
            Debug.Log($"[Measure] {scene} clean: highest {worst:F1} m\n[Measure]   " + string.Join("\n[Measure]   ", jumps));
            Assert.Less(worst, 4.5f, "the biggest real jump, on the test track, is 3.8 m");
        }

        /// <summary>The land under the map must never come up through the road: at speed even a low lip is a ramp.</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator NothingPokesThroughTheRoad([ValueSource(nameof(Scenes))] string scene)
        {
            yield return Load(scene, false, true);
            Object.FindAnyObjectByType<TrafficManager>().gameObject.SetActive(false);
            int mask = 1 << LayerMask.NameToLayer("Road");
            var bad = new List<string>();
            int spots = 0;
            float worst = 0f;
            for (float at = 0f; at < track.Length; at += 1f)
            {
                float edge = track.HalfWidthAt(at) - .3f;
                for (float across = -edge; across <= edge; across += 1.5f)
                {
                    track.Sample(at, across, out Vector3 p, out _);
                    spots++;
                    if (!Physics.Raycast(p + Vector3.up * 2.5f, Vector3.down, out RaycastHit hit, 5f, mask)) { bad.Add($"{at:F0} m, {across:F1}: no road"); continue; }
                    if (!hit.collider.name.StartsWith("Ground")) continue;
                    worst = Mathf.Max(worst, hit.point.y - p.y);
                    bad.Add($"{at:F0} m, {across:F1}: {hit.collider.name} {hit.point.y - p.y:F2} m above");
                }
            }
            Debug.Log($"[Measure] {scene}: {spots} spots, {bad.Count} bad, worst {worst:F2} m\n[Measure]   " + string.Join("\n[Measure]   ", bad.Take(12)));
            Assert.IsEmpty(bad);
        }

        /// <summary>A rival close in front, beside or behind at night must not flood the screen with light.</summary>
        [UnityTest, Timeout(400000)]
        public IEnumerator CloseRivalDoesNotGlareAtNight()
        {
            yield return Load("MeridianCity", true, false);
            var race = Object.FindAnyObjectByType<RaceManager>();
            car = race.Player.Car;
            while (race.State == RaceState.Countdown || race.Opening) yield return null;
            race.Player.CanWreck = false;
            car.Input = null;
            race.enabled = false;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            Object.FindAnyObjectByType<TrafficManager>().Clear();
            Object.FindAnyObjectByType<TrafficManager>().enabled = false;
            Racer[] rivals = race.Racers.Where(r => !r.IsPlayer).ToArray();
            foreach (Racer r in rivals) { r.GetComponent<RivalDriver>().enabled = false; r.gameObject.SetActive(false); }
            Texture2D picture = null;
            float Bright()
            {
                var target = RenderTexture.GetTemporary(640, 360, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                Camera.main.targetTexture = target; Camera.main.Render(); Camera.main.targetTexture = null;
                if (!picture) picture = new Texture2D(640, 360, TextureFormat.RGB24, false);
                RenderTexture.active = target; picture.ReadPixels(new Rect(0, 0, 640, 360), 0, 0); RenderTexture.active = null;
                RenderTexture.ReleaseTemporary(target);
                return (float)picture.GetPixels32().Average(p => (p.r + p.g + p.b) / 7.65);
            }
            IEnumerator Place(Racer rival, float ahead, float across)
            {
                for (int i = 0; i < 25; i++)
                {
                    track.Sample(260f, 5.6f, out Vector3 p, out Quaternion q);
                    car.Teleport(p + Vector3.up * .05f, q, 0f);
                    if (rival) { track.Sample(260f + ahead, 5.6f + across, out p, out q); rival.Car.Teleport(p + Vector3.up * .05f, q, 0f); }
                    yield return null;
                }
            }
            yield return Place(null, 0f, 0f);
            float alone = Bright();
            string report = "";
            float worst = 0f;
            for (int i = 0; i < rivals.Length; i++)
            {
                rivals[i].gameObject.SetActive(true);
                foreach (var (ahead, across) in new[] { (5.2f, 0f), (3.5f, 2.3f), (-5.5f, .6f) })
                {
                    yield return Place(rivals[i], ahead, across);
                    float b = Bright();
                    worst = Mathf.Max(worst, b - alone);
                    Assert.Greater(b, alone - 4f, "still enough light to see by");
                    report += $" {rivals[i].DriverName}@{ahead}: {b:F1}%";
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && (i == 0 || ahead > 5f)) yield return HandlingTests.Shot($"glare{i}_{ahead:F0}");
                }
                rivals[i].gameObject.SetActive(false);
            }
            Debug.Log($"[Measure] night glare, brightness of the whole screen: alone {alone:F1}%,{report}");
            Assert.Less(worst, 1.5f, "one car should not change the light on the whole street");
        }

        [UnityTest, Explicit, Timeout(400000)]
        public IEnumerator TunnelExitPictures()
        {
            yield return Load("MeridianCity", false, true);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            int n = 0;
            foreach (float at in new[] { 3850f, 3900f, 3985f })
            {
                track.Sample(at, n == 2 ? 6f : 0f, out Vector3 p, out Quaternion r);
                car.Teleport(p + Vector3.up * .05f, r * Quaternion.Euler(0f, n == 2 ? 180f : 0f, 0f), 6f);
                yield return Run(1f);
                yield return HandlingTests.Shot("tunnel_exit" + n++);
            }
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator TunnelEchoes()
        {
            yield return Load("MeridianCity", false, false);
            var race = Object.FindAnyObjectByType<RaceManager>();
            race.StandingStart();
            yield return Run(3.4f);
            race.Player.CanWreck = false;
            var space = race.GetComponent<SpaceAudio>();
            float open = float.MaxValue, inside = float.MinValue, where = 0f;
            for (float at = 100f; at < track.Length; at += 40f)
            {
                track.Sample(at, 5.6f, out Vector3 p, out Quaternion r);
                race.Player.Car.Teleport(p + Vector3.up * .05f, r, 30f);
                Object.FindAnyObjectByType<ChaseCamera>().Snap();
                yield return Run(.1f);
                open = Mathf.Min(open, space.Echo);
                if (space.Echo > inside) { inside = space.Echo; where = at; }
            }
            Debug.Log($"[Measure] echo {open:F0} dB in the open, {inside:F0} dB in the tunnel at {where:F0} m");
            Assert.Less(open, -50f); Assert.Greater(inside, -12f);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator CarsAndLampsCastShadows([ValueSource(nameof(Scenes))] string scene)
        {
            yield return Load(scene, true, true);
            input.followRoad = true;
            input.lane = 5.6f;
            track.Sample(150f, 5.6f, out Vector3 p, out Quaternion r);
            car.Teleport(p + Vector3.up * .05f, r, 50f);
            var under = car.GetComponent<GroundShadow>();
            var lamps = GameObject.Find("StreetLamps").GetComponent<StreetLamps>();
            var before = new Dictionary<Light, float>();
            yield return Run(1f); // the camera has to catch up after the teleport
            float jump = 0f, darkest = 0f; int most = 0, seen = 0;
            for (float end = Time.time + 6f; Time.time < end;)
            {
                yield return null;
                darkest = Mathf.Max(darkest, under.Darkness);
                most = Mathf.Max(most, lamps.CastingShadows);
                if (lamps.CastingShadows > 0) seen++;
                foreach (Light l in lamps.GetComponentsInChildren<Light>(true))
                {
                    float now = l.enabled && l.shadows != LightShadows.None ? l.shadowStrength : 0f;
                    if (before.TryGetValue(l, out float was)) jump = Mathf.Max(jump, Mathf.Abs(now - was));
                    before[l] = now;
                }
            }
            Debug.Log($"[Measure] {scene} shadows: {most} lamps at most, seen in {seen} frames, biggest step {jump:F2}, patch {darkest:F2}");
            Assert.That(most, Is.InRange(1, 8));
            Assert.Less(jump, .3f, "lamp shadows fade, never pop");
            Assert.Greater(darkest, .7f);
            foreach (TrafficVehicle v in Object.FindObjectsByType<TrafficVehicle>()) if (!v.Wrecked) Assert.Greater(v.GetComponent<GroundShadow>().Darkness, .7f, v.name);
            car.Teleport(car.transform.position + Vector3.up * 5f, car.transform.rotation, 0f);
            yield return null;
            Assert.Less(under.Darkness, .1f, "fades in the air");
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator TurnArrowPictures([ValueSource(nameof(Scenes))] string scene, [Values(false, true)] bool night)
        {
            yield return Load(scene, night, true);
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            var bends = new List<float>();
            foreach (FloatingArrows group in Object.FindObjectsByType<FloatingArrows>())
            {
                float first = float.MaxValue, at = 0f;
                float middle = 0f;
                bool started = false;
                foreach (MeshFilter part in group.GetComponentsInChildren<MeshFilter>())
                {
                    Assert.IsNull(part.GetComponent<Collider>(), "arrows are only for looking at");
                    Bounds b = part.GetComponent<Renderer>().bounds;
                    if (!started) { middle = track.Project(b.center, out _); started = true; }
                    foreach (Vector3 v in part.sharedMesh.vertices)
                    {
                        float d = track.Project(part.transform.TransformPoint(v), out _), gap = track.Gap(middle, d);
                        if (gap < first) { first = gap; at = d; }
                    }
                }
                bends.Add(at);
            }
            bends.Sort();
            Debug.Log($"[Measure] {scene} arrows: {bends.Count} groups at {string.Join(" ", bends.ConvertAll(b => b.ToString("F0")))}");
            Assert.Greater(bends.Count, 2);
            input.followRoad = true;
            input.lane = 5.6f;
            for (int n = 0; n < (night ? 5 : 2); n++)
            {
                float at = bends[n * bends.Count / (night ? 5 : 2)];
                track.Sample(at - 75f, 5.6f, out Vector3 p, out Quaternion r);
                car.Teleport(p + Vector3.up * .05f, r, 58f);
                yield return Run(.9f);
                yield return HandlingTests.Shot("maps/arrows_" + scene + (night ? "_night" : "_day") + n);
            }
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator DrivesACleanLap([ValueSource(nameof(Scenes))] string scene)
        {
            yield return Load(scene, false, true);
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            traffic.Clear();
            traffic.enabled = false;
            var respawner = car.GetComponent<TrackRespawner>();
            int hits = 0;
            var places = new System.Text.StringBuilder();
            car.GetComponent<WallGlance>().WallHit += (speed, point) => { hits++; places.Append(" " + track.Project(point, out float _).ToString("F0")); };
            track.Sample(20f, 3f, out Vector3 p, out Quaternion r);
            car.Teleport(p + Vector3.up * .05f, r, 30f);
            input.followRoad = true;
            input.allowDrift = true;
            input.lane = 3f;
            float covered = 0f, last = 20f, start = Time.time, air = 0f, longestAir = 0f, thisAir = 0f, slowest = 999f, worstTilt = 0f, slowAt = 0f;
            while (covered < track.Length && Time.time - start < 130f)
            {
                float now = track.Project(car.transform.position, out _);
                covered += track.Gap(last, now);
                last = now;
                if (car.Suspension.GroundedWheels == 0) { air += Time.deltaTime; thisAir += Time.deltaTime; longestAir = Mathf.Max(longestAir, thisAir); } else thisAir = 0f;
                if (Time.time - start > 6f && car.Speed < slowest) { slowest = car.Speed; slowAt = now; }
                worstTilt = Mathf.Max(worstTilt, Vector3.Angle(car.transform.up, Vector3.up));
                yield return null;
            }
            float lap = Time.time - start;
            Debug.Log($"[Measure] {scene} lap {lap:F1}s, average {track.Length / lap * 3.6f:F0} km/h, slowest {slowest * 3.6f:F0} at {slowAt:F0} m, air {air:F1}s longest {longestAir:F2}s, worst tilt {worstTilt:F0}, wall hits {hits} at{places}, respawns {respawner.RespawnCount}");
            Assert.Less(lap, 125f);
            Assert.AreEqual(0, respawner.RespawnCount);
            Assert.Less(worstTilt, 40f);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator RivalsRaceProperly([ValueSource(nameof(Scenes))] string scene)
        {
            yield return Load(scene, true, false);
            var race = Object.FindAnyObjectByType<RaceManager>();
            var wrecks = new Dictionary<WreckCause, int>();
            var where = new System.Text.StringBuilder();
            race.Wreck += (victim, by, cause) => { wrecks.TryGetValue(cause, out int n); wrecks[cause] = n + 1; where.Append($" {victim.DriverName}:{cause}{(by == null ? "" : "(" + by.DriverName + ")")}@{victim.Distance:F0}/{victim.Offset:F1}"); };
            // The player is driven by the same code that takes over in takedown shots.
            while (race.State == RaceState.Countdown) yield return null;
            var pilot = race.Player.GetComponent<RoadDriver>();
            pilot.enabled = true;
            pilot.TakeOver();
            race.Player.Car.Input = pilot;
            race.Player.CanWreck = false;
            float end = Time.time + 75f, nextNote = 0f, still = 0f;
            int resets = 0, falls = 0;
            var slow = new System.Text.StringBuilder();
            while (Time.time < end)
            {
                // Over a ledge the game would wreck it and put it back. It cannot wreck, so that is done here.
                track.Sample(race.Player.Distance, 0f, race.Player.Route, out Vector3 road, out _);
                if (Mathf.Abs(race.Player.Offset) > track.HalfWidth + 1f && race.Player.Car.Body.position.y < road.y - 1f) { still = 0f; falls++; slow.Append($" [FELL at {race.Player.Distance:F0}m,{race.Player.Offset:F1}]"); race.Player.GetComponent<TrackRespawner>().Respawn(); }
                // It cannot wreck or back up, so like a stuck person it presses reset.
                still = race.Player.Car.Speed < 3f ? still + Time.deltaTime : 0f;
                if (still > 2f) { still = 0f; resets++; slow.Append($" [RESET at {race.Player.Distance:F0}m,{race.Player.Offset:F1} touching {string.Join(",", System.Array.ConvertAll(Physics.OverlapBox(race.Player.transform.position + Vector3.up * .7f, new Vector3(1.4f, .5f, 3f), race.Player.transform.rotation), c => c.name))}]"); race.Player.GetComponent<TrackRespawner>().Respawn(); }
                if (race.Player.Car.Speed < 45f && Time.time > nextNote && Time.time < end - 68f == false) { nextNote = Time.time + 1f; slow.Append($" {race.Player.Distance:F0}m,{race.Player.Offset:F0}/{race.Player.Car.Speed:F0}"); }
                yield return null;
            }
            float slowest = float.MaxValue;
            var spread = new System.Text.StringBuilder();
            foreach (Racer r in race.Racers) { if (r != race.Player) slowest = Mathf.Min(slowest, r.Progress); spread.Append($" {r.DriverName} {r.Progress:F0}"); }
            Debug.Log($"[Measure] {scene} race after 75 s:{spread}. Wrecks:{where}. Player resets {resets}, falls {falls}, slow at:{slow}");
            Assert.LessOrEqual(resets, 2);
            Assert.Greater(slowest, track.Length * .75f, "someone got stuck");
            // The stand-in player stops dead against traffic instead of wrecking, so it may lag.
            Assert.Greater(race.Player.Progress, track.Length * .55f, "the player got stuck");
        }

        /// <summary>Hides one group of things at a time, at three places, to see what each costs to draw.</summary>
        [UnityTest, Explicit, Timeout(400000)]
        public IEnumerator WhatCosts([Values(false, true)] bool night)
        {
            if (Application.isEditor) Assert.Ignore("runs in a built player");
            yield return Load("MeridianCity", night, true);
            Time.captureDeltaTime = 0f;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            Renderer[] all = Object.FindObjectsByType<Renderer>();
            string Path(Transform t) => t ? Path(t.parent) + "/" + t.name : "";
            var groups = new Dictionary<string, System.Func<string, bool>>
            {
                ["nothing"] = p => false, ["modelled walls"] = p => p.Contains("_Modelled_"), ["all kit"] = p => p.Contains("/Buildings/"), ["grime"] = p => p.Contains("/Grime"),
                ["detail"] = p => p.Contains("/Detail"), ["city"] = p => p.Contains("/City"), ["breakables"] = p => p.Contains("reakable"), ["landmarks"] = p => p.Contains("andmark"), ["stack"] = p => p.Contains("Stack")
            };
            var paths = all.Select(r => Path(r.transform)).ToArray();
            var report = new System.Text.StringBuilder();
            foreach (var g in groups)
            {
                var off = new List<Renderer>();
                for (int i = 0; i < all.Length; i++) if (all[i] && all[i].enabled && g.Value(paths[i])) { all[i].enabled = false; off.Add(all[i]); }
                report.Append($" | without {g.Key} ({off.Count}):");
                foreach (float at in new[] { 60f, 1480f, 2400f })
                {
                    track.Sample(at, 5.6f, out Vector3 p, out Quaternion r);
                    car.Teleport(p + Vector3.up * .05f, r, 0f);
                    yield return new WaitForSecondsRealtime(.5f);
                    int n = 0;
                    float from = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - from < .8f) { n++; yield return null; }
                    report.Append($" {(Time.realtimeSinceStartup - from) * 1000f / n:F2}");
                }
                foreach (Renderer r in off) if (r) r.enabled = true;
            }
            Debug.Log($"[Measure] ms fps cost {(night ? "night" : "day")}, {all.Length} renderers{report}");
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator FrameRateOnMaps([ValueSource(nameof(Scenes))] string scene, [Values(false, true)] bool night)
        {
            if (Application.isEditor) Assert.Ignore("runs in a built player");
            yield return Load(scene, night, true);
            Time.captureDeltaTime = 0f;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            input.followRoad = input.allowDrift = true;
            input.lane = 5.6f;
            input.boost = true;
            var boost = car.GetComponent<BoostSystem>();
            yield return Run(2.5f);
            var times = new List<float>();
            float end = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < end) { boost.SetAmount(100f); times.Add(Time.unscaledDeltaTime); yield return null; }
            yield return new WaitForEndOfFrame();
            string file = Path.Combine(Application.persistentDataPath, "fps_" + scene + (night ? "_night" : "_day") + ".png");
            File.WriteAllBytes(file, ScreenCapture.CaptureScreenshotAsTexture().EncodeToPNG());
            times.Sort();
            float slow = times[(int)(times.Count * .99f)];
            Debug.Log($"[Measure] {scene} {(night ? "night" : "day")} {Screen.width}x{Screen.height}: average {times.Count / 12f:F0} fps, 1% low {1f / slow:F0} fps, worst {times[times.Count - 1] * 1000f:F1} ms");
            Assert.Less(slow, 1f / 60f);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator FinishSignHangsOverTheLine([ValueSource(nameof(Scenes))] string scene, [Values(false, true)] bool night)
        {
            yield return Load(scene, night, true);
            var sign = Object.FindAnyObjectByType<FloatingSign>();
            Assert.IsNotNull(sign);
            Assert.IsFalse(sign.Shown, "hidden until the last lap");
            Assert.AreEqual(0, sign.GetComponentsInChildren<Renderer>().Length);
            sign.Show(true);
            float low = float.MaxValue, high = float.MinValue, end = Time.time + 3f;
            Bounds box = default;
            while (Time.time < end)
            {
                Renderer[] parts = sign.GetComponentsInChildren<Renderer>();
                box = parts[0].bounds;
                foreach (Renderer part in parts) box.Encapsulate(part.bounds);
                low = Mathf.Min(low, box.min.y); high = Mathf.Max(high, box.min.y);
                yield return null;
            }
            Assert.Greater(high - low, .3f, "it bobs");
            foreach (RaycastHit hit in Physics.RaycastAll(box.center, Vector3.down, 30f, 1 << 6))
                Assert.Greater(low - hit.point.y, 5f, "traffic fits under it");
            var race = Object.FindAnyObjectByType<RaceManager>();
            foreach (Behaviour b in Camera.main.GetComponents<Behaviour>()) if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            Camera.main.fieldOfView = 60f;
            foreach (int way in new[] { 1, -1 })
            {
                Vector3 ahead = Vector3.ProjectOnPlane(race.Player.transform.forward, Vector3.up).normalized * way;
                Camera.main.transform.position = box.center - ahead * 30f + Vector3.down * 5f;
                Camera.main.transform.rotation = Quaternion.LookRotation(ahead + Vector3.up * .06f);
                yield return HandlingTests.Shot("maps/finish_" + scene + (night ? "_night" : "_day") + (way > 0 ? "" : "_back"));
            }
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator MenuAndCarPictures()
        {
            yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
            yield return Run(.6f);
            yield return HandlingTests.Shot("maps/menu_day");
            var menu = Object.FindAnyObjectByType<MainMenu>();
            menu.Move(1);
            menu.ToggleNight();
            yield return Run(.6f);
            yield return HandlingTests.Shot("maps/menu_night");
            GameChoice.Map = 0;
            foreach (bool night in new[] { false, true })
            {
                yield return Load("MeridianCity", night, false);
                yield return Run(1.2f);
                yield return HandlingTests.Shot("maps/grid_" + (night ? "night" : "day"));
                var race = Object.FindAnyObjectByType<RaceManager>();
                foreach (Behaviour b in Camera.main.GetComponents<Behaviour>()) if (b.GetType().Name == "CinemachineBrain") b.enabled = false;
                Transform rival = race.Racers[1].transform;
                foreach (Racer r in race.Racers) if (r != race.Player) { rival = r.transform; break; }
                Camera.main.fieldOfView = 45f;
                foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
                int n = 0;
                foreach (Transform car in new[] { race.Player.transform, rival })
                {
                    Camera.main.transform.position = car.position + car.right * 3.2f + car.forward * 5f + Vector3.up * 1.1f;
                    Camera.main.transform.LookAt(car.position + Vector3.up * .5f);
                    yield return HandlingTests.Shot("maps/car" + n++ + (night ? "_night" : "_day"));
                }
            }
        }

        [UnityTest]
        public IEnumerator ResetGetsAwayFromAPillar()
        {
            yield return Load("DrivingTest", false, true);
            foreach (float side in new[] { .2f, -.5f })
            {
                float pillar = track.Pillars[0];
                track.Sample(pillar - 3.2f, side, out Vector3 p, out Quaternion r);
                car.Teleport(p + Vector3.up * .05f, r, 0f);
                yield return Run(.2f);
                car.GetComponent<TrackRespawner>().Respawn();
                input.throttle = 1f;
                yield return Run(2.5f);
                Assert.Greater(track.Gap(pillar, track.Project(car.transform.position, out _)), 30f, "past the pillar");
            }
        }

        [UnityTest]
        public IEnumerator CarOnTheFlyoverStaysOnIt()
        {
            yield return Load("MeridianCity", false, true);
            foreach (float at in new[] { 1010f, 1085f, 1160f })
                foreach (float offset in new[] { -6f, 0f, 6f })
                {
                    track.Sample(at, offset, out Vector3 p, out _);
                    Assert.Less(Mathf.Abs(track.Gap(at, track.Project(p + Vector3.up * .5f, out _))), 3f, $"flyover {at}, {offset}");
                }
            track.Sample(1030f, 4.5f, out Vector3 start, out Quaternion way);
            car.Teleport(start + Vector3.up * .05f, way, 60f);
            input.followRoad = true;
            input.lane = 4.5f;
            yield return Run(1.8f);
            Assert.AreEqual(0, car.GetComponent<TrackRespawner>().RespawnCount);
            Assert.Greater(car.transform.position.y, 7.5f);
        }

        [UnityTest]
        public IEnumerator PausingInSlowMotionHoldsAndComesBack()
        {
            yield return Load("MeridianCity", false, false);
            var race = Object.FindAnyObjectByType<RaceManager>();
            var crashes = Object.FindAnyObjectByType<CrashSystem>();
            var pause = Object.FindAnyObjectByType<PauseMenu>();
            while (race.State == RaceState.Countdown) yield return null;
            yield return Run(1f);
            race.Player.Wreck(null, WreckCause.Wall);
            yield return null;
            yield return null;
            Assert.IsTrue(crashes.Crashing);
            float slow = Time.timeScale;
            Assert.Less(slow, 1f);
            pause.SetPaused(true);
            for (int i = 0; i < 200; i++) { Assert.AreEqual(0f, Time.timeScale); yield return null; }
            Assert.IsTrue(crashes.Crashing, "the crash waits");
            pause.SetPaused(false);
            Assert.AreEqual(slow, Time.timeScale, .001f);
            for (int i = 0; i < 300 && crashes.Crashing; i++) yield return null;
            Assert.IsFalse(crashes.Crashing);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual(.01f, Time.fixedDeltaTime, .0001f);
        }

        [UnityTest]
        public IEnumerator SlidersChangeAndKeepTheVolume()
        {
            yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
            yield return null;
            float music = AudioLevels.Music, effects = AudioLevels.Effects;
            var options = Object.FindAnyObjectByType<OptionsPanel>();
            options.Open();
            options.Set(0, .2f);
            options.Set(1, .8f);
            yield return HandlingTests.Shot("maps/options");
            Assert.AreEqual(.2f, PlayerPrefs.GetFloat("MusicLevel"), .001f);
            Assert.AreEqual(.8f, PlayerPrefs.GetFloat("EffectsLevel"), .001f);
            options.Set(0, music);
            options.Set(1, effects);
            options.Close();
            Assert.IsTrue(options.Busy, "the closing key press must not reach the menu behind");
            yield return null;
            Assert.IsFalse(options.Busy);
        }

        [UnityTest]
        public IEnumerator MenuStartsTheChosenMap()
        {
            yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
            yield return null;
            var menu = Object.FindAnyObjectByType<MainMenu>();
            GameChoice.Map = 0;
            GameChoice.Night = false;
            menu.Move(1);
            menu.ToggleNight();
            menu.Go();
            float end = Time.realtimeSinceStartup + 30f;
            while (SceneManager.GetActiveScene().name != "SaltwindBay" && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
            Assert.AreEqual("SaltwindBay", SceneManager.GetActiveScene().name);
            Assert.IsTrue(TimeOfDay.IsNight);
            // Pausing really stops the game, and carrying on brings it back.
            var pause = Object.FindAnyObjectByType<PauseMenu>();
            pause.SetPaused(true);
            Assert.AreEqual(0f, Time.timeScale);
            yield return null;
            pause.SetPaused(false);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsTrue(Object.FindAnyObjectByType<PlayerCarInput>().enabled);
            GameChoice.Map = 0;
        }
    }
}
