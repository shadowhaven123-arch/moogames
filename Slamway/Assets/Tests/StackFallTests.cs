using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    /// <summary>The chimney in Meridian City: what sets it off, who it hits, and the road afterwards.</summary>
    public class StackFallTests
    {
        const int Wall = 1 << 7, Detour = 3;

        RaceManager race;
        TrackPath track;
        TrafficManager traffic;
        StackFall stack;
        StackCrusher crusher;
        CarController car;
        BoostSystem boost;
        ScriptedInput input;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Random.InitState(7);
            yield return SceneManager.LoadSceneAsync("MeridianCity");
            Time.captureDeltaTime = 1f / 50f;
            Find();
        }

        void Find()
        {
            race = Object.FindAnyObjectByType<RaceManager>();
            track = Object.FindAnyObjectByType<TrackPath>();
            traffic = Object.FindAnyObjectByType<TrafficManager>();
            stack = Object.FindAnyObjectByType<StackFall>();
            crusher = stack.GetComponent<StackCrusher>();
            car = race.Player.Car;
            boost = car.GetComponent<BoostSystem>();
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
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

        void Put(Racer who, float distance, float offset, float speed)
        {
            track.Sample(distance, offset, out Vector3 p, out Quaternion r);
            who.Car.Teleport(p + Vector3.up * .05f, r, speed);
        }

        /// <summary>Only the player and the chimney.</summary>
        IEnumerator Alone()
        {
            race.StandingStart();
            yield return Run(3.4f);
            foreach (Racer r in race.Racers) if (!r.IsPlayer) r.gameObject.SetActive(false);
            traffic.Clear();
            traffic.enabled = false;
        }

        /// <summary>Drives at the zone, boosting or not, until it has fallen or the player is well past.</summary>
        IEnumerator Approach(float from, float speed, bool boosting)
        {
            boost.SetAmount(boost.Capacity);
            input.followRoad = true;
            input.lane = 5.6f;
            input.boost = boosting;
            Put(race.Player, from, 5.6f, speed);
            float began = Time.time;
            while (!stack.Fallen && Time.time - began < 9f) yield return null;
        }

        /// <summary>Lap distances of the first and last wall across the detour's road, or -1.</summary>
        Vector2 Shut(int route)
        {
            var hits = new Vector2(-1f, -1f);
            for (float at = track.From(Detour) + 2f; at < track.To(Detour) - 5f; at += 3f)
            {
                track.Sample(at, 4f, route, out Vector3 a, out _);
                track.Sample(at + 3f, 4f, route, out Vector3 b, out _);
                if (!Physics.Linecast(a + Vector3.up, b + Vector3.up, Wall)) continue;
                if (hits.x < 0f) hits.x = at;
                hits.y = at;
            }
            return hits;
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator NothingFallsWithoutBoost()
        {
            yield return Alone();
            Vector2 shut = Shut(Detour);
            Report($"detour shut at {shut.x:F0} and {shut.y:F0}");
            Assert.Greater(shut.x, 0f, "way in is shut");
            Assert.Greater(shut.y, 2400f, "way out is shut");
            yield return Approach(1650f, 60f, false);
            Assert.IsFalse(stack.Falling || stack.Fallen || stack.Opened);
            Assert.IsTrue(track.Branches[Detour - 1].closed);
            Assert.AreEqual(0, car.GetComponent<TrackRespawner>().RespawnCount);
            Assert.IsFalse(stack.Armed, "warning is over once past it");
        }

        /// <summary>For looking at: the approach, the fall, the rubble and the new road.</summary>
        [UnityTest, Explicit, Timeout(400000)]
        public IEnumerator Pictures([Values(false, true)] bool night)
        {
            if (night) { GameChoice.Night = true; yield return SceneManager.LoadSceneAsync("MeridianCity"); GameChoice.Night = false; Find(); }
            yield return Alone();
            boost.SetAmount(boost.Capacity);
            input.followRoad = input.boost = true;
            input.lane = 5.6f;
            Put(race.Player, 1690f, 5.6f, 70f);
            string name = "part3/stack_" + (night ? "night" : "day");
            float next = Time.time + .5f, began = Time.time;
            for (int n = 0; !stack.Fallen && Time.time - began < 9f; )
            {
                yield return null;
                if (Time.time < next) continue;
                next = Time.time + .7f;
                yield return HandlingTests.Shot(name + n++);
            }
            input.boost = false;
            Put(race.Player, 1880f, 3f, 50f);
            yield return Run(.6f);
            yield return HandlingTests.Shot(name + "_rubble");
            int k = 0;
            foreach (float at in new[] { 1960f, 2110f, 2260f, 2450f })
            {
                Put(race.Player, at, 4f, 60f);
                yield return Run(.8f);
                yield return HandlingTests.Shot(name + "_detour" + k++);
            }
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator BoostBringsItDownAndMovesTheRoad()
        {
            yield return Alone();
            yield return Approach(1690f, 75f, true);
            Assert.IsTrue(stack.Fallen);
            Assert.IsFalse(race.Player.IsWrecked);
            Assert.IsTrue(stack.Opened);
            Report($"fell in {stack.Seconds:F2} s, player at {race.Player.Distance:F0}");
            float began = Time.time;
            while (!stack.Settled && Time.time - began < 30f) yield return null;
            Report($"old road shut {Time.time - began:F1} s later, player at {race.Player.Distance:F0}");
            Assert.IsTrue(stack.Settled);
            Assert.AreEqual(new Vector2(-1f, -1f), Shut(0), "detour is clear");
            // The old road is blocked right across, by the rubble and by both road blocks.
            for (float x = -10f; x <= 10f; x += 1f)
            {
                bool Crossed(float from, float to, bool block)
                {
                    for (float at = from; at < to; at += 3f)
                    {
                        track.Sample(at, x, Detour, out Vector3 a, out _);
                        track.Sample(at + 3f, x, Detour, out Vector3 b, out _);
                        if (Physics.RaycastAll(a + Vector3.up, b - a, (b - a).magnitude, Wall).Any(h => !block || h.collider.GetComponentInParent<RoadBlocker>())) return true;
                    }
                    return false;
                }
                Assert.IsTrue(Crossed(1965f, 2060f, false), $"rubble at {x}");
                Assert.IsTrue(Crossed(1885f, 2010f, true), $"way in at {x}");
                Assert.IsTrue(Crossed(2500f, 2640f, true), $"way out at {x}");
            }
            Assert.AreEqual(0, car.GetComponent<TrackRespawner>().RespawnCount);
            // And the player can lap it. Keep watch for jolts upwards: nothing here may be a ramp.
            input.boost = false;
            Put(race.Player, 1800f, 5.6f, 60f);
            float high = 0f;
            began = Time.time;
            while (track.Gap(race.Player.Distance, 2700f) > 0f && Time.time - began < 40f)
            {
                yield return null;
                track.Sample(race.Player.Distance, 0f, race.Player.Route, out Vector3 road, out _);
                high = Mathf.Max(high, car.transform.position.y - road.y);
                if (track.Gap(1905f, race.Player.Distance) > 0f && track.Gap(race.Player.Distance, 2600f) > 0f) Assert.AreEqual(0, race.Player.Route, $"on the new road at {race.Player.Distance:F0}");
            }
            Report($"through the detour in {Time.time - began:F1} s, highest {high:F2} m");
            Assert.LessOrEqual(track.Gap(race.Player.Distance, 2700f), 0f);
            Assert.Less(high, 1f);
            Assert.AreEqual(0, car.GetComponent<TrackRespawner>().RespawnCount);
        }

        /// <summary>Whoever sets it off and keeps going is never wrecked by it.</summary>
        [UnityTest, Timeout(900000)]
        public IEnumerator NeverLandsOnAPlayerWhoKeepsGoing([Values(60f, 80f, 95f)] float speed, [Values(1712f, 1780f, 1845f)] float from)
        {
            yield return Alone();
            WreckCause? cause = null;
            race.GetComponent<CrashSystem>().Crashed += c => cause ??= c;
            yield return Approach(from, speed, true);
            Assert.IsTrue(stack.Fallen);
            float at = race.Player.Distance;
            yield return Run(2.5f);
            Report($"{speed} m/s from {from}: fell in {stack.Seconds:F2} s with the player at {at:F0}, now {race.Player.Distance:F0} on route {race.Player.Route}, crash {cause}");
            Assert.IsNull(cause);
            // And the way out of the old road stays open until they are through it.
            for (float left = 12f; race.Player.Route != 0 && left > 0f; left -= .5f) yield return Run(.5f);
            Report($"off the old road at {race.Player.Distance:F0}, crash {cause}");
            Assert.AreEqual(0, race.Player.Route);
            Assert.IsNull(cause);
            Assert.AreEqual(0, car.GetComponent<TrackRespawner>().RespawnCount);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator CrushesWhoeverIsUnderneath()
        {
            yield return Alone();
            Racer victim = race.Racers.First(r => !r.IsPlayer);
            victim.gameObject.SetActive(true);
            victim.GetComponent<RivalDriver>().enabled = false;
            Racer by = null;
            WreckCause? cause = null;
            victim.Wrecked += (who, credit, how) => { by = credit; cause = how; };
            traffic.enabled = true;
            TrafficVehicle van = null;
            int before = race.Player.Takedowns;
            boost.SetAmount(boost.Capacity);
            input.followRoad = input.boost = true;
            input.lane = 5.6f;
            Put(race.Player, 1690f, 5.6f, 85f);
            float began = Time.time;
            while (!stack.Fallen && Time.time - began < 9f)
            {
                if (!victim.IsWrecked) Put(victim, 2014f, -4f, 5f);
                if (stack.Falling)
                {
                    van ??= traffic.Place(0, 3, 2010f);
                    if (!van.Wrecked) van.Distance = 2010f;
                }
                yield return null;
            }
            Assert.IsTrue(stack.Fallen);
            Report($"crushed {crusher.Rivals} rivals and {crusher.Vehicles} vehicles, credit {(by ? by.DriverName : "nobody")}, cause {cause}");
            Assert.AreEqual(WreckCause.Rubble, cause);
            Assert.AreEqual(race.Player, by);
            Assert.Greater(race.Player.Takedowns, before);
            Assert.GreaterOrEqual(crusher.Vehicles, 1);
            Assert.IsFalse(race.Player.IsWrecked);
        }

        [UnityTest, Timeout(900000)]
        public IEnumerator EveryoneDrivesTheNewRoad([Values(false, true)] bool rage)
        {
            GameChoice.RoadRage = rage;
            yield return SceneManager.LoadSceneAsync("MeridianCity");
            GameChoice.RoadRage = false;
            Find();
            race.StandingStart();
            yield return Run(3.4f);
            race.Player.CanWreck = false;
            yield return Approach(1690f, 80f, true);
            Assert.IsTrue(stack.Fallen);
            input.boost = false;
            float began = Time.time;
            while (!stack.Settled && Time.time - began < 40f) yield return null;
            Assert.IsTrue(stack.Settled);
            Racer[] rivals = race.Racers.Where(r => !r.IsPlayer).ToArray();
            int stuck = rivals.Sum(r => r.TimesStuck), respawns = car.GetComponent<TrackRespawner>().RespawnCount, traffics = 0;
            var through = new HashSet<Racer>();
            float progress = race.Player.Progress;
            began = Time.time;
            while (race.Player.Progress - progress < track.Length + 300f && Time.time - began < 170f)
            {
                yield return null;
                foreach (Racer r in rivals)
                {
                    if (r.IsWrecked) continue;
                    Assert.AreNotEqual(Detour, r.Route, r.DriverName + " is on the old road");
                    if (track.Gap(2250f, r.Distance) is > 0f and < 60f) through.Add(r);
                }
                foreach (TrafficVehicle v in traffic.Active) if (!v.Wrecked && v.Route == 0 && track.Gap(2250f, v.Distance) is > 0f and < 60f) traffics++;
            }
            Report($"rage {rage}: {through.Count} of {rivals.Length} rivals through the detour, traffic seen there {traffics} times, {rivals.Sum(r => r.TimesStuck) - stuck} stuck, lap in {Time.time - began:F0} s");
            Assert.GreaterOrEqual(race.Player.Progress - progress, track.Length);
            Assert.AreEqual(respawns, car.GetComponent<TrackRespawner>().RespawnCount);
            Assert.AreEqual(stuck, rivals.Sum(r => r.TimesStuck));
            Assert.Greater(through.Count, rage ? 0 : rivals.Length - 2);
            Assert.Greater(traffics, 0);
        }

        [UnityTest, Timeout(400000)]
        public IEnumerator ANewRacePutsItBack()
        {
            yield return Alone();
            yield return Approach(1690f, 80f, true);
            Assert.IsTrue(stack.Fallen);
            yield return SceneManager.LoadSceneAsync(SceneManager.GetActiveScene().name);
            Find();
            yield return null;
            Assert.IsFalse(stack.Falling || stack.Fallen || stack.Opened);
            Assert.IsTrue(track.Branches[Detour - 1].closed && track.Branches[Detour - 1].hidden);
            Assert.IsTrue(stack.transform.Find("StackStanding").gameObject.activeSelf);
            Assert.Greater(Shut(Detour).x, 0f);
        }
    }
}
