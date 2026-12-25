using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Slamway
{
    public enum RaceState { Countdown, Racing, Finished, FreeDrive }

    /// <summary>Lines everyone up, counts laps and positions, and passes on slams and wrecks.</summary>
    [DefaultExecutionOrder(-80)]
    public class RaceManager : MonoBehaviour
    {
        [SerializeField] TrackPath track;
        [SerializeField] TrafficManager traffic;
        [SerializeField] Racer player;
        [SerializeField] Racer[] racers = new Racer[0];
        [SerializeField] PlayerCarInput playerInput;
        [SerializeField] RoadDriver autopilot;
        [SerializeField] int laps = 3;
        [Tooltip("Road Rage ends when the player has crashed this often.")]
        [SerializeField] int crashLimit = 5;
        [SerializeField] float countdownSeconds = 3f;
        [Tooltip("The opening shot of the front of the car, then the swing round behind it.")]
        [SerializeField] float frontSeconds = 3f, swingSeconds = 1.5f;
        [Tooltip("Everyone is already doing this, in m/s, as the race opens.")]
        [SerializeField] float rollingSpeed = 38f;
        [Tooltip("Where the start line is, metres round the track.")]
        [SerializeField] float startLine = 90f;

        readonly List<Racer> order = new List<Racer>();
        float goTimer = 1f;
        int lastCount = 99, lastLap;
        bool standing;
        CarInputSource driver;
        (Vector3 Position, Quaternion Rotation)[] grid;

        public RaceState State { get; private set; } = RaceState.Countdown;
        public IReadOnlyList<Racer> Racers => racers;
        public Racer Player => player;
        public int Laps => laps;
        /// <summary>No laps and no finishing place: it goes on until the player runs out of crashes.</summary>
        public bool RoadRage { get; private set; }
        public int CrashLimit => crashLimit;
        public int Crashes { get; private set; }
        public int CrashesLeft => Mathf.Max(0, crashLimit - Crashes);
        public int PlayerLapsDone => Mathf.Max(0, Mathf.FloorToInt(player.Progress / track.Length));
        public int PlayerLap => RoadRage ? PlayerLapsDone + 1 : Mathf.Clamp(PlayerLapsDone + 1, 1, laps);
        /// <summary>True once the player is this many metres into the last lap.</summary>
        public bool OnLastLap(float metresIn) => !RoadRage && player.Progress >= (laps - 1) * track.Length + metresIn;
        public int PlayerPosition { get; private set; } = 1;
        public float RaceTime { get; private set; }
        /// <summary>Seconds until go. Longer than CountdownSeconds during the opening shot.</summary>
        public float CountdownLeft { get; private set; }
        public float CountdownSeconds => countdownSeconds;
        public float FrontSeconds => frontSeconds;
        public float SwingSeconds => swingSeconds;
        /// <summary>True while the cars drive themselves up to the line.</summary>
        public bool Rolling { get; private set; }
        /// <summary>True while the camera is still in front of the car or on its way round.</summary>
        public bool Opening => Rolling && CountdownLeft > countdownSeconds;

        /// <summary>3, 2, 1, then 0 for go.</summary>
        public event Action<int> Counted;
        public event Action<int> LapStarted;
        /// <summary>The player's finishing position.</summary>
        public event Action<int> Finished;
        /// <summary>Hitter, victim, speed.</summary>
        public event Action<Racer, Racer, float> Slam;
        /// <summary>Victim, who did it (may be nobody), how.</summary>
        public event Action<Racer, Racer, WreckCause> Wreck;

        void Awake() { SlowMotion.Reset(); RoadRage = GameChoice.RoadRage; }

        void Start()
        {
            if (State == RaceState.FreeDrive) return;
            order.AddRange(racers);
            grid = new (Vector3, Quaternion)[racers.Length];
            for (int i = 0; i < racers.Length; i++) grid[i] = (racers[i].transform.position, racers[i].transform.rotation);
            driver = player.Car.Input;
            if (standing) StandingStart(); else RollUp();
            SortOrder();
        }

        /// <summary>Moves the grid back down the road, so everyone reaches the line at speed just as the race goes.</summary>
        void RollUp()
        {
            Rolling = true;
            CountdownLeft = frontSeconds + swingSeconds + countdownSeconds;
            traffic.StartRoom = 330f;
            float back = track.Project(player.transform.position, out _) - (startLine - rollingSpeed * CountdownLeft);
            foreach (Racer racer in racers)
            {
                float place = track.Project(racer.transform.position, out float lane) - back;
                track.Sample(place, lane, out Vector3 position, out Quaternion rotation);
                racer.Car.Teleport(position + Vector3.up * 0.05f, rotation, rollingSpeed);
                racer.StartCounting(startLine);
                RoadDriver wheel = racer == player ? autopilot : racer.GetComponent<RoadDriver>();
                wheel.enabled = true;
                wheel.HoldFormation(lane, rollingSpeed);
                if (racer.TryGetComponent(out TrackRespawner respawner)) respawner.Held = true;
            }
            player.Car.Input = autopilot;
        }

        void HandOver()
        {
            if (!Rolling) return;
            Rolling = false;
            traffic.StartRoom = 0f;
            foreach (Racer racer in racers)
            {
                (racer == player ? autopilot : racer.GetComponent<RoadDriver>()).EndFormation();
                if (racer.TryGetComponent(out TrackRespawner respawner)) respawner.Held = false;
            }
            autopilot.enabled = false;
            if (player.Car.Input != autopilot) return;
            driver.ConsumeBrakeTap(); // forget anything pressed during the countdown
            player.Car.Input = driver;
        }

        /// <summary>Back to the marked grid places, standing still.</summary>
        void LineUp()
        {
            if (!Rolling) return;
            HandOver();
            for (int i = 0; i < racers.Length; i++)
            {
                racers[i].Car.Teleport(grid[i].Position, grid[i].Rotation, 0f);
                racers[i].StartCounting(startLine);
            }
            traffic.Refill();
        }

        /// <summary>A short start from standstill, with no opening shot. Used by tests.</summary>
        public void StandingStart()
        {
            standing = true;
            if (grid == null) return; // Start will come back here
            if (Rolling) LineUp(); else foreach (Racer racer in racers) racer.StartCounting(startLine);
            CountdownLeft = countdownSeconds;
            foreach (Racer racer in racers) racer.Car.Locked = true;
        }

        void SortOrder()
        {
            order.Sort((a, b) => b.Progress.CompareTo(a.Progress));
            PlayerPosition = order.IndexOf(player) + 1;
        }

        void OnEnable() { if (playerInput) playerInput.ResetPressed += OnReset; }
        void OnDisable() { if (playerInput) playerInput.ResetPressed -= OnReset; }

        void OnReset()
        {
            if (State == RaceState.Finished && goTimer <= 0f) SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>Switches off the race and the rivals, leaving an open road. Used for practice and tests.</summary>
        public void FreeDrive()
        {
            State = RaceState.FreeDrive;
            LineUp();
            foreach (Racer racer in racers)
            {
                racer.Car.Locked = false;
                if (racer != player) racer.gameObject.SetActive(false);
            }
        }

        void Update() { if (State == RaceState.Finished) goTimer -= Time.unscaledDeltaTime; }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            if (State == RaceState.Countdown)
            {
                CountdownLeft -= dt;
                if (Rolling) foreach (Racer racer in racers) racer.Protect(0.5f); // nobody is steering yet
                int count = Mathf.CeilToInt(CountdownLeft);
                if (count <= countdownSeconds && count != lastCount) { lastCount = count; Counted?.Invoke(Mathf.Max(0, count)); }
                if (CountdownLeft > 0f) return;
                State = RaceState.Racing;
                foreach (Racer racer in racers) racer.Car.Locked = false;
                HandOver();
                return;
            }
            if (State != RaceState.Racing) return;

            RaceTime += dt;
            SortOrder();
            if (RoadRage) return;
            int lap = PlayerLapsDone;
            if (lap > lastLap)
            {
                lastLap = lap;
                if (lap >= laps) Finish(); else LapStarted?.Invoke(lap + 1);
            }
        }

        void Finish()
        {
            State = RaceState.Finished;
            player.CanWreck = false;
            goTimer = 1f;
            // The car cruises on by itself behind the results.
            autopilot.enabled = true;
            autopilot.TakeOver();
            player.Car.Input = autopilot;
            Finished?.Invoke(PlayerPosition);
        }

        public void ReportSlam(Racer hitter, Racer victim, float speed) => Slam?.Invoke(hitter, victim, speed);
        public void ReportWreck(Racer victim, Racer by, WreckCause cause)
        {
            if (victim == player && State == RaceState.Racing) Crashes++;
            Wreck?.Invoke(victim, by, cause);
        }

        /// <summary>The player's crash is over. The last one still gets to take somebody with it.</summary>
        public void PlayerCameBack()
        {
            if (RoadRage && State == RaceState.Racing && CrashesLeft == 0) Finish();
        }

        /// <summary>Race time of the last attack on the player. Rivals take turns.</summary>
        public float LastAttackOnPlayer { get; set; } = -100f;

        /// <summary>A lane on the right with nobody in it near a point on the road.</summary>
        public float ClearLane(Racer self, float place)
        {
            float best = 5.625f, bestRoom = -1f;
            foreach (float lane in new[] { 5.625f, 9.375f, 1.875f })
            {
                if (lane > track.HalfWidthAt(place) - 1.3f) continue; // that would be in the wall
                float room = 100f;
                foreach (TrafficVehicle v in traffic.Active)
                    if (v.Route == 0 && Mathf.Abs(v.Offset - lane) < 2.5f) room = Mathf.Min(room, Mathf.Abs(track.Gap(place, v.Distance)));
                foreach (Racer r in racers)
                    if (r != self && r.gameObject.activeSelf && r.Route == 0 && Mathf.Abs(r.Offset - lane) < 2.2f) room = Mathf.Min(room, Mathf.Abs(track.Gap(place, r.Distance)));
                if (room > bestRoom + 5f) { bestRoom = room; best = lane; }
            }
            return best;
        }

        public bool Overlapping(Racer self)
        {
            foreach (Racer other in racers)
                if (other != self && other.gameObject.activeSelf && other.Box.bounds.Intersects(self.Box.bounds)) return true;
            return false;
        }

        public void IgnoreOthers(Racer self, Collider box, bool ignore)
        {
            foreach (Racer other in racers)
                if (other != self && other.Box) Physics.IgnoreCollision(box, other.Box, ignore);
        }
    }
}
