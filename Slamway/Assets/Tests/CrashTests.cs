using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    public class CrashTests
    {
        RaceManager race;
        CrashSystem crashes;
        TakedownSystem takedowns;
        TrackPath track;
        TrafficManager traffic;
        CarController car;
        CarWreck wreck;
        BoostSystem boost;
        ScriptedInput input;
        Racer rival;
        WreckCause? cause;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Random.InitState(3);
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            Time.captureDeltaTime = 1f / 50f;
            race = Object.FindAnyObjectByType<RaceManager>();
            crashes = race.GetComponent<CrashSystem>();
            takedowns = race.GetComponent<TakedownSystem>();
            track = Object.FindAnyObjectByType<TrackPath>();
            traffic = Object.FindAnyObjectByType<TrafficManager>();
            car = race.Player.Car;
            wreck = car.GetComponent<CarWreck>();
            boost = car.GetComponent<BoostSystem>();
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            cause = null;
            crashes.Crashed += c => cause = c;
            race.StandingStart();
            yield return Run(3.3f);
            rival = race.Racers.First(r => !r.IsPlayer);
            foreach (Racer r in race.Racers) if (!r.IsPlayer) r.gameObject.SetActive(false);
            traffic.Clear();
            traffic.enabled = false;
            input.throttle = 1f;
        }

        [TearDown]
        public void Restore()
        {
            Time.captureDeltaTime = 0f;
            SlowMotion.Reset();
        }

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        static void Report(string text) => Debug.Log("[Measure] " + text);

        void Put(Racer who, float distance, float offset, float speed, float yaw = 0f)
        {
            track.Sample(distance, offset, out Vector3 p, out Quaternion r);
            who.Car.Teleport(p + Vector3.up * 0.02f, r * Quaternion.Euler(0f, yaw, 0f), speed);
        }

        /// <summary>Parked on the road with nothing still protecting the car.</summary>
        IEnumerator Ready()
        {
            while (crashes.Crashing) yield return null;
            input.throttle = 0f;
            Put(race.Player, 200f, 4f, 0f);
            yield return Run(2.7f);
            while (race.Player.IsGhost) yield return null;
            input.throttle = 1f;
            cause = null;
        }

        IEnumerator Crash(string name, WreckCause wanted)
        {
            float limit = Time.time + 2.5f;
            while (cause == null && Time.time < limit) yield return null;
            Assert.AreEqual(wanted, cause, name);
            Assert.IsTrue(wreck.Broken);
            float before = boost.Amount, before01 = race.Player.Progress;
            int frames = 0, parts = 0;
            float high = 0f;
            while (crashes.Crashing)
            {
                yield return null;
                frames++;
                parts = Mathf.Max(parts, wreck.PartsOff);
                high = Mathf.Max(high, car.transform.position.y);
                Vector3 view = Camera.main.WorldToViewportPoint(car.transform.position);
                if (frames > 3 && crashes.Crashing) Assert.IsTrue(view.z > 0f && view.x > .05f && view.x < .95f && view.y > 0f && view.y < .98f, name + ": wreck in shot " + view);
            }
            track.Project(car.transform.position, out float offset);
            Report($"crash {name}: back in {crashes.LastCrashSeconds:F2} real s at {car.Speed * 3.6f:F0} km/h, parts off {parts}, travelled {race.Player.Progress - before01:F0} m, boost {before:F0} -> {boost.Amount:F0}, offset {offset:F1}");
            Assert.Less(crashes.LastCrashSeconds, 3f);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual(.01f, Time.fixedDeltaTime, 1e-5f);
            Assert.Less(car.Speed, 2f, "comes back at a standstill");
            Assert.GreaterOrEqual(parts, 3);
            Assert.IsFalse(wreck.Broken);
            Assert.AreEqual(0, wreck.PartsOff);
            Assert.Less(Mathf.Abs(offset), 10f);
            yield return Run(3f);
            Assert.Greater(car.Speed, 35f, "drives on");
        }

        [UnityTest]
        public IEnumerator EveryCrashComesBackFast()
        {
            Put(race.Player, 612f, 0f, 70f);
            yield return Crash("pillar", WreckCause.Pillar);
            yield return Ready();
            Put(race.Player, 1425f, 6f, 70f, 14f);
            yield return Crash("ledge", WreckCause.Ledge);
            yield return Ready();
            Put(race.Player, 200f, 2f, 72f, 42f);
            yield return Crash("wall", WreckCause.Wall);
            yield return Ready();
            Put(race.Player, 200f, -5.6f, 70f);
            yield return new WaitForFixedUpdate();
            traffic.enabled = true;
            yield return new WaitForFixedUpdate();
            traffic.Clear();
            traffic.Place(2, 4, race.Player.Distance + 90f);
            yield return Crash("head-on", WreckCause.Traffic);
        }

        [UnityTest]
        public IEnumerator SmallHitsNeverWreck()
        {
            foreach (float yaw in new[] { 8f, 20f, 32f })
            {
                Put(race.Player, 200f, 6f, 72f, yaw);
                yield return Run(1.2f);
                Assert.IsNull(cause, "wall at " + yaw);
            }
        }

        /// <summary>Rubs, nudges and clipped corners only cost speed. Square hits at speed still wreck.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator TrafficForgivesLightContact()
        {
            int touches = 0;
            car.GetComponent<ImpactSparks>().Struck += (into, at, racer) => touches++;
            // Name, the player's distance to one side, speed over the vehicle's (or own speed), with traffic or against, drifting, wreck expected.
            foreach (var (name, side, speed, against, drift, wrecks) in new[]
            {
                ("doors", 2.6f, 0f, false, false, false),
                ("nudge", 0f, 12f, false, false, false),
                ("bump", 0f, 24f, false, false, false),
                ("clip at full speed", 1.6f, 43f, false, false, false),
                ("oncoming mirror", 1.75f, 43f, true, false, false),
                ("caught in a drift", .4f, 30f, false, true, false),
                ("rammed at full speed", 0f, 43f, false, false, true),
                ("half a car at full speed", .9f, 43f, false, false, true),
                ("head-on", 0f, 43f, true, false, true),
            })
            {
                yield return Ready();
                input.throttle = 0f;
                traffic.enabled = true;
                Put(race.Player, 200f, 5.6f, 60f);
                yield return new WaitForFixedUpdate();
                traffic.Clear();
                TrafficVehicle v = traffic.Place(2, against ? 4 : 1, race.Player.Distance + (name == "doors" ? 0f : against ? 60f : 14f));
                Put(race.Player, race.Player.Distance, v.Offset + (v.Offset > 0f ? side : -side), 27f + speed, name == "doors" ? -7f : 0f);
                touches = 0;
                input.throttle = .5f;
                if (drift) { input.steer = .3f; input.Tap(); }
                float limit = Time.time + 2.5f, slowest = 999f;
                while (cause == null && Time.time < limit) { yield return null; if (touches > 0) slowest = Mathf.Min(slowest, car.Speed); }
                Report($"traffic {name}: {(cause == null ? "drives on" : cause.ToString())}, touched {touches > 0}, from {27f + speed:F0} m/s down to {slowest:F0}");
                Assert.IsTrue(touches > 0 || cause != null, name + ": has to touch");
                Assert.AreEqual(wrecks ? WreckCause.Traffic : (WreckCause?)null, cause, name);
                input.steer = 0f;
                traffic.enabled = false;
                while (crashes.Crashing) yield return null;
                traffic.Clear();
            }
        }

        [UnityTest]
        public IEnumerator ResetStopsTheCar()
        {
            Put(race.Player, 200f, 4f, 70f, 10f);
            yield return new WaitForFixedUpdate();
            input.throttle = 0f;
            input.steer = 1f; input.Tap();
            yield return Run(.2f);
            car.GetComponent<TrackRespawner>().Respawn();
            Assert.AreEqual(0f, car.Speed);
            Assert.AreEqual(0f, car.Body.linearVelocity.magnitude, .01f);
            Assert.IsFalse(car.Drift.IsDrifting);
            input.steer = 0f;
            yield return Run(.5f);
            Assert.Less(car.Speed, 1f, "stays put until the throttle is pressed");
        }

        [UnityTest]
        public IEnumerator SteeredWreckTakesOutRival()
        {
            int hits = 0, tries = 0;
            // The tumble is never the same twice, so it takes a good few tries to know.
            for (int round = 0; round < 5; round++)
            foreach (float side in new[] { 6f, -6f, 9f, -9f })
            {
                yield return Ready();
                tries++;
                rival.gameObject.SetActive(true);
                while (rival.IsWrecked || rival.IsGhost) yield return null;
                rival.GetComponent<RivalDriver>().enabled = false;
                Put(race.Player, 230f, 0f, 70f);
                Put(rival, 222f, side, 62f);
                yield return new WaitForFixedUpdate();
                float bar = boost.Capacity;
                race.Player.Wreck(null, WreckCause.Wall);
                Assert.IsTrue(crashes.Crashing);
                int frames = 0;
                while (crashes.Crashing)
                {
                    float gap = rival.Offset - race.Player.Offset;
                    input.steer = crashes.CanSteer ? Mathf.Clamp(gap, -1f, 1f) : 0f;
                    if (++frames == 45 && tries == 1 && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) yield return HandlingTests.Shot("13_steering");
                    if (rival.IsWrecked && hits < tries && crashes.Revenge > 0) { hits++; break; }
                    yield return null;
                }
                if (crashes.Revenge > 0) { Assert.IsTrue(rival.IsWrecked); Assert.Greater(boost.Capacity, bar - 1f); Assert.IsFalse(takedowns.InShot); }
                Report($"steered wreck from {side} m: rival hit {crashes.Revenge > 0}");
                while (crashes.Crashing) yield return null;
                input.steer = 0f;
            }
            Report($"steered wrecks: {hits} of {tries} hit the rival");
            Assert.GreaterOrEqual(hits, tries * .6f);
        }

        [UnityTest]
        public IEnumerator Screenshots()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("needs graphics");
            Put(race.Player, 612f, .3f, 74f);
            while (!crashes.Crashing) yield return null;
            for (int i = 0; i < 14; i++) yield return null;
            yield return HandlingTests.Shot("12_impact");
            for (int i = 0; i < 40; i++) yield return null;
            yield return HandlingTests.Shot("14_tumble");
        }
    }
}
