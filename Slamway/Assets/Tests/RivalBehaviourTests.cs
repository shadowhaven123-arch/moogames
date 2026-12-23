using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    /// <summary>Counts what rivals get up to over whole races, so changes to their minds can be compared.</summary>
    public class RivalBehaviourTests
    {
        static readonly string[] Maps = { "MeridianCity", "SaltwindBay", "CinderHeights" };

        [TearDown]
        public void Restore()
        {
            Time.captureDeltaTime = 0f;
            SlowMotion.Reset();
        }

        /// <summary>
        /// The player is a steady driver who boosts whenever the bar allows, dodges traffic, and never starts a fight.
        /// So every takedown counted here is the rivals' own doing.
        /// </summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator RivalReport([ValueSource(nameof(Maps))] string scene, [Values(1, 2)] int seed)
        {
            GameChoice.RoadRage = false;
            Random.InitState(seed * 31);
            yield return SceneManager.LoadSceneAsync(scene);
            Time.captureDeltaTime = 1f / 50f;
            var race = Object.FindAnyObjectByType<RaceManager>();
            var takedowns = race.GetComponent<TakedownSystem>();
            var track = Object.FindAnyObjectByType<TrackPath>();
            CarController car = race.Player.Car;
            var boost = car.GetComponent<BoostSystem>();
            var pilot = car.GetComponents<RoadDriver>().First();
            foreach (Canvas c in Object.FindObjectsByType<Canvas>()) c.enabled = false;
            while (race.State == RaceState.Countdown) yield return null;
            var input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car; input.track = track; input.followRoad = true; input.throttle = 1f;
            car.Input = input;

            Racer[] rivals = race.Racers.Where(r => !r.IsPlayer).ToArray();
            RivalDriver[] minds = rivals.Select(r => r.GetComponent<RivalDriver>()).ToArray();
            var byRivals = new Dictionary<string, int>();
            void Add(string key) => byRivals[key] = byRivals.TryGetValue(key, out int n) ? n + 1 : 1;
            int downsOfPlayer = 0, downsOfRivals = 0, rivalSolo = 0, playerSolo = 0, hitsOnPlayer = 0, hitsOnRivals = 0;
            race.Wreck += (v, by, cause) =>
            {
                if (by && !by.IsPlayer) { Add(cause.ToString()); if (v.IsPlayer) downsOfPlayer++; else downsOfRivals++; }
                else if (!by) { if (v.IsPlayer) playerSolo++; else rivalSolo++; }
            };
            race.Slam += (a, b, s) => { if (a.IsPlayer) return; if (b.IsPlayer) hitsOnPlayer++; else hitsOnRivals++; };

            int n = race.Racers.Count, passes = 0, places = 0, place = 0, stuck = 0, resets = 0, onPlayer = 0, inDrift = 0, samples = 0;
            var ahead = new Dictionary<(int, int), bool>();
            var still = new float[n];
            var stuckAt = new List<string>();
            float boosting = 0f, oncoming = 0f, spread = 0f, lastAttack = race.LastAttackOnPlayer, near = 0f;
            const float Seconds = 120f;
            float end = Time.time + Seconds;
            while (Time.time < end && race.State == RaceState.Racing)
            {
                if (!takedowns.CarDrivesItself) { pilot.enabled = true; if (car.Input != input && !car.Wrecked) car.Input = input; }
                input.lane = pilot.Line;
                input.boost = boost.IsBoosting || boost.Amount > 40f;
                yield return null;
                samples++;
                if (race.LastAttackOnPlayer != lastAttack) { lastAttack = race.LastAttackOnPlayer; onPlayer++; if (car.Drift.IsDrifting) inDrift++; }
                for (int i = 0; i < n; i++)
                {
                    Racer r = race.Racers[i];
                    for (int k = i + 1; k < n; k++)
                    {
                        float gap = r.Progress - race.Racers[k].Progress;
                        if (Mathf.Abs(gap) < 2f) continue;
                        if (ahead.TryGetValue((i, k), out bool was) && was != gap > 0f) passes++;
                        ahead[(i, k)] = gap > 0f;
                    }
                    still[i] = !r.IsWrecked && r.Car.Speed < 4f ? still[i] + Time.deltaTime : 0f;
                    if (still[i] > (r.IsPlayer ? 2f : 2.3f))
                    {
                        still[i] = -1f;
                        if (r.IsPlayer) { resets++; r.GetComponent<TrackRespawner>().Respawn(); }
                        else { stuck++; stuckAt.Add($"{r.DriverName}@{r.Distance:F0}/{r.Offset:F1}"); }
                    }
                    if (r.IsPlayer || r.IsWrecked) continue;
                    if (r.Car.Boosting) boosting++;
                    if (r.Offset < -.8f) oncoming++;
                    if (Mathf.Abs(r.Progress - race.Player.Progress) < 60f) near++;
                }
                if (race.PlayerPosition != place) { if (place > 0) places++; place = race.PlayerPosition; }
                spread += race.Racers.Max(r => r.Progress) - race.Racers.Min(r => r.Progress);
            }
            float minutes = race.RaceTime / 60f;
            int attacks = minds.Sum(m => m.Attacks), downs = byRivals.Values.Sum();
            Debug.Log($"[Measure] RIVALS {scene} {seed}: per minute: attacks {attacks / minutes:F1} (on player {onPlayer / minutes:F1}, in a drift {inDrift}), hits on player {hitsOnPlayer / minutes:F1}, on each other {hitsOnRivals / minutes:F1}, passes {passes / minutes:F1}, player place changes {places / minutes:F1} | " +
                $"takedowns by rivals {downs} (player {downsOfPlayer}, each other {downsOfRivals}): {string.Join(", ", byRivals.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value))} | own mistakes: rivals {rivalSolo}, player {playerSolo} | " +
                $"boosting {100f * boosting / samples / rivals.Length:F0}%, oncoming {100f * oncoming / samples / rivals.Length:F0}%, near player {near / samples:F1}, pack {spread / samples:F0} m, place {race.PlayerPosition} | stuck {stuck} [{string.Join(" ", stuckAt)}], player resets {resets}, {minutes * 60f:F0} s");
            string Sum(System.Func<RivalDriver, int[]> of) => string.Join("/", Enumerable.Range(0, 4).Select(i => minds.Sum(m => of(m)[i])));
            Debug.Log($"[Measure] MOVES {scene} {seed}: side/shunt/squeeze/brake struck {Sum(m => m.Strikes)}, landed {Sum(m => m.Landed)}; gave up gone/nerve/far/place {Sum(m => m.GaveUp)}; pincers {minds.Sum(m => m.Pincers)}, slips {minds.Sum(m => m.Slips)} | " +
                string.Join(", ", rivals.Select((r, i) => $"{minds[i].StyleName}: {minds[i].Attacks} attacks {string.Join("/", minds[i].Strikes)} downs {r.Takedowns}")));
            Assert.LessOrEqual(stuck, 6, "rivals getting stuck");
        }
    }
}
