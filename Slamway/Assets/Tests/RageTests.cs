using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Slamway.Tests
{
    /// <summary>Road Rage: no laps, five crashes, count the takedowns.</summary>
    public class RageTests
    {
        const string Map = "MeridianCity";
        int best;

        [SetUp] public void Remember() { best = GameChoice.BestRage(Map); GameChoice.SaveRage(Map, 0); }

        [TearDown]
        public void Restore()
        {
            GameChoice.SaveRage(Map, best);
            GameChoice.RoadRage = GameChoice.Night = false;
            Time.captureDeltaTime = 0f;
            SlowMotion.Reset();
        }

        static bool Drawing => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static string Words(string name) => GameObject.Find("HUD").GetComponentsInChildren<Text>(true).First(t => t.name == name).text;

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        /// <summary>An aggressive driver plays until the crashes run out. If it is too good, the rest are forced.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator PlaysUntilFiveCrashes([Values(4, 5, 6)] int seed)
        {
            Random.InitState(seed);
            GameChoice.RoadRage = true;
            yield return SceneManager.LoadSceneAsync(Map);
            Time.captureDeltaTime = 1f / 50f;
            var race = Object.FindAnyObjectByType<RaceManager>();
            var takedowns = race.GetComponent<TakedownSystem>();
            var crashes = race.GetComponent<CrashSystem>();
            var track = Object.FindAnyObjectByType<TrackPath>();
            CarController car = race.Player.Car;
            var boost = car.GetComponent<BoostSystem>();
            var pilot = car.GetComponents<RoadDriver>().First();
            int finished = 0, laps = 0, natural = 0, slams = 0, attacked = 0;
            var why = new System.Collections.Generic.List<string>();
            race.Wreck += (v, by, cause) => { if (v.IsPlayer) why.Add($"{cause}{(by ? " by rival" : "")} at {race.RaceTime:F0} s"); };
            race.Finished += p => finished++;
            race.LapStarted += n => laps++;
            race.Slam += (a, b, s) => { if (a.IsPlayer) slams++; if (b.IsPlayer) attacked++; };
            while (race.State == RaceState.Countdown) yield return null;
            var input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car; input.track = track; input.followRoad = true; input.throttle = 1f;
            car.Input = input;
            float start = Time.time, close = 0f, limit = track.Length * 3.2f;
            int samples = 0;
            bool shot = false;
            float stuck = 0f;
            int resets = 0;
            while (finished == 0 && race.Player.Progress < limit && Time.time - start < 280f)
            {
                if (!takedowns.CarDrivesItself) { pilot.enabled = true; if (car.Input != input && !car.Wrecked) car.Input = input; }
                Racer near = race.Racers.FirstOrDefault(r => !r.IsPlayer && !r.IsWrecked && Mathf.Abs(race.Player.GapTo(r)) < 5f && Mathf.Abs(r.Offset - race.Player.Offset) < 5f);
                input.lane = near ? Mathf.Clamp(near.Offset + Mathf.Sign(near.Offset - race.Player.Offset) * 4f, -11f, 11f) : pilot.Line;
                input.boost = boost.IsBoosting || boost.Amount > 35f;
                yield return null;
                samples++;
                // Wedged for two seconds: press reset, as anyone would.
                stuck = !car.Wrecked && car.Speed < 3f ? stuck + Time.deltaTime : 0f;
                if (stuck > 2f)
                {
                    stuck = 0f;
                    resets++;
                    Debug.Log($"[Measure] rage stuck: at {race.Player.Distance:F0} m, offset {race.Player.Offset:F1}, facing {Vector3.SignedAngle(track.transform.forward, car.transform.forward, Vector3.up):F0}, up {car.transform.up.y:F2}, wheel {(car.Input ? car.Input.GetType().Name : "none")} throttle {car.Input?.Throttle:F1} brake {car.Input?.Brake:F1}, locked {car.Locked}, self-driving {takedowns.CarDrivesItself}, near {string.Join(" ", Physics.OverlapSphere(car.transform.position, 3f).Select(c => c.name).Distinct())}");
                    race.Player.GetComponent<TrackRespawner>().Respawn();
                }
                close += race.Racers.Count(r => !r.IsPlayer && Mathf.Abs(r.Progress - race.Player.Progress) < 60f);
                natural = race.Crashes;
                if (!shot && takedowns.Takedowns > 1 && race.Crashes > 0 && !takedowns.InShot && !crashes.Crashing) { shot = true; if (Drawing) yield return HandlingTests.Shot("rage_drive"); }
            }
            Debug.Log($"[Measure] road rage: {race.RaceTime:F0} s, {race.Player.Progress / track.Length:F1} laps, takedowns {takedowns.Takedowns}, crashes {natural}, slams {slams}, hit by rivals {attacked}, rivals within 60 m {close / samples:F1}, over {finished > 0}, resets {resets}, crashed: {string.Join(", ", why)}");
            Assert.LessOrEqual(resets, 3, "getting stuck");
            Assert.AreEqual(0, laps, "no laps here");
            Assert.IsFalse(Object.FindAnyObjectByType<FloatingSign>() && Object.FindAnyObjectByType<FloatingSign>().Shown, "no finish sign");
            Assert.Greater(takedowns.Takedowns, 2);
            while (race.Crashes < race.CrashLimit)
            {
                Assert.AreEqual(RaceState.Racing, race.State, race.Crashes + " crashes is not the end");
                while (crashes.Crashing || takedowns.CarDrivesItself || race.Player.IsGhost) yield return null;
                yield return Run(2.7f);
                int before = race.Crashes;
                race.Player.Wreck(null, WreckCause.Wall);
                if (race.Crashes == before) continue;
                yield return Run(.3f);
                Assert.AreEqual("CRASHES " + race.Crashes + "/5", Words("Takedowns"));
            }
            Assert.IsTrue(finished > 0 || race.State == RaceState.Racing, "the last wreck plays out first");
            if (Drawing && crashes.Crashing) yield return HandlingTests.Shot("rage_last");
            while (crashes.Crashing) yield return null;
            yield return Run(1f);
            Assert.AreEqual(1, finished);
            Assert.AreEqual(5, race.Crashes);
            Assert.AreEqual(takedowns.Takedowns, GameChoice.BestRage(Map), "record kept");
            StringAssert.Contains("NEW BEST", Words("ResultsText"));
            Debug.Log("[Measure] rage results: " + Words("ResultsText").Replace("\n", " / "));
            if (Drawing) yield return HandlingTests.Shot("rage_results");
        }

        [UnityTest]
        public IEnumerator MenuPicksTheMode()
        {
            GameChoice.Map = 0;
            GameChoice.SaveRage(Map, 12);
            yield return SceneManager.LoadSceneAsync(GameChoice.MenuScene);
            yield return new WaitForSecondsRealtime(.5f);
            var menu = Object.FindAnyObjectByType<MainMenu>();
            if (Drawing) yield return HandlingTests.Shot("rage_menu_race");
            menu.ToggleMode();
            yield return new WaitForSecondsRealtime(.5f);
            if (Drawing) yield return HandlingTests.Shot("rage_menu");
            menu.Go();
            float end = Time.realtimeSinceStartup + 30f;
            while (SceneManager.GetActiveScene().name != Map && Time.realtimeSinceStartup < end) yield return null;
            yield return null;
            var race = Object.FindAnyObjectByType<RaceManager>();
            Assert.IsTrue(race.RoadRage);
            Assert.AreEqual(12, race.GetComponent<TakedownSystem>().Best);
        }
    }
}
