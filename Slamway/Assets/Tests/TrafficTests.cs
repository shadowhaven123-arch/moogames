using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    public class TrafficTests
    {
        CarController car;
        ScriptedInput input;
        TrackPath track;
        TrafficManager traffic;
        NearMissDetector detector;
        TrackRespawner respawner;
        readonly List<NearMiss> misses = new List<NearMiss>();
        int hits;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            Time.captureDeltaTime = 1f / 50f;
            car = FreeRoad.Player();
            track = Object.FindAnyObjectByType<TrackPath>();
            traffic = Object.FindAnyObjectByType<TrafficManager>();
            detector = car.GetComponent<NearMissDetector>();
            respawner = car.GetComponent<TrackRespawner>();
            misses.Clear();
            hits = 0;
            detector.Missed += misses.Add;
            detector.HitTraffic += speed => hits++;
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            yield return Run(0.5f);
        }

        [TearDown] public void Restore() => Time.captureDeltaTime = 0f;

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        static void Report(string text) => Debug.Log("[Measure] " + text);

        IEnumerator Put(float distance, float offset, float speed)
        {
            track.Sample(distance, offset, out Vector3 p, out Quaternion r);
            car.Teleport(p + Vector3.up * 0.02f, r, speed);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            traffic.Clear();
        }

        int Prefab(string name)
        {
            for (int i = 0; i < 40; i++)
            {
                TrafficVehicle v = traffic.Place(i, 0, traffic.PlayerDistance + 400f);
                bool match = v.name.Contains(name);
                traffic.Clear();
                if (match) return i;
            }
            throw new System.Exception("no " + name);
        }

        [UnityTest]
        public IEnumerator FlowsBothWaysAndNeverWallsOffTheRoad()
        {
            input.throttle = 0f;
            int least = 999, most = 0, blocked = 0, checks = 0;
            float worstOffRoad = 0f;
            for (int leg = 0; leg < 2; leg++)
            {
                // First parked, then flat out on the shoulder.
                if (leg == 1) { input.followRoad = true; input.allowDrift = false; input.lane = 11.9f; }
                float end = Time.time + 25f;
                while (Time.time < end)
                {
                    yield return null;
                    int same = 0, oncoming = 0;
                    foreach (TrafficVehicle a in traffic.Active)
                    {
                        if (a.Direction > 0) same++; else oncoming++;
                        if (a.Wrecked || traffic.Ahead(a.Distance) < 5f) continue; // a queue behind a parked player is fine
                        track.Sample(a.Distance, a.Offset, out Vector3 want, out _);
                        worstOffRoad = Mathf.Max(worstOffRoad, Vector3.Distance(want, a.GetComponent<Rigidbody>().position));
                        var lanes = new HashSet<int> { a.Lane };
                        foreach (TrafficVehicle b in traffic.Active)
                            if (!b.Wrecked && b.Direction == a.Direction && Mathf.Abs(traffic.Ahead(a.Distance) - traffic.Ahead(b.Distance)) < 12f) lanes.Add(b.Lane);
                        if (lanes.Count > 1) blocked++;
                    }
                    checks++;
                    least = Mathf.Min(least, Mathf.Min(same, oncoming));
                    most = Mathf.Max(most, same + oncoming);
                }
            }
            Report($"traffic: fewest one way {least}, most in total {most}, fewer than two lanes open {blocked} times in {checks} checks, worst lane error {worstOffRoad:F2} m, hits {hits}");
            Assert.Greater(least, 2);
            Assert.AreEqual(0, blocked);
            Assert.Less(worstOffRoad, 1f);
        }

        [UnityTest]
        public IEnumerator NearMissCountsOnlyCloseCleanPasses()
        {
            int sedan = Prefab("Sedan");
            // Lane 1 is centred on 5.625 m. The sedan is 1.86 m wide and the car 1.95 m.
            float touching = (1.86f + 1.95f) / 2f;
            foreach ((float gap, bool oncoming, int expected) in new[] { (0.6f, false, 1), (2.2f, false, 0), (0.6f, true, 1) })
            {
                int lane = oncoming ? 4 : 1;
                float centre = oncoming ? -5.625f : 5.625f;
                yield return Put(150f, centre + touching + gap, 65f);
                misses.Clear();
                traffic.Place(sedan, lane, traffic.PlayerDistance + 60f);
                input.throttle = 1f;
                float end = Time.time + 2.4f;
                while (Time.time < end) { yield return null; if (misses.Count > 0) break; }
                Report($"pass at {gap} m, oncoming {oncoming}: {misses.Count} near misses" + (misses.Count > 0 ? $", measured gap {misses[0].Gap:F2}" : ""));
                Assert.AreEqual(expected, misses.Count);
                if (expected == 1) { Assert.AreEqual(oncoming, misses[0].Oncoming); Assert.AreEqual(gap, misses[0].Gap, 0.25f); }
            }
            Assert.AreEqual(0, hits);

            yield return Put(150f, 5.625f + touching + 0.5f, 65f);
            misses.Clear();
            traffic.Place(sedan, 1, traffic.PlayerDistance + 40f);
            traffic.Place(sedan, 1, traffic.PlayerDistance + 75f);
            float stop = Time.time + 2.6f;
            while (Time.time < stop && misses.Count < 2) yield return null;
            Assert.AreEqual(2, misses.Count);
            Assert.AreEqual(misses[0].Chain + 1, misses[1].Chain, "second one chains");
        }

        [UnityTest]
        public IEnumerator CrashingIntoTrafficIsSurvivable([Values("Sedan", "Bus")] string kind, [Values(false, true)] bool oncoming)
        {
            int prefab = Prefab(kind);
            yield return Put(150f, oncoming ? -5.2f : 5.2f, 65f);
            misses.Clear();
            TrafficVehicle target = traffic.Place(prefab, oncoming ? 4 : 1, traffic.PlayerDistance + 45f);
            input.throttle = 1f;
            float before = car.Speed, tilt = 0f, high = 0f, slowest = 999f, stop = Time.time + 5f;
            while (Time.time < stop)
            {
                yield return null;
                if (hits == 0) { before = car.Speed; continue; }
                tilt = Mathf.Max(tilt, Vector3.Angle(car.transform.up, Vector3.up));
                float ground = track.Project(car.transform.position, out _);
                track.Sample(ground, 0f, out Vector3 centre, out _);
                high = Mathf.Max(high, car.transform.position.y - centre.y);
                slowest = Mathf.Min(slowest, car.Speed);
            }
            Report($"hit {kind} oncoming={oncoming}: {before * 3.6f:F0} km/h, slowest {slowest * 3.6f:F0}, after {car.Speed * 3.6f:F0}, tilt {tilt:F0} deg, height {high:F1} m, respawns {respawner.RespawnCount}, knocked loose {target.Wrecked}, facing road {Vector3.Dot(car.transform.forward, car.TravelDirection):F2}");
            Assert.GreaterOrEqual(hits, 1);
            Assert.AreEqual(0, misses.Count, "a crash is not a near miss");
            Assert.Less(high, 6f);
            Assert.Greater(car.Speed, 40f, "back up to speed, not stuck");
        }

        [UnityTest]
        public IEnumerator DodgingDriverSurvivesALap()
        {
            input.followRoad = true;
            input.lane = 5.625f;
            float[] lanes = { 1.875f, 5.625f, 9.375f };
            const int Laps = 4;
            var boost = car.GetComponent<BoostSystem>();
            float boosted = 0f;
            int driftHits = 0, drifts = 0;
            detector.HitTraffic += speed => { if (car.Drift.IsDrifting) driftHits++; };
            car.Drift.DriftStarted += () => drifts++;
            float start = Time.time, travelled = 0f, last = traffic.PlayerDistance, decide = 0f, stopped = 0f;
            while (travelled < track.Length * Laps && Time.time - start < 120f * Laps)
            {
                yield return null;
                // Nose against a pillar: a person would press reset.
                stopped = car.Speed < 2f ? stopped + Time.deltaTime : 0f;
                if (stopped > 2f) { respawner.Respawn(); stopped = 0f; }
                float step = Mathf.Repeat(traffic.PlayerDistance - last + track.Length / 2f, track.Length) - track.Length / 2f;
                travelled += step;
                input.boost = boost.IsBoosting || boost.Amount > 50f;
                if (boost.IsBoosting) boosted += Time.deltaTime;
                last = traffic.PlayerDistance;
                if ((decide -= Time.deltaTime) > 0f) continue;
                decide = 0.15f;
                float best = -1f, pick = input.lane;
                foreach (float lane in lanes)
                {
                    float room = 200f;
                    foreach (TrafficVehicle v in traffic.Active)
                    {
                        float gap = traffic.Ahead(v.Distance);
                        if (Mathf.Abs(v.Offset - lane) < 2.4f && gap > -8f) room = Mathf.Min(room, Mathf.Max(0f, gap));
                    }
                    // Don't cut across a car to get there.
                    float from = traffic.PlayerOffset;
                    if (Mathf.Abs(lane - from) > 1.2f)
                        foreach (TrafficVehicle v in traffic.Active)
                        {
                            float gap = traffic.Ahead(v.Distance);
                            bool between = v.Offset > Mathf.Min(lane, from) - 2.2f && v.Offset < Mathf.Max(lane, from) + 2.2f && Mathf.Abs(v.Offset - from) > 1.5f;
                            if (between && gap > -8f && gap < 32f) room = 0f;
                        }
                    if (Mathf.Abs(lane - input.lane) < 0.1f) room += 25f;
                    room -= Mathf.Abs(lane - traffic.PlayerOffset) * 3f;
                    if (room > best) { best = room; pick = lane; }
                }
                input.lane = pick;
                input.trapped = false;
                foreach (TrafficVehicle v in traffic.Active)
                {
                    float gap = traffic.Ahead(v.Distance), closing = car.Speed - v.Speed * v.Direction;
                    if (Mathf.Abs(v.Offset - traffic.PlayerOffset) < 2.4f && gap > 0f && gap < closing * 0.8f && Mathf.Abs(pick - v.Offset) < 2.4f) input.trapped = true;
                }
            }
            float time = Time.time - start;
            Report($"dodging {Laps} laps: {drifts} drifts, {driftHits} hits while drifting, {time / Laps:F1} s a lap, average {travelled / time * 3.6f:F0} km/h, boosting {boosted / time * 100f:F0}% of the time, near misses {detector.Total}, traffic hits {hits}, respawns {respawner.RespawnCount}; ended at {traffic.PlayerDistance:F0} m, offset {traffic.PlayerOffset:F1}, speed {car.Speed:F1}, height {car.transform.position.y:F1}, up {car.transform.up}, wheels {car.Suspension.GroundedWheels}, trapped {input.trapped}, lane {input.lane}");
            Assert.GreaterOrEqual(travelled, track.Length * Laps);
            Assert.LessOrEqual(hits, 12 * Laps);
            Assert.LessOrEqual(respawner.RespawnCount, Laps, "resets");
        }

        [UnityTest]
        public IEnumerator WallsAndTrafficThrowSparks()
        {
            var sparks = car.GetComponent<ImpactSparks>();
            yield return Put(150f, 9f, 60f);
            Assert.AreEqual(0, sparks.Emitted, "no sparks from the road");
            car.Body.linearVelocity = Quaternion.Euler(0f, 20f, 0f) * car.Body.linearVelocity;
            car.Body.rotation = Quaternion.Euler(0f, 20f, 0f) * car.Body.rotation;
            input.steer = 1f;
            input.throttle = 1f;
            yield return Run(1f);
            int first = sparks.Emitted;
            yield return Run(1f);
            Report($"sparks: {first} in the first second, {sparks.Emitted - first} while scraping");
            Assert.Greater(first, 30);
            Assert.Greater(sparks.Emitted, first + 20);
        }

        [UnityTest]
        public IEnumerator TrafficScreenshots()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("needs graphics");
            Directory.CreateDirectory("TestOutput");
            input.throttle = 1f;
            track.Sample(150f, 3.75f, out Vector3 p, out Quaternion r);
            car.Teleport(p, r, 60f);
            input.followRoad = true;
            input.lane = 3.75f;
            yield return null; yield return null;
            traffic.Refill();
            float close = Time.time + 8f;
            bool Near(int way, float limit)
            {
                foreach (TrafficVehicle v in traffic.Active)
                    if (v.Direction == way && (way < 0 || Mathf.Abs(v.Offset - traffic.PlayerOffset) > 3f) && traffic.Ahead(v.Distance) > 8f && traffic.Ahead(v.Distance) < limit) return true;
                return false;
            }
            while (Time.time < close && !(Near(1, 28f) && Near(-1, 70f))) yield return null;
            yield return HandlingTests.Shot("4_traffic");

            int van = Prefab("Van");
            yield return Put(150f, -5.625f + 2.6f, 74f);
            input.lane = -5.625f + 2.6f;
            traffic.Place(van, 4, traffic.PlayerDistance + 60f);
            misses.Clear();
            float end = Time.time + 2f;
            while (misses.Count == 0 && Time.time < end) yield return null;
            yield return Run(0.12f);
            yield return HandlingTests.Shot("5_nearmiss");

            yield return Put(150f, 10.5f, 70f);
            input.followRoad = false;
            car.Body.linearVelocity = Quaternion.Euler(0f, 14f, 0f) * car.Body.linearVelocity;
            input.steer = 0.6f;
            int before = car.GetComponent<ImpactSparks>().Emitted;
            float wait = Time.time + 2f;
            while (car.GetComponent<ImpactSparks>().Emitted == before && Time.time < wait) yield return null;
            yield return Run(0.35f);
            yield return HandlingTests.Shot("6_sparks");
        }
    }
}
