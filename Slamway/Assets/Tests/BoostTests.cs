using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Slamway.Tests
{
    public class BoostTests
    {
        CarController car;
        BoostSystem boost;
        ScriptedInput input;
        TrackPath track;
        TrafficManager traffic;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            Time.captureDeltaTime = 1f / 50f;
            car = FreeRoad.Player();
            boost = car.GetComponent<BoostSystem>();
            track = Object.FindAnyObjectByType<TrackPath>();
            traffic = Object.FindAnyObjectByType<TrafficManager>();
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            yield return Run(0.4f);
        }

        [TearDown] public void Restore() => Time.captureDeltaTime = 0f;

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        static void Report(string text) => Debug.Log("[Measure] " + text);

        IEnumerator Put(float distance, float offset, float speed, float yaw = 0f)
        {
            track.Sample(distance, offset, out Vector3 p, out Quaternion r);
            car.Teleport(p + Vector3.up * 0.02f, r * Quaternion.Euler(0f, yaw, 0f), speed);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            traffic.Clear();
        }

        [UnityTest]
        public IEnumerator BurnsFastThenRunsDry()
        {
            yield return Put(600f, 5.6f, 72f);
            input.followRoad = true; input.lane = 5.6f;
            boost.SetAmount(100f);
            int starts = 0;
            boost.BoostStarted += () => starts++;
            input.boost = true;
            float began = Time.time, top = 0f, to90 = -1f, loop = 0f;
            AudioSource sound = car.transform.Find("Sound boostLoop").GetComponent<AudioSource>();
            yield return null; yield return null;
            Assert.IsTrue(boost.IsBoosting);
            while (boost.IsBoosting)
            {
                yield return null;
                top = Mathf.Max(top, car.Speed);
                loop = Mathf.Max(loop, sound.volume);
                if (to90 < 0f && car.Speed > 90f) to90 = Time.time - began;
            }
            float lasted = Time.time - began;
            boost.SetAmount(60f);
            yield return Run(0.5f);
            Assert.AreEqual(1, starts, "still holding: must not relight by itself");
            input.boost = false;
            float ended = Time.time;
            while (car.Speed > 76f && Time.time - ended < 10f) yield return null;
            Report($"boost: full bar lasts {lasted:F1} s, 324 km/h after {to90:F1} s, top {top * 3.6f:F0} km/h, back to normal {Time.time - ended:F1} s after, sound {loop:F2}");
            Assert.Greater(top, 90f);
            Assert.Less(car.Speed, 76.5f);
            Assert.Greater(loop, 0.4f);
            input.boost = true;
            yield return Run(0.1f);
            Assert.AreEqual(2, starts, "fresh press relights");
        }

        [UnityTest]
        public IEnumerator EarnsOnlyFromRisk()
        {
            input.followRoad = true;
            IEnumerator Leg(string name, float at, float lane, float speed, float seconds, System.Action<float> check, float yaw = 0f)
            {
                yield return Put(at, lane, speed, yaw);
                input.lane = lane;
                boost.SetAmount(0f);
                yield return Run(seconds);
                Report($"earned from {name}: {boost.Amount:F1} in {seconds} s");
                check(boost.Amount);
            }
            yield return Leg("normal driving", 100f, 5.6f, 60f, 2f, a => Assert.Less(a, 0.1f));
            yield return Leg("oncoming lanes", 100f, -5.6f, 60f, 2f, a => Assert.That(a, Is.InRange(25f, 31f)));
            yield return Leg("the hump", 330f, 5.6f, 74f, 3f, a => Assert.Greater(a, 4f));
            yield return Leg("a bend", 1300f, 3f, 65f, 6f, a => Assert.Greater(a, 10f));

            input.followRoad = false; input.steer = 0f; input.throttle = 1f;
            yield return Leg("the wrong way", 250f, 5.6f, 50f, 1.5f, a => Assert.Less(a, 0.1f), 180f);

            // A head-on near miss: 9 + 5.
            yield return Put(150f, -5.625f + 2.6f, 65f);
            boost.SetAmount(0f);
            float awarded = 0f;
            boost.Awarded += (source, amount) => awarded += amount;
            traffic.Place(0, 4, traffic.PlayerDistance + 60f);
            yield return Run(1.5f);
            Assert.AreEqual(14f, awarded, 0.01f);
        }

        [UnityTest]
        public IEnumerator OncomingPaysMoreTheLongerYouStay()
        {
            input.followRoad = true;
            yield return Put(560f, -5.6f, 62f); // flat: the hump would add airtime boost
            // An empty road, but with the traffic system still saying which side the car is on.
            IEnumerator Empty(float seconds) { float until = Time.time + seconds; while (Time.time < until) { traffic.Clear(); yield return null; } }
            Text popup = GameObject.Find("Oncoming").GetComponent<Text>();
            input.lane = -5.6f;
            boost.SetAmount(0f);
            yield return Empty(1f);
            float first = boost.Amount;
            Assert.IsTrue(popup.enabled, "says so on screen");
            yield return Empty(2.5f);
            boost.SetAmount(0f);
            yield return Empty(1f);
            float later = boost.Amount;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) yield return HandlingTests.Shot("oncoming");
            string words = popup.text;

            // Boosting on the wrong side nearly pays for itself.
            boost.SetAmount(60f);
            input.boost = true;
            yield return Empty(1f);
            float net = 60f - boost.Amount;
            input.boost = false;
            input.lane = 5.6f;
            float end = Time.time + 6f;
            while (boost.OncomingDistance > 0f && Time.time < end) { traffic.Clear(); yield return null; }
            yield return null; yield return null;
            string after = popup.text;
            Assert.AreEqual(0f, boost.OncomingHeat, "leaving starts it over");
            Report($"oncoming: {first:F1} in the first second, {later:F1} a second later on, boosting there costs {net:F1} a second; \"{words}\" then \"{after}\"");
            Assert.That(first, Is.InRange(11f, 15f));
            Assert.That(later, Is.InRange(18f, 21f));
            Assert.That(net, Is.InRange(4f, 9f), "nearly free, but never endless");
            StringAssert.Contains("ONCOMING!", after);
        }

        [UnityTest]
        public IEnumerator TrackStaysDriveableAtBoostSpeed()
        {
            yield return Put(60f, 3f, 70f);
            traffic.enabled = false;
            input.followRoad = true; input.lane = 3f; input.boost = true;
            var walls = car.GetComponent<WallGlance>();
            var respawner = car.GetComponent<TrackRespawner>();
            int wallHits = 0, respawns = respawner.RespawnCount;
            walls.WallHit += (speed, point) => wallHits++;
            float start = Time.time, travelled = 0f, last = track.Project(car.transform.position, out _), widest = 0f, air = 0f, longestAir = 0f, tilt = 0f;
            while (travelled < track.Length && Time.time - start < 90f)
            {
                boost.SetAmount(100f);
                yield return null;
                float here = track.Project(car.transform.position, out float offset);
                travelled += Mathf.Repeat(here - last + track.Length / 2f, track.Length) - track.Length / 2f;
                last = here;
                widest = Mathf.Max(widest, Mathf.Abs(offset));
                air = car.Suspension.GroundedWheels == 0 ? air + Time.deltaTime : 0f;
                longestAir = Mathf.Max(longestAir, air);
                tilt = Mathf.Max(tilt, Vector3.Angle(car.transform.up, Vector3.up));
            }
            float time = Time.time - start;
            Report($"all-boost lap: {time:F1} s, average {travelled / time * 3.6f:F0} km/h, widest {widest:F1} m, wall hits {wallHits}, respawns {respawner.RespawnCount - respawns}, longest air {longestAir:F2} s, tilt {tilt:F0} deg");
            Assert.AreEqual(respawns, respawner.RespawnCount);
            Assert.LessOrEqual(wallHits, 3);
            Assert.Less(time, 50f);
        }
    }
}
