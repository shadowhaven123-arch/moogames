using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    /// <summary>Drives the real scene and prefab faster than real time and checks how the car behaves.</summary>
    public class HandlingTests
    {
        CarController car;
        ScriptedInput input;
        TrackPath track;
        WallGlance walls;
        int wallHits;

        [UnitySetUp]
        public IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            Time.captureDeltaTime = 1f / 50f;
            car = FreeRoad.Player();
            track = Object.FindAnyObjectByType<TrackPath>();
            // Handling is measured on an empty road. The frame rate test keeps the traffic.
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            if (!TestContext.CurrentContext.Test.Name.StartsWith("FrameRate")) { traffic.Clear(); traffic.enabled = false; }
            walls = car.GetComponent<WallGlance>();
            wallHits = 0;
            walls.WallHit += (speed, point) => wallHits++;
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            yield return Run(0.6f);
        }

        [TearDown] public void Restore() => Time.captureDeltaTime = 0f;

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        void Place(float distance, float offset, float speed, float yaw = 0f)
        {
            track.Sample(distance, offset, out Vector3 p, out Quaternion r);
            car.Teleport(p + Vector3.up * 0.02f, r * Quaternion.Euler(0f, yaw, 0f), speed);
            if (yaw != 0f) car.Body.linearVelocity = car.transform.forward * speed;
        }

        static void Report(string text) => Debug.Log("[Measure] " + text);

        [UnityTest]
        public IEnumerator SitsStillAtRest()
        {
            yield return Run(1f);
            Vector3 start = car.transform.position;
            yield return Run(2f);
            float drift = Vector3.Distance(start, car.transform.position);
            Report($"rest: moved {drift:F3} m, wheels {car.Suspension.GroundedWheels}, spring {car.Suspension.Length(0):F3}, ride {car.transform.position.y:F3}");
            Assert.AreEqual(4, car.Suspension.GroundedWheels);
            Assert.Less(drift, 0.2f);
        }

        [UnityTest]
        public IEnumerator AcceleratesAndBrakes()
        {
            Place(5f, 5f, 0f);
            input.throttle = 1f;
            input.followRoad = true;
            input.lane = 5f;
            float start = Time.time, to100 = 0f, to200 = 0f;
            while (Time.time - start < 9f)
            {
                if (to100 == 0f && car.Speed > 27.8f) to100 = Time.time - start;
                if (to200 == 0f && car.Speed > 55.6f) to200 = Time.time - start;
                yield return null;
            }
            float top = car.Speed;
            input.followRoad = false;
            input.steer = 0f; input.throttle = 0f; input.brake = 1f;
            Vector3 from = car.transform.position;
            while (car.ForwardSpeed > 1f && Time.time - start < 20f) yield return null;
            Report($"0-100 {to100:F2}s, 0-200 {to200:F2}s, after 9s {top * 3.6f:F0} km/h, stop in {Vector3.Distance(from, car.transform.position):F0} m");
            Assert.That(to100, Is.InRange(0.5f, 3f));
            Assert.Greater(top, 60f);
        }

        [UnityTest]
        public IEnumerator FullLockAtSpeedNeverSpins()
        {
            Place(100f, -10f, 65f);
            input.throttle = 1f;
            input.steer = 1f;
            float worst = 0f, end = Time.time + 1.1f; // the far wall is 1.2 s away
            while (Time.time < end) { worst = Mathf.Max(worst, Mathf.Abs(car.SlipAngle)); yield return null; }
            Assert.AreEqual(0, wallHits, "still on open road");
            Report($"full lock at speed: worst slip {worst:F1} deg");
            Assert.Less(worst, 10f);
        }

        [UnityTest]
        public IEnumerator BrakeTapStartsLongStableDrift([Values(1, -1)] int side)
        {
            Place(60f, -9f * side, 55f);
            input.throttle = 1f;
            input.steer = side;
            yield return Run(0.15f);
            input.Tap();
            yield return Run(0.1f);
            Assert.IsTrue(car.Drift.IsDrifting, "drift did not start");
            float before = car.Speed;
            // Balance on the stick: hold a gentle drift down the straight's width, then feed it in and out.
            float worst = 0f, start = Time.time;
            while (Time.time - start < 0.6f) { worst = Mathf.Max(worst, Mathf.Abs(car.SlipAngle)); yield return null; }
            float angle = car.SlipAngle, after = car.Speed;
            Assert.AreEqual(0, wallHits, "still on open road");
            input.steer = -side;
            float endStart = Time.time;
            while (car.Drift.IsDrifting && Time.time - endStart < 2f) yield return null;
            float exit = Time.time - endStart;
            input.steer = 0f;
            yield return Run(0.6f);
            Report($"drift {side}: angle {angle:F1}, worst {worst:F1}, speed {before * 3.6f:F0}->{after * 3.6f:F0} km/h, exit {exit:F2}s, slip after {car.SlipAngle:F1}, wall hits {wallHits}");
            Assert.That(angle * side, Is.InRange(20f, 50f));
            Assert.Less(worst, 55f);
            Assert.Less(Mathf.Abs(car.SlipAngle), 6f);
        }

        /// <summary>Normal steering, against how it was when players called it stiff.</summary>
        [UnityTest]
        public IEnumerator SteeringAnswersQuickly()
        {
            CarTuning t = car.Tuning;
            float[] now = { t.steerSpeed, t.steerReturnSpeed, t.maxTurnRate, t.cornerAcceleration, t.yawResponse };
            void Use(float[] v) { t.steerSpeed = v[0]; t.steerReturnSpeed = v[1]; t.maxTurnRate = v[2]; t.cornerAcceleration = v[3]; t.yawResponse = v[4]; }
            var lane = new float[2];
            try
            {
                for (int k = 0; k < 2; k++)
                {
                    Use(k == 0 ? new[] { 4.8f, 7.5f, 1.5f, 29f, 14f } : now);
                    foreach (float speed in new[] { 25f, 60f })
                    {
                        Place(60f, -9f, speed);
                        int walls = wallHits;
                        input.throttle = .6f; input.steer = 0f;
                        yield return Run(.3f);
                        Vector3 from = car.transform.position, ahead = car.transform.forward, right = car.transform.right;
                        float start = Time.time, nose = -1f, across = -1f, slip = 0f;
                        input.steer = 1f;
                        while (Time.time - start < 1.5f && across < 0f)
                        {
                            yield return null;
                            if (nose < 0f && Vector3.Angle(ahead, car.transform.forward) > 3f) nose = Time.time - start;
                            if (Vector3.Dot(car.transform.position - from, right) > 3.75f) across = Time.time - start;
                            slip = Mathf.Max(slip, Mathf.Abs(car.SlipAngle));
                        }
                        // Let go: how much further does it turn before running straight?
                        Vector3 let = car.transform.forward;
                        input.steer = 0f;
                        yield return Run(.3f);
                        Assert.AreEqual(walls, wallHits, "still on open road");
                        float over = Vector3.Angle(let, car.transform.forward), left = Mathf.Abs(car.Body.angularVelocity.y);
                        Report($"steering {(k == 0 ? "before" : "now")} at {speed * 2.237f:F0} mph: nose moves in {nose:F2} s, one lane over in {across:F2} s, turns {over:F1} deg more after letting go, slip {slip:F1}, still turning {left:F2}");
                        Assert.Less(slip, 10f);
                        Assert.Less(left, .1f, "settles");
                        if (speed > 50f) lane[k] = across;
                    }
                }
            }
            finally { Use(now); }
            Assert.Less(lane[1], lane[0] - .05f);
        }

        [UnityTest]
        public IEnumerator DriftAnswersQuickly()
        {
            Place(60f, -9f, 60f);
            input.throttle = 1f;
            yield return Run(.3f);
            Vector3 heading = car.TravelDirection;
            input.steer = 1f;
            input.Tap();
            float start = Time.time, bite = -1f, turned = -1f;
            while (Time.time - start < .4f)
            {
                if (bite < 0f && car.SlipAngle > 20f) bite = Time.time - start;
                if (turned < 0f && Vector3.Angle(heading, car.TravelDirection) > 8f) turned = Time.time - start;
                yield return null;
            }
            // Ease off from full lock to half counter-steer: how long until the nose has come back 12 degrees?
            float angle = car.SlipAngle, ease = -1f;
            input.steer = -.5f;
            start = Time.time;
            while (ease < 0f && Time.time - start < 1.5f) { if (car.SlipAngle < angle - 12f) ease = Time.time - start; yield return null; }
            input.steer = -1f;
            start = Time.time;
            while (car.Drift.IsDrifting && Time.time - start < 2f) yield return null;
            input.steer = 0f;
            while (Mathf.Abs(car.SlipAngle) > 5f && Time.time - start < 3f) yield return null;
            float straight = Time.time - start;
            Assert.AreEqual(0, wallHits, "still on open road");
            Report($"drift response: 20 deg after {bite:F2} s, line bends 8 deg after {turned:F2} s, eases off 12 deg in {ease:F2} s, straight {straight:F2} s after full counter-steer");
            Assert.That(bite, Is.InRange(.05f, .25f)); // frames are .02 s apart
            Assert.That(turned, Is.InRange(.05f, .28f));
            Assert.That(ease, Is.InRange(.05f, .2f));
            Assert.Less(ease + straight, .5f, "getting out of a drift");
        }

        [UnityTest]
        public IEnumerator RecoversFromBeingSpunRound([Values(60f, 120f, 180f)] float yaw)
        {
            Place(80f, 0f, 50f);
            Vector3 velocity = car.Body.linearVelocity;
            car.Teleport(car.transform.position, car.transform.rotation * Quaternion.Euler(0f, yaw, 0f), 0f);
            car.Body.linearVelocity = velocity;
            input.throttle = 1f;
            float start = Time.time;
            yield return null; yield return null;
            while ((Mathf.Abs(car.SlipAngle) > 8f || car.ForwardSpeed < 5f) && Time.time - start < 4f) yield return null;
            float took = Time.time - start;
            Report($"spun {yaw}: facing travel after {took:F2}s at {car.Speed * 3.6f:F0} km/h, wall hits {wallHits}");
            Assert.Less(took, 1.6f);
            Assert.Greater(car.Speed, 35f, "lost too much speed");
        }

        [UnityTest]
        public IEnumerator WallHitBecomesScrape([Values(12f, 25f, 40f)] float angle)
        {
            Place(150f, 6f, 60f, angle);
            input.throttle = 1f;
            yield return Run(1.6f);
            track.Sample(track.Project(car.transform.position, out float offset), 0f, out _, out Quaternion road);
            float heading = Vector3.SignedAngle(road * Vector3.forward, car.transform.forward, Vector3.up);
            Report($"wall at {angle}: hits {wallHits}, speed 216->{car.Speed * 3.6f:F0} km/h, heading {heading:F1} deg, offset {offset:F1}, tilt {Vector3.Angle(car.transform.up, Vector3.up):F1}");
            Assert.Greater(wallHits, 0);
            Assert.Less(Mathf.Abs(heading), 12f);
            Assert.Greater(car.Speed, 60f * Mathf.Cos(angle * Mathf.Deg2Rad) * 0.8f);
        }

        [UnityTest]
        public IEnumerator HumpGivesCleanHop()
        {
            Place(250f, 4f, 72f);
            input.followRoad = true;
            input.lane = 4f;
            float air = 0f, worstTilt = 0f, end = Time.time + 6f;
            while (Time.time < end)
            {
                if (car.Suspension.GroundedWheels == 0) air += Time.deltaTime;
                worstTilt = Mathf.Max(worstTilt, Vector3.Angle(car.transform.up, Vector3.up));
                yield return null;
            }
            Report($"hump: airborne {air:F2}s, worst tilt {worstTilt:F1} deg, wall hits {wallHits}");
            Assert.Less(worstTilt, 25f);
            Assert.AreEqual(0, wallHits);
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator DrivesACleanLap([Values(true, false)] bool drifting)
        {
            Place(20f, 3f, 20f);
            input.followRoad = true;
            input.allowDrift = drifting;
            var respawner = car.GetComponent<TrackRespawner>();
            float covered = 0f, last = track.Project(car.transform.position, out _), start = Time.time;
            float drifted = 0f, worstSlip = 0f, slowest = 999f, longest = 0f, worstOffset = 0f;
            int drifts = 0;
            car.Drift.DriftEnded += (d, s) => { drifts++; drifted += d; longest = Mathf.Max(longest, s); };
            while (covered < track.Length && Time.time - start < 120f)
            {
                float now = track.Project(car.transform.position, out float offset);
                float step = Mathf.DeltaAngle(last / track.Length * 360f, now / track.Length * 360f) / 360f * track.Length;
                covered += step;
                last = now;
                worstSlip = Mathf.Max(worstSlip, Mathf.Abs(car.SlipAngle));
                worstOffset = Mathf.Max(worstOffset, Mathf.Abs(offset));
                if (Time.time - start > 6f) slowest = Mathf.Min(slowest, car.Speed);
                yield return null;
            }
            float lap = Time.time - start;
            Report($"lap drifting={drifting}: {lap:F1}s, average {track.Length / lap * 3.6f:F0} km/h, slowest {slowest * 3.6f:F0}, drifts {drifts} for {drifted:F0} m, longest {longest:F1}s, worst slip {worstSlip:F0}, widest {worstOffset:F1} m, wall hits {wallHits}, respawns {respawner.RespawnCount}");
            Assert.Less(lap, 110f);
            Assert.AreEqual(0, respawner.RespawnCount);
        }

        [UnityTest]
        public IEnumerator FrameRateInPlayer()
        {
            if (Application.isEditor) Assert.Ignore("runs in a built player");
            Time.captureDeltaTime = 0f;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            Place(700f, 3f, 65f);
            input.followRoad = true;
            yield return Run(3f);
            var times = new System.Collections.Generic.List<float>();
            float end = Time.realtimeSinceStartup + 20f;
            input.boost = true;
            var boost = car.GetComponent<BoostSystem>();
            while (Time.realtimeSinceStartup < end) { boost.SetAmount(100f); times.Add(Time.unscaledDeltaTime); yield return null; }
            // A picture of real boosting, blur and all. Taken after timing, because saving it is slow.
            Place(700f, 5.6f, 75f);
            yield return Run(1.2f);
            yield return new WaitForEndOfFrame();
            string file = Path.Combine(Application.persistentDataPath, "boost.png");
            File.WriteAllBytes(file, ScreenCapture.CaptureScreenshotAsTexture().EncodeToPNG());
            Report("saved " + file);
            var hitches = new System.Text.StringBuilder();
            float clock = 0f;
            foreach (float t in times) { clock += t; if (t > 0.012f) hitches.Append($" {t * 1000f:F0} ms at {clock:F2} s"); }
            Report("slow frames after boost starts:" + (hitches.Length > 0 ? hitches.ToString() : " none"));
            times.Sort();
            float slow = times[(int)(times.Count * 0.99f)];
            Report($"player boosting {Screen.width}x{Screen.height} on {SystemInfo.graphicsDeviceName}: average {times.Count / 20f:F0} fps, 1% low {1f / slow:F0} fps, worst frame {times[times.Count - 1] * 1000f:F1} ms");
            Assert.Less(slow, 1f / 60f);
        }

        [UnityTest]
        public IEnumerator Screenshots()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("needs graphics");
            Directory.CreateDirectory("TestOutput");
            yield return Shot("1_start");
            Place(250f, 5.6f, 60f);
            input.throttle = 1f;
            yield return Run(1.2f);
            yield return Shot("2_speed");
            // Third bend is the tightest: let the driver drift it.
            Place(1300f, 3f, 65f);
            input.followRoad = true;
            float end = Time.time + 12f;
            while (Time.time < end && !(car.Drift.IsDrifting && car.Drift.Duration > 1.1f)) yield return null;
            yield return Shot("3_drift");
        }

        public static IEnumerator Shot(string name)
        {
            yield return null;
            Camera camera = Camera.main;
            Canvas[] canvases = System.Array.FindAll(Object.FindObjectsByType<Canvas>(), c => c.isRootCanvas);
            foreach (Canvas canvas in canvases)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 0.5f;
            }
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            camera.targetTexture = target;
            yield return null;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            Directory.CreateDirectory(Path.GetDirectoryName("TestOutput/" + name));
            File.WriteAllBytes("TestOutput/" + name + ".png", image.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            foreach (Canvas canvas in canvases) canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }
    }
}
