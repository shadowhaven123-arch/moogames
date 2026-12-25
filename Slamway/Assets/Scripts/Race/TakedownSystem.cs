using System;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Slamway
{
    /// <summary>
    /// Rewards the player's slams and takedowns, and runs the slow-motion shot. The car drives itself
    /// during the shot and for a moment after, so control always comes back somewhere safe.
    /// </summary>
    public class TakedownSystem : MonoBehaviour
    {
        enum Phase { None, Watching, HandingBack }

        [SerializeField] TakedownTuning tuning;
        [SerializeField] RaceManager race;
        [SerializeField] BoostSystem boost;
        [SerializeField] RoadDriver autopilot;
        [SerializeField] CinemachineCamera shot;
        [SerializeField] ChaseCamera chase;
        [SerializeField] TrackPath track;

        Phase phase;
        float timer, cooldown, slamTimer;
        CarInputSource driver;
        Racer victim, lastAttacker;
        Vector3 eyeOffset;

        public bool InShot => phase == Phase.Watching;
        public bool CarDrivesItself => phase != Phase.None;
        public int Takedowns { get; private set; }
        /// <summary>The Road Rage record on this map before this go.</summary>
        public int Best { get; private set; }
        public bool NewBest => race.RoadRage && Takedowns > Best;

        /// <summary>Victim, how, and whether it was payback.</summary>
        public event Action<Racer, WreckCause, bool> TakenDown;
        /// <summary>The player slammed someone, at this speed.</summary>
        public event Action<Racer, float> Slammed;
        /// <summary>Someone slammed the player.</summary>
        public event Action<Racer, float> SlammedBy;

        void Start() => Best = GameChoice.BestRage(SceneManager.GetActiveScene().name);

        void OnEnable() { race.Slam += OnSlam; race.Wreck += OnWreck; }

        void OnDisable()
        {
            race.Slam -= OnSlam;
            race.Wreck -= OnWreck;
            if (phase != Phase.None) HandBack();
            SlowMotion.Reset();
        }

        void OnSlam(Racer hitter, Racer victimOfSlam, float speed)
        {
            if (hitter == race.Player)
            {
                if (slamTimer <= 0f) boost.Award(BoostSource.Slam, tuning.slamBoost);
                slamTimer = 0.6f;
                Slammed?.Invoke(victimOfSlam, speed);
            }
            else if (victimOfSlam == race.Player)
            {
                lastAttacker = hitter;
                SlammedBy?.Invoke(hitter, speed);
            }
        }

        void OnWreck(Racer wrecked, Racer by, WreckCause cause)
        {
            if (by != race.Player || race.State != RaceState.Racing) return;
            Takedowns++;
            if (NewBest) GameChoice.SaveRage(SceneManager.GetActiveScene().name, Takedowns);
            boost.GrowBar(tuning.barGrowth, tuning.biggestBar);
            boost.Refill();
            bool payback = wrecked == lastAttacker;
            if (payback) lastAttacker = null;
            TakenDown?.Invoke(wrecked, cause, payback);
            if (phase == Phase.None && cooldown <= 0f && !race.Player.IsWrecked) BeginShot(wrecked);
        }

        void BeginShot(Racer who)
        {
            phase = Phase.Watching;
            race.Player.Protect(0.8f);
            timer = tuning.shotSeconds;
            victim = who;
            driver = race.Player.Car.Input;
            autopilot.enabled = true;
            autopilot.TakeOver();
            race.Player.Car.Input = autopilot;
            SlowMotion.Set(tuning.slowMotion);

            // Stand on the road side of the wreck and a little ahead, looking back at it.
            track.Sample(who.Distance, 0f, who.Route, out _, out Quaternion road);
            float inward = who.Offset >= 0f ? -1f : 1f;
            eyeOffset = road * new Vector3(inward * 6.5f, 2.8f, 9.5f);
            PlaceShot();
            shot.Priority = 100;
        }

        void PlaceShot()
        {
            Vector3 subject = victim.Car.transform.position;
            Vector3 eye = subject + eyeOffset;
            // Never below the road, even if the wreck goes over the edge.
            float place = track.Project(new Vector3(eye.x, subject.y, eye.z), out float side, out int route), edge = track.HalfWidthAt(place, route) - 1f;
            track.Sample(place, Mathf.Clamp(side, -edge, edge), route, out Vector3 ground, out _);
            eye = new Vector3(ground.x, Mathf.Max(ground.y + 1.4f, eye.y), ground.z);
            shot.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(subject + Vector3.up * 0.5f - eye));
        }

        void LateUpdate()
        {
            float dt = SlowMotion.RealDelta;
            cooldown -= dt;
            slamTimer -= dt;
            if (phase == Phase.None) return;
            race.Player.Protect(0.8f); // the car drives itself, so a crash now would be unfair
            timer -= dt;
            if (phase == Phase.Watching)
            {
                if (timer > 0f) { PlaceShot(); return; }
                shot.Priority = -1;
                chase.Snap();
                SlowMotion.Reset();
                phase = Phase.HandingBack;
                timer = tuning.handBackSeconds;
                cooldown = tuning.shotCooldown;
            }
            else if (timer <= 0f) HandBack();
        }

        void HandBack()
        {
            phase = Phase.None;
            shot.Priority = -1;
            if (race.Player && race.State != RaceState.Finished)
            {
                autopilot.enabled = false;
                driver.ConsumeBrakeTap(); // forget anything pressed during the shot
                race.Player.Car.Input = driver;
            }
        }
    }
}
