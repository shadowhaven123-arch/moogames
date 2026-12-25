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
    public class RivalTests
    {
        RaceManager race;
        TakedownSystem takedowns;
        TrackPath track;
        TrafficManager traffic;
        CarController car;
        BoostSystem boost;
        ScriptedInput input;
        Racer victim;

        [UnitySetUp]
        public IEnumerator Load()
        {
            Random.InitState(5);
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            Time.captureDeltaTime = 1f / 50f;
            race = Object.FindAnyObjectByType<RaceManager>();
            takedowns = Object.FindAnyObjectByType<TakedownSystem>();
            track = Object.FindAnyObjectByType<TrackPath>();
            traffic = Object.FindAnyObjectByType<TrafficManager>();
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

        void Put(Racer who, float distance, float offset, float speed, float yaw = 0f)
        {
            track.Sample(distance, offset, out Vector3 p, out Quaternion r);
            who.Car.Teleport(p + Vector3.up * 0.02f, r * Quaternion.Euler(0f, yaw, 0f), speed);
        }

        /// <summary>Race running, no traffic, and only one rival, which drives straight on.</summary>
        IEnumerator Duel()
        {
            race.StandingStart();
            yield return Run(3.4f);
            traffic.Clear();
            traffic.enabled = false;
            victim = race.Racers.First(r => !r.IsPlayer);
            foreach (Racer r in race.Racers) if (!r.IsPlayer && r != victim) r.gameObject.SetActive(false);
            victim.GetComponent<RivalDriver>().enabled = false;
            input.throttle = 1f;
        }

        [UnityTest]
        public IEnumerator FinishSignWaitsForTheLastLap()
        {
            yield return Duel();
            race.Player.CanWreck = false;
            var sign = Object.FindAnyObjectByType<FloatingSign>();
            var seen = new List<string>();
            // Hop round the track a quarter at a time.
            for (float gone = 0f; gone < track.Length * race.Laps - 200f; gone += track.Length / 4f)
            {
                Put(race.Player, 90f + gone + 100f, 5.6f, 20f);
                yield return Run(.2f);
                Assert.AreEqual(race.PlayerLap == race.Laps, sign.Shown, $"lap {race.PlayerLap}, {race.Player.Progress:F0} m");
                seen.Add(race.PlayerLap + (sign.Shown ? "yes" : "no"));
            }
            Report("finish sign by lap: " + string.Join(" ", seen));
            Assert.AreEqual(race.Laps, race.PlayerLap);
            Assert.Greater(sign.GetComponentsInChildren<Renderer>().Length, 0);
        }

        /// <summary>Each kind of hit has its own layers, and harder means both louder and more of them.</summary>
        [UnityTest]
        public IEnumerator HitsAreLayeredBySpeed()
        {
            yield return Duel();
            var impacts = race.GetComponent<ImpactSounds>();
            var pool = race.GetComponent<SoundPool>();
            float power = 0f;
            var layers = new HashSet<string>();
            pool.Played += (clip, loud) => { power += loud * loud; layers.Add(clip.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9')); };
            var seen = new Dictionary<string, string>();
            foreach (ImpactKind kind in new[] { ImpactKind.Slam, ImpactKind.Wall, ImpactKind.Traffic, ImpactKind.Landing })
            {
                float before = 0f;
                int count = 0;
                foreach (float speed in new[] { 3f, 12f, 30f })
                {
                    power = 0f; layers.Clear();
                    impacts.Play(kind, speed, race.Player.transform.position, 1f);
                    Report($"{kind} at {speed * 2.237f:F0} mph: level {10f * Mathf.Log10(power):F0} dB, {string.Join(" ", layers)}");
                    Assert.Greater(power, before * 1.6f, $"{kind} grows with speed");
                    Assert.GreaterOrEqual(layers.Count, count);
                    before = power; count = layers.Count;
                }
                seen[kind.ToString()] = string.Join(" ", layers);
            }
            Assert.IsFalse(seen["Slam"].Contains("Glass") || seen["Wall"].Contains("Glass"));
            Assert.IsTrue(seen["Traffic"].Contains("Glass"));
            power = 0f; layers.Clear();
            impacts.Play(ImpactKind.Wreck, 40f, race.Player.transform.position, 1f);
            Assert.AreEqual(6, layers.Count, "a wreck uses everything");
            float full = power;
            power = 0f;
            impacts.Play(ImpactKind.Wreck, 40f, race.Player.transform.position, 1f, true);
            Report($"wreck under the takedown sound: {10f * Mathf.Log10(power / full):F0} dB");
            Assert.Less(power, full * .25f);
        }

        /// <summary>The user's favourite. Full volume, no pitch, nothing in the way.</summary>
        [UnityTest]
        public IEnumerator TakedownSoundIsUntouched()
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                Assert.AreEqual("bc2143e84913b2ab569af4b1a7fae127d55326be8c4e0a619c0c850dd99ff220",
                    System.BitConverter.ToString(sha.ComputeHash(System.IO.File.ReadAllBytes("Assets/Audio/Takedown.wav"))).Replace("-", "").ToLower());
            yield return Duel();
            Put(race.Player, 220f, 5.6f, 60f); Put(victim, 220f, 9.4f, 60f);
            yield return Run(.1f);
            victim.Wreck(race.Player, WreckCause.Wall);
            AudioSource sting = race.GetComponents<AudioSource>().Single(s => s.clip && s.clip.name == "Takedown");
            Assert.AreEqual("Clean", sting.outputAudioMixerGroup.name);
            Assert.AreEqual(1f, sting.volume); Assert.AreEqual(1f, sting.pitch); Assert.AreEqual(0f, sting.panStereo);
        }

        [UnityTest]
        public IEnumerator CrashGoesDullAndSnapsBack()
        {
            yield return Duel();
            race.Player.CanWreck = true;
            var space = race.GetComponent<SpaceAudio>();
            var crashes = race.GetComponent<CrashSystem>();
            float dullest = SpaceAudio.Open, back = 0f, end = Time.realtimeSinceStartup + 20f;
            crashes.Returned += () => back = space.Cutoff;
            Put(race.Player, 220f, 5.6f, 60f);
            yield return Run(3f);
            Assert.AreEqual(SpaceAudio.Open, space.Cutoff);
            while (!race.Player.IsWrecked) { race.Player.Wreck(null, WreckCause.Traffic); yield return null; }
            Assert.AreEqual(SpaceAudio.Open, space.Cutoff, "the hit itself is heard in full");
            while (crashes.Crashing && Time.realtimeSinceStartup < end) { dullest = Mathf.Min(dullest, space.Cutoff); yield return null; }
            yield return null;
            Report($"crash muffles down to {dullest:F0} Hz, then straight back to {space.Cutoff:F0} Hz");
            Assert.Less(dullest, 1000f);
            Assert.AreEqual(SpaceAudio.Open, space.Cutoff);
        }

        [UnityTest]
        public IEnumerator EngineShiftsPopsAndOthersAreHeard()
        {
            race.StandingStart();
            yield return Run(3.4f);
            race.Player.CanWreck = false;
            var engine = race.Player.GetComponent<CarAudio>();
            var others = race.GetComponent<NearbyEngines>();
            input.throttle = 1f; input.followRoad = true;
            int most = 0, gears = 0;
            float low = 9f, high = 0f, revs = 0f, end = Time.time + 9f;
            while (Time.time < end)
            {
                most = Mathf.Max(most, others.Heard); gears = Mathf.Max(gears, engine.Gear);
                low = Mathf.Min(low, others.Falling); high = Mathf.Max(high, others.Rising); revs = Mathf.Max(revs, engine.Revs);
                AudioSource[] on = race.Player.GetComponentsInChildren<AudioSource>().Where(s => s.name.StartsWith("Sound EngineO") && s.volume > .02f).ToArray();
                Assert.LessOrEqual(on.Length, 4, "neighbouring loops only");
                yield return null;
            }
            // Lift off at speed with nobody about, or a takedown shot may take the wheel and keep the throttle down.
            foreach (Racer r in race.Racers) if (!r.IsPlayer) r.gameObject.SetActive(false);
            for (float wait = 8f; wait > 0f && (takedowns.CarDrivesItself || engine.Revs < .6f); wait -= Time.deltaTime) yield return null;
            input.throttle = 0f;
            yield return Run(1.5f);
            Report($"engine: {engine.Shifts} shifts to gear {gears + 1}, revs up to {revs:F2}, {engine.Pops} pops; others: {most} engines at once, pitch bends {low:F2} to {high:F2}");
            Assert.GreaterOrEqual(engine.Shifts, 3);
            Assert.GreaterOrEqual(engine.Pops, 2);
            Assert.GreaterOrEqual(most, 3);
            Assert.Less(low, .9f); Assert.Greater(high, 1.15f);
        }

        /// <summary>Records what comes out of the game, mixer and all, to TestOutput/mix.wav.</summary>
        [UnityTest]
        public IEnumerator RecordsTheMix()
        {
            yield return Duel();
            race.Player.CanWreck = false;
            float before = AudioListener.volume;
            AudioListener.volume = .5f;
            var heard = new List<float>();
            var marks = new List<string>();
            int channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            Assert.IsTrue(AudioRenderer.Start());
            try
            {
                IEnumerator Record(string name, float seconds)
                {
                    marks.Add($"{name} {heard.Count / channels}");
                    float gone = 0f;
                    while (gone < seconds)
                    {
                        yield return null;
                        gone += Time.captureDeltaTime;
                        using var chunk = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * channels, Unity.Collections.Allocator.Temp);
                        AudioRenderer.Render(chunk);
                        heard.AddRange(chunk);
                    }
                }
                input.followRoad = true; input.lane = 5.6f;
                Put(race.Player, 100f, 5.6f, 8f); victim.gameObject.SetActive(false);
                yield return Record("accelerate", 7f);
                input.throttle = 0f;
                yield return Record("lift", 1.5f);
                input.throttle = 1f;
                var impacts = race.GetComponent<ImpactSounds>();
                foreach (float speed in new[] { 2f, 5f, 12f })
                {
                    while (AudioLevels.EngineRoom < 1f) yield return null;
                    victim.transform.position = race.Player.transform.position + race.Player.transform.right * 2f;
                    race.ReportSlam(race.Player, victim, speed);
                    yield return Record("rival@" + speed, 1.2f);
                }
                foreach (ImpactKind kind in new[] { ImpactKind.Slam, ImpactKind.Wall, ImpactKind.Traffic })
                    foreach (float speed in new[] { 4f, 12f, 30f })
                    {
                        impacts.Play(kind, speed, race.Player.transform.position, .6f);
                        yield return Record(kind + "@" + speed, 1.5f);
                    }
                victim.gameObject.SetActive(true);
                yield return Record("before", .3f);
                for (int i = 0; i < 500 && !victim.IsWrecked; i++)
                {
                    Put(race.Player, 220f, 5.6f, 60f); Put(victim, 220f, 9.4f, 60f);
                    victim.Wreck(race.Player, WreckCause.Wall);
                    if (!victim.IsWrecked) yield return null;
                }
                AudioClip sting = race.GetComponents<AudioSource>().Single(s => s.clip && s.clip.name == "Takedown").clip;
                yield return Record("takedown", 4f);
                race.GetComponent<SoundPool>().PlayClean(sting, 1f);
                yield return Record("sting", 2f);
                yield return Run(3f);
                race.Player.CanWreck = true;
                Put(race.Player, 220f, 5.6f, 60f);
                while (AudioLevels.EngineRoom < 1f) yield return null; // that one runs on the real clock
                yield return Record("cruise", 3f);
                for (int i = 0; i < 200 && !race.Player.IsWrecked; i++) { race.Player.Wreck(null, WreckCause.Traffic); yield return null; }
                yield return Record("crash", 4f);
            }
            finally { AudioRenderer.Stop(); AudioListener.volume = before; }
            int rate = AudioSettings.outputSampleRate;
            using (var file = new BinaryWriter(File.Create("TestOutput/mix.wav")))
            {
                file.Write("RIFF".ToCharArray()); file.Write(36 + heard.Count * 2); file.Write("WAVEfmt ".ToCharArray()); file.Write(16); file.Write((short)1); file.Write((short)channels);
                file.Write(rate); file.Write(rate * channels * 2); file.Write((short)(channels * 2)); file.Write((short)16); file.Write("data".ToCharArray()); file.Write(heard.Count * 2);
                foreach (float v in heard) file.Write((short)(Mathf.Clamp(v, -1f, 1f) * 32767f));
            }
            File.WriteAllLines("TestOutput/mix.txt", marks);
            Report($"recorded {heard.Count / channels / (float)rate:F1} s of the game");
            Assert.Greater(heard.Max(), .05f, "there is sound");
        }

        [UnityTest]
        public IEnumerator EveryVehicleHasItsOwnEngine()
        {
            yield return Duel();
            var engines = race.GetComponent<NearbyEngines>();
            var rivals = race.Racers.Where(r => !r.IsPlayer).Select(r => engines.EngineOf(r)).ToList();
            CollectionAssert.AllItemsAreNotNull(rivals);
            CollectionAssert.AllItemsAreUnique(rivals);
            var traffic = Resources.FindObjectsOfTypeAll<TrafficVehicle>().GroupBy(t => t.name.Replace("(Clone)", "")).Select(g => g.First()).ToList();
            foreach (TrafficVehicle t in traffic) { Assert.IsNotNull(t.Engine, t.name); CollectionAssert.DoesNotContain(rivals, t.Engine); }
            Assert.AreEqual(5, traffic.Select(t => t.Engine).Distinct().Count(), "sedan, van, pickup, truck and bus");
            Assert.AreEqual(traffic.Count, traffic.Select(t => (t.Engine, t.EngineTone)).Distinct().Count(), "every paint job sounds different too");
        }

        /// <summary>Each slider moves only its own sounds. Measured on what comes out of the speakers.</summary>
        [UnityTest]
        public IEnumerator VolumeSlidersAreSeparate()
        {
            yield return Duel();
            float before = AudioListener.volume;
            var player = Object.FindAnyObjectByType<MusicPlayer>();
            var song = player.GetComponent<AudioSource>();
            player.enabled = false; // automated runs hold the music at nothing
            int channels = AudioSettings.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
            Assert.IsTrue(AudioRenderer.Start());
            try
            {
                float loud = 0f;
                IEnumerator Listen(float effects, float music)
                {
                    AudioListener.volume = effects;
                    song.volume = music;
                    song.time = 20f;
                    double sum = 0; int n = 0;
                    for (int i = 0; i < 60; i++)
                    {
                        yield return null;
                        using var chunk = new Unity.Collections.NativeArray<float>(AudioRenderer.GetSampleCountForCaptureFrame() * channels, Unity.Collections.Allocator.Temp);
                        AudioRenderer.Render(chunk);
                        if (i >= 10) foreach (float v in chunk) { sum += v * v; n++; }
                    }
                    loud = Mathf.Sqrt((float)(sum / n));
                }
                yield return Listen(0f, .5f); float musicOnly = loud;
                yield return Listen(0f, 0f); float nothing = loud;
                yield return Listen(.5f, 0f); float effectsOnly = loud;
                yield return Listen(.5f, .5f); float both = loud;
                Report($"music only {musicOnly:F4}, nothing {nothing:F5}, effects only {effectsOnly:F4}, both {both:F4}");
                Assert.Less(nothing, .0005f);
                Assert.Greater(musicOnly, .02f, "effects at zero leaves the music playing");
                Assert.Greater(effectsOnly, .005f, "music at zero leaves the effects playing");
                Assert.AreEqual(Mathf.Sqrt(musicOnly * musicOnly + effectsOnly * effectsOnly), both, both * .2f, "raising the effects does not raise the music");
            }
            finally { AudioRenderer.Stop(); AudioListener.volume = before; }
        }

        [UnityTest]
        public IEnumerator BigMomentsHaveTheirOwnSounds()
        {
            yield return Duel();
            var heard = new List<string>();
            var pool = race.GetComponent<SoundPool>();
            pool.Played += (clip, loud) => heard.Add(clip.name);
            void Check(string moment, string wanted, params string[] not)
            {
                Report($"{moment}: {string.Join(" ", heard)}");
                CollectionAssert.Contains(heard, wanted, moment);
                foreach (string other in not) CollectionAssert.DoesNotContain(heard, other, moment);
                heard.Clear();
            }

            race.Player.CanWreck = false;
            race.ReportSlam(victim, race.Player, 14f);
            Check("rival hits hard", "HardHit", "Takedown", "TakenDown");
            race.ReportSlam(victim, race.Player, 4f);
            CollectionAssert.DoesNotContain(heard, "HardHit");
            Assert.IsTrue(heard.Any(h => h.StartsWith("Thump")) && !heard.Any(h => h.StartsWith("Glass")), "a light hit is an ordinary slam: " + string.Join(" ", heard));
            heard.Clear();

            Put(race.Player, 220f, 5.6f, 60f); Put(victim, 220f, 9.4f, 60f);
            yield return Run(.1f);
            victim.Wreck(race.Player, WreckCause.Wall);
            Check("takedown", "Takedown", "HardHit", "TakenDown");
            yield return Run(6f);

            race.Player.CanWreck = true;
            Put(race.Player, 220f, 5.6f, 60f);
            heard.Clear();
            yield return Run(1f);
            float end = Time.time + 5f;
            while (!race.Player.IsWrecked && Time.time < end) { race.Player.Wreck(victim, WreckCause.Traffic); yield return null; }
            Check("taken down", "TakenDown", "Takedown", "HardHit");
            while (race.Player.IsWrecked) yield return null;
            yield return Run(3f);

            Put(race.Player, 220f, 5.6f, 60f);
            heard.Clear();
            while (!race.Player.IsWrecked && Time.time < end + 20f) { race.Player.Wreck(null, WreckCause.Traffic); yield return null; }
            Assert.IsTrue(heard.Any(h => h.StartsWith("Wreck")), "wrecking alone crashes");
            CollectionAssert.DoesNotContain(heard, "TakenDown");

            // Clip a wall without wrecking.
            while (race.Player.IsWrecked) yield return null;
            race.Player.CanWreck = false;
            Put(race.Player, 220f, 11f, 50f, 12f);
            heard.Clear();
            AudioSource scrape = race.transform.Find("Scrape").GetComponent<AudioSource>();
            float loudest = 0f;
            end = Time.time + 2.5f;
            input.steer = .6f;
            while (Time.time < end) { loudest = Mathf.Max(loudest, scrape.volume); yield return null; }
            Report($"wall: {string.Join(" ", heard)}, scrape volume {loudest:F2}");
            Assert.IsTrue(heard.Any(h => h.StartsWith("Crack")), "clipping a wall knocks");
            Assert.Greater(loudest, .3f, "and scrapes");
            Assert.GreaterOrEqual(heard.Count(h => h.StartsWith("Crumple")), 2, "and crunches");

            // Door to door with a rival grinds too.
            victim.GetComponent<RivalDriver>().enabled = false;
            Put(race.Player, 260f, 3f, 50f); Put(victim, 260f, 5.2f, 50f);
            yield return Run(.6f);
            loudest = 0f;
            end = Time.time + 1f;
            input.steer = .3f;
            while (Time.time < end) { loudest = Mathf.Max(loudest, scrape.volume); yield return null; }
            Report($"door to door: scrape volume {loudest:F2}");
            Assert.Greater(loudest, .1f);
        }

        [UnityTest]
        public IEnumerator SlamsAndEveryKindOfTakedown()
        {
            yield return Duel();
            var got = new List<WreckCause>();
            takedowns.TakenDown += (who, cause, payback) => got.Add(cause);
            int slams = 0;
            takedowns.Slammed += (who, speed) => slams++;

            // A light touch is only rubbing.
            Put(race.Player, 220f, 5.6f, 60f, .4f); Put(victim, 220f, 7.9f, 60f);
            yield return Run(.8f);
            Assert.AreEqual(0, slams, "a gentle rub is not a slam");

            IEnumerator Shove(string name, float at, float mine, float theirs, float yaw, WreckCause wanted)
            {
                while (takedowns.CarDrivesItself || victim.IsWrecked || victim.IsGhost) yield return null;
                yield return Run(.2f);
                got.Clear(); slams = 0;
                boost.SetAmount(0f);
                float capacity = boost.Capacity;
                Put(race.Player, at, mine, 66f, yaw); Put(victim, at, theirs, 62f);
                float limit = Time.time + 2.5f;
                while (got.Count == 0 && Time.time < limit)
                {
                    yield return null;
                }
                Report($"{name}: slams {slams}, takedowns {string.Join(",", got)}, bar {capacity:F0} -> {boost.Capacity:F0}, boost {boost.Amount:F0}");
                Assert.AreEqual(1, got.Count, name);
                Assert.AreEqual(wanted, got[0]);
                Assert.IsTrue(boost.Capacity > capacity || capacity >= 200f, "bar grows up to its limit");
                Assert.Greater(boost.Amount, boost.Capacity * .95f);
                Assert.IsTrue(victim.IsWrecked);
            }
            yield return Shove("into the wall", 200f, 6.8f, 9.6f, 7f, WreckCause.Wall);
            yield return Shove("off the ledge", 1412f, 6.8f, 9.6f, 7f, WreckCause.Ledge);
            for (int n = 0; n < 4; n++) yield return Shove("into a pillar", 612f, 6.0f, 3.4f, -7f, WreckCause.Pillar);
        }

        [UnityTest]
        public IEnumerator ShotIsSlowThenHandsBackSafely()
        {
            yield return Duel();
            Put(race.Player, 200f, 6.8f, 66f, 7f); Put(victim, 200f, 9.6f, 62f);
            while (!takedowns.InShot) { Assert.Less(race.RaceTime, 20f); yield return null; }
            Assert.AreEqual(.25f, Time.timeScale, .001f);
            Assert.AreEqual(.0025f, Time.fixedDeltaTime, .0001f);
            int frames = 0, own = 0;
            Vector3 view = Vector3.zero;
            while (takedowns.InShot)
            {
                yield return null;
                frames++;
                view = Camera.main.WorldToViewportPoint(victim.transform.position);
                Assert.IsTrue(view.z > 0f && view.x > .1f && view.x < .9f && view.y > .05f && view.y < .95f, "wreck in shot " + view);
                if (frames == 30 && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) yield return HandlingTests.Shot("8_takedown");
            }
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual(.01f, Time.fixedDeltaTime, .00001f);
            while (takedowns.CarDrivesItself) { own++; yield return null; }
            Assert.AreEqual(input, car.Input);
            track.Project(car.transform.position, out float offset);
            float off = Vector3.Angle(car.TravelDirection, car.transform.forward);
            Report($"takedown shot {frames / 50f:F1} s, self-driving after {own / 50f:F1} s, handed back at {car.Speed * 3.6f:F0} km/h, {offset:F1} m from centre, nose {off:F0} deg off");
            Assert.Less(Mathf.Abs(offset), 10.5f);
            Assert.Greater(car.Speed, 50f);
            while (victim.IsWrecked) yield return null;
            yield return null;
            Assert.Greater(victim.Car.Speed, 40f, "rejoins at speed");
        }

        [UnityTest]
        public IEnumerator RivalsHoldGrudges()
        {
            // The first shove puts the rival in the wall, so it needs 15 s to come back. Four rounds, since luck plays a part.
            int attacks = 0, allHits = 0;
            for (int round = 0; round < 4; round++)
            {
                if (round > 0) yield return Load();
                Random.InitState(50 + round * 17);
                yield return Duel();
                var mind = victim.GetComponent<RivalDriver>();
                mind.enabled = true;
                Put(race.Player, 220f, 4f, 66f, 6f); Put(victim, 220f, 6.6f, 64f);
                yield return Run(.6f);
                Assert.Greater(mind.GrudgeAgainst(race.Player), .5f);
                mind.AddGrudge(race.Player, 4f);
                input.followRoad = true; input.lane = 1.9f;
                int hits = 0;
                float first = -1f, start = Time.time;
                takedowns.SlammedBy += (who, speed) => { hits++; if (first < 0f) first = Time.time - start; };
                while (Time.time - start < 45f) yield return null;
                Report($"grudge: {mind.Attacks} attacks and {hits} hits on the player in 45 s, first after {first:F1} s, victim now at {victim.Progress - race.Player.Progress:F0} m");
                attacks += mind.Attacks;
                allHits += hits;
            }
            Assert.GreaterOrEqual(attacks, 8);
            Assert.GreaterOrEqual(allHits, 4);
        }

        /// <summary>Each move gives its sign first, long enough to see, and then connects.</summary>
        [UnityTest, Timeout(300000)]
        public IEnumerator EachMoveWarnsThenConnects([Values] RivalMove move)
        {
            yield return Duel();
            race.Player.CanWreck = victim.CanWreck = false;
            var mind = victim.GetComponent<RivalDriver>();
            var tags = Object.FindAnyObjectByType<RivalTags>();
            var signal = victim.GetComponent<RivalSignals>();
            int hits = 0, tries = 0;
            float shortest = 99f;
            for (; tries < 4; tries++)
            {
                float lane = move == RivalMove.Squeeze ? 9.4f : 5.6f;
                input.lane = lane;
                Put(race.Player, 260f, lane, 62f);
                float ahead = move == RivalMove.Shunt ? -14f : move == RivalMove.BrakeCheck ? 12f : -1f;
                Put(victim, 260f + ahead, Mathf.Abs(ahead) > 5f ? lane : lane - 3.6f, 62f);
                yield return null;
                mind.enabled = true;
                mind.Attack(race.Player, move, 1f);
                float tell = 0f, struck = 0f, end = Time.time + 6f;
                bool red = false, lit = false, shot = false;
                int before = mind.Landed[(int)move];
                while (mind.Phase != AttackPhase.None && Time.time < end)
                {
                    if (mind.Phase == AttackPhase.Tell)
                    {
                        tell += Time.deltaTime;
                        lit |= victim.GetComponentsInChildren<Transform>().Any(t => t.name == (move == RivalMove.BrakeCheck ? "BrakeFlare" : "HeadFlash"));
                    }
                    if (tries == 0 && tell > .2f && !shot && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) { shot = true; yield return HandlingTests.Shot("warn_" + move); }
                    if (mind.Phase == AttackPhase.Strike) struck += Time.deltaTime;
                    red |= mind.ThreatensPlayer;
                    yield return null;
                }
                bool hit = mind.Landed[(int)move] > before;
                Report($"{move} try {tries}: warned {tell:F2} s, struck for {struck:F2} s, hit {hit}, lights {lit}");
                mind.enabled = false;
                if (tell <= 0f) continue;
                if (hit) hits++;
                shortest = Mathf.Min(shortest, tell);
                Assert.IsTrue(lit, "lights warn");
                Assert.IsTrue(red, "mark warns");
                yield return Run(.3f);
            }
            Assert.IsNotNull(tags); Assert.IsNotNull(signal);
            Assert.Greater(shortest, .3f, "time to react");
            Assert.GreaterOrEqual(hits, 2, "it should connect more often than not");
        }

        /// <summary>Five names, five styles, matched up.</summary>
        [Test]
        public void EveryRivalHasItsOwnStyle()
        {
            var minds = Object.FindObjectsByType<RivalDriver>();
            Assert.AreEqual(5, minds.Select(m => m.StyleName).Distinct().Count());
            foreach (RivalDriver m in minds) StringAssert.AreEqualIgnoringCase(m.StyleName, m.GetComponent<Racer>().DriverName);
        }

        /// <summary>Parked nose-first against the wall, a rival has to back out by itself before it would be put back.</summary>
        [UnityTest]
        public IEnumerator RivalBacksOutOfAWall()
        {
            yield return Duel();
            victim.GetComponent<RivalDriver>().enabled = true;
            foreach (float yaw in new[] { 90f, -90f, 65f })
            {
                float side = Mathf.Sign(yaw);
                Put(race.Player, 330f, 5.6f, 0f); input.throttle = 0f;
                Put(victim, 260f, side * 10.5f, 4f, yaw);
                float start = Time.time, log = 0f; string trail = "";
                Vector3 Way() { track.Sample(victim.Distance, 0f, out _, out Quaternion q); return q * Vector3.forward; }
                while (Time.time - start < 7f && !(victim.Car.Speed > 20f && Vector3.Angle(victim.transform.forward, Way()) < 60f)) { if (Time.time - log > .3f) { log = Time.time; trail += $" {victim.Car.ForwardSpeed:F1}/{victim.Offset:F1}/{Vector3.SignedAngle(Way(), victim.transform.forward, Vector3.up):F0}"; } yield return null; }
                Report($"nose to the wall at {yaw}: away in {Time.time - start:F1} s, put back {victim.TimesStuck} times, speed/offset/yaw{trail}");
                Assert.Less(Time.time - start, 6f);
            }
            Assert.AreEqual(0, victim.TimesStuck);
        }

        IEnumerator RaceWith(System.Action drive, float limit)
        {
            input.followRoad = true; input.lane = 5.6f;
            // Let the start drive the car, then take the wheel.
            CarInputSource wheel = car.Input;
            car.Input = car.GetComponent<RoadDriver>();
            while (race.State == RaceState.Countdown) yield return null;
            car.Input = wheel;
            int slams = 0, onPlayer = 0, byPlayer = 0, wrecks = 0, solo = 0, laps = 0;
            var causes = new Dictionary<WreckCause, int>();
            var hard = new List<float>();
            race.Slam += (a, b, s) => { slams++; if (b.IsPlayer) { onPlayer++; hard.Add(s); } if (a.IsPlayer) byPlayer++; };
            race.Wreck += (v, by, cause) => { wrecks++; if (!by) solo++; causes[cause] = causes.TryGetValue(cause, out int n) ? n + 1 : 1; };
            race.LapStarted += n => laps++;
            var mine = new List<string>();
            bool drifting = false;
            race.Wreck += (v, by, cause) => { if (v.IsPlayer) mine.Add(cause + (by ? " by rival" : "") + (drifting ? " in a drift" : "")); };
            int finished = 0, resets = 0;
            float stuck = 0f;
            race.Finished += place => finished = place;
            float start = Time.time, spread = 0f, close = 0f, slow = 0f; int samples = 0, respawns = 0;
            foreach (Racer r in race.Racers) r.GetComponent<TrackRespawner>().Respawned += () => respawns++;
            var places = new HashSet<int>();
            while (finished == 0 && Time.time - start < limit)
            {
                drive();
                yield return null;
                if (!car.Wrecked) drifting = car.Drift.IsDrifting;
                // Wedged for two seconds: press reset, as anyone would.
                stuck = race.State == RaceState.Racing && !car.Wrecked && car.Speed < 3f ? stuck + Time.deltaTime : 0f;
                if (stuck > 2f) { stuck = 0f; resets++; race.Player.GetComponent<TrackRespawner>().Respawn(); }
                if (race.State != RaceState.Racing) continue;
                places.Add(race.PlayerPosition);
                samples++;
                if (car.Speed < 40f) slow += Time.deltaTime;
                spread += race.Racers.Max(r => r.Progress) - race.Racers.Min(r => r.Progress);
                close += race.Racers.Count(r => !r.IsPlayer && Mathf.Abs(r.Progress - race.Player.Progress) < 60f);
            }
            Report($"race: {TestContext.CurrentContext.Test.Name} finished {finished} in {race.RaceTime:F0} s ({slow:F0} s slow), final gaps {string.Join(" ", race.Racers.Where(r => !r.IsPlayer).Select(r => (r.Progress - race.Player.Progress).ToString("F0")))}, laps {laps}, places seen {string.Join(",", places.OrderBy(p => p))}, average pack {spread / samples:F0} m, rivals within 60 m {close / samples:F1}");
            Report("hits on the player, m/s: " + string.Join(" ", hard.OrderBy(h => h).Select(h => h.ToString("F0"))));
            Report($"race: resets {resets}, slams {slams} (on player {onPlayer}, by player {byPlayer}), wrecks {wrecks}, solo {solo}: {string.Join(", ", causes.Select(c => c.Key + " " + c.Value))}, respawns {respawns}, player takedowns {takedowns.Takedowns}");
            Report($"race: player crashed {mine.Count} times: {string.Join(", ", mine)}");
            Assert.Greater(finished, 0, "race finishes");
            Assert.LessOrEqual(mine.Count, 16, "crashing should not be constant");
            Assert.AreEqual(2, laps);
            Assert.Less(spread / samples, 700f);
        }

        /// <summary>Uses the game's own lane picker, so this is a careful driver who never boosts or attacks.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator FullRaceCareful([Values(1, 2)] int seed)
        {
            Random.InitState(seed);
            var pilot = car.GetComponents<RoadDriver>().First();
            pilot.enabled = true;
            car.Input = pilot;
            yield return RaceWith(() => { if (!takedowns.CarDrivesItself) pilot.enabled = true; }, 260f);
        }

        /// <summary>Boosts whenever it can and swerves at any rival alongside.</summary>
        [UnityTest, Timeout(600000)]
        public IEnumerator FullRaceAggressive([Values(1, 2)] int seed)
        {
            Random.InitState(seed);
            var pilot = car.GetComponents<RoadDriver>().First();
            pilot.enabled = true;
            yield return RaceWith(() =>
            {
                if (!takedowns.CarDrivesItself) pilot.enabled = true;
                Racer near = null;
                foreach (Racer r in race.Racers)
                    if (!r.IsPlayer && !r.IsWrecked && Mathf.Abs(race.Player.GapTo(r)) < 5f && Mathf.Abs(r.Offset - race.Player.Offset) < 5f) near = r;
                input.lane = near ? Mathf.Clamp(near.Offset + Mathf.Sign(near.Offset - race.Player.Offset) * 4f, -11f, 11f) : pilot.Line;
                input.boost = boost.IsBoosting || boost.Amount > 35f;
            }, 260f);
        }

        [UnityTest]
        public IEnumerator Screenshots()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("needs graphics");
            race.StandingStart();
            yield return Run(1.4f);
            yield return HandlingTests.Shot("9_grid");
            yield return Run(2.5f);
            input.followRoad = true; input.lane = 5.6f;
            race.Player.enabled = true;
            float[] ahead = { 9f, 16f, 24f, 12f, 32f }, lanes = { 9.4f, 1.9f, 5.6f, -1.9f, 9.4f };
            IEnumerator Scene(string name, float at)
            {
                Put(race.Player, at, 5.6f, 66f);
                int i = 0;
                foreach (Racer r in race.Racers) if (!r.IsPlayer) { Put(r, at + ahead[i], lanes[i], 66f); i++; }
                yield return Run(.7f);
                yield return HandlingTests.Shot(name);
            }
            yield return Scene("10_pillars", 540f);
            yield return Scene("11_ledge", 1400f);
        }

        [UnityTest]
        public IEnumerator RaceFrameRateInPlayer()
        {
            if (Application.isEditor) Assert.Ignore("runs in a built player");
            Time.captureDeltaTime = 0f;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            var pilot = car.GetComponents<RoadDriver>().First();
            while (race.State == RaceState.Countdown) yield return null;
            pilot.enabled = true;
            car.Input = pilot;
            yield return Run(1f);
            var times = new List<float>();
            int wrecks = 0;
            float end = Time.realtimeSinceStartup + 25f, nextWreck = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < end)
            {
                if (Time.realtimeSinceStartup > nextWreck)
                {
                    nextWreck += 5f;
                    if (wrecks++ % 2 == 0) race.Player.Wreck(null, WreckCause.Wall);
                    else race.Racers.First(r => !r.IsPlayer && !r.IsWrecked && !r.IsGhost).Wreck(race.Player, WreckCause.Wall);
                }
                times.Add(Time.unscaledDeltaTime);
                yield return null;
            }
            times.Sort();
            float slow = times[(int)(times.Count * .99f)];
            Report($"full race with takedowns {Screen.width}x{Screen.height}: average {times.Count / 25f:F0} fps, 1% low {1f / slow:F0} fps, worst frame {times[times.Count - 1] * 1000f:F1} ms");
            Assert.Less(slow, 1f / 60f);
        }
    }
}
