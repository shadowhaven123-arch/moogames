using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    /// <summary>Presses virtual keys and buttons to check the real control path, end to end.</summary>
    public class ControlsTests
    {
        InputDevice device;
        InputSettings.BackgroundBehavior oldBehaviour;

        [UnitySetUp]
        public IEnumerator Load()
        {
            oldBehaviour = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            yield return SceneManager.LoadSceneAsync("DrivingTest");
            Time.captureDeltaTime = 1f / 60f;
        }

        [TearDown]
        public void Restore()
        {
            Time.captureDeltaTime = 0f;
            if (device != null) InputSystem.RemoveDevice(device);
            InputSystem.settings.backgroundBehavior = oldBehaviour;
        }

        static IEnumerator Run(float seconds)
        {
            float end = Time.time + seconds;
            while (Time.time < end) yield return null;
        }

        [UnityTest]
        public IEnumerator KeyboardDrivesAndDrifts()
        {
            var keys = InputSystem.AddDevice<Keyboard>();
            device = keys;
            yield return Check(
                () => InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W)),
                () => InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.A)),
                () => InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.A, Key.Space)),
                () => InputSystem.QueueStateEvent(keys, new KeyboardState(Key.R)),
                () => InputSystem.QueueStateEvent(keys, new KeyboardState(Key.W, Key.LeftShift)));
        }

        [UnityTest]
        public IEnumerator LooksFourWays([Values(false, true)] bool gamepad)
        {
            FreeRoad.Player();
            Keyboard keys = null;
            Gamepad pad = null;
            if (gamepad) device = pad = InputSystem.AddDevice<Gamepad>(); else device = keys = InputSystem.AddDevice<Keyboard>();
            void Push(Vector2 way)
            {
                if (gamepad) { InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = way, rightTrigger = 1f }); return; }
                Key key = way.x < 0f ? Key.J : way.x > 0f ? Key.L : way.y < 0f ? Key.K : Key.I;
                InputSystem.QueueStateEvent(keys, way == Vector2.zero ? new KeyboardState(Key.W) : new KeyboardState(Key.W, key));
            }
            var chase = Object.FindAnyObjectByType<ChaseCamera>();
            Transform car = Object.FindAnyObjectByType<RaceManager>().Player.transform;
            yield return Run(1f);
            foreach (var (way, angle, name) in new[] { (Vector2.left, -90f, "left"), (Vector2.zero, 0f, "ahead"), (Vector2.right, 90f, "right"), (Vector2.down, 180f, "back"), (Vector2.up, 0f, "up"), (Vector2.zero, 0f, "ahead again") })
            {
                Push(way);
                yield return Run(.6f);
                float seen = Vector3.SignedAngle(Vector3.ProjectOnPlane(car.forward, Vector3.up), Vector3.ProjectOnPlane(chase.transform.forward, Vector3.up), Vector3.up);
                Debug.Log($"[Measure] look {name} ({(gamepad ? "pad" : "keys")}): view {seen:F0} degrees from the nose");
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(seen, angle)), 8f, name);
                if (gamepad && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null && way != Vector2.up) yield return HandlingTests.Shot("look_" + name.Replace(" ", "_"));
            }
        }

        [Test]
        public void LookQuartersHoldNearDiagonals()
        {
            Assert.AreEqual(0, ChaseCamera.QuarterOf(new Vector2(.3f, 0f), 0, .5f), "small wobble does nothing");
            Assert.AreEqual(90, ChaseCamera.QuarterOf(new Vector2(.9f, 0f), 0, .5f));
            Assert.AreEqual(90, ChaseCamera.QuarterOf(new Vector2(.7f, -.75f), 90, .5f), "stays right just past the diagonal");
            Assert.AreEqual(180, ChaseCamera.QuarterOf(new Vector2(.3f, -.9f), 90, .5f));
            Assert.AreEqual(180, ChaseCamera.QuarterOf(new Vector2(-.05f, -1f), 0, .5f));
            Assert.AreEqual(-90, ChaseCamera.QuarterOf(new Vector2(-1f, .1f), 0, .5f));
        }

        [UnityTest]
        public IEnumerator GamepadDrivesAndDrifts()
        {
            var pad = InputSystem.AddDevice<Gamepad>();
            device = pad;
            yield return Check(
                () => InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f }),
                () => InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f, leftStick = Vector2.left }),
                () => InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f, leftTrigger = 1f, leftStick = Vector2.left }),
                () => InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.North)),
                () => InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f }.WithButton(GamepadButton.South)));
        }

        static IEnumerator Check(System.Action go, System.Action left, System.Action leftBrake, System.Action reset, System.Action boost)
        {
            var car = FreeRoad.Player();
            yield return Run(0.3f);
            go();
            yield return Run(3f);
            Assert.Greater(car.Speed, 35f, "throttle");
            boost();
            yield return Run(0.2f);
            Assert.IsTrue(car.Boosting, "boost button");
            left();
            yield return Run(0.2f);
            Assert.IsFalse(car.Boosting, "boost stops on release");
            Assert.Less(car.Steer, -0.5f, "steer left");
            Assert.IsFalse(car.Drift.IsDrifting, "drifts only after a brake tap");
            leftBrake();
            yield return null; yield return null;
            left();
            yield return Run(0.4f);
            Assert.IsTrue(car.Drift.IsDrifting, "brake tap starts a drift");
            int before = car.GetComponent<TrackRespawner>().RespawnCount;
            reset();
            yield return Run(0.1f);
            Assert.AreEqual(before + 1, car.GetComponent<TrackRespawner>().RespawnCount, "reset");
        }
    }
}
