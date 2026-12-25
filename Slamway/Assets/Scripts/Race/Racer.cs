using System;
using UnityEngine;

namespace Slamway
{
    public enum WreckCause { Wall, Pillar, Traffic, Ledge, Slam, Wreckage, Rubble }

    /// <summary>
    /// One car in the race. Tracks progress, who hit it last, and whether it is wrecked. This is where a
    /// shove becomes a takedown.
    /// </summary>
    [DefaultExecutionOrder(-90)]
    [RequireComponent(typeof(CarController))]
    public class Racer : MonoBehaviour
    {
        const int WallLayer = 7;

        [SerializeField] string driverName = "YOU";
        [SerializeField] bool isPlayer;
        [SerializeField] bool canWreck = true;
        [SerializeField] TakedownTuning tuning;
        [SerializeField] CrashTuning crashTuning;
        [SerializeField] CarWreck wreck;
        [SerializeField] TrackPath track;
        [SerializeField] RaceManager race;
        [SerializeField] TrackRespawner respawner;
        [SerializeField] ParticleSystem wreckSmoke;
        [SerializeField] PhysicsMaterial drivingSurface, wreckSurface;

        BoxCollider box;
        RivalDriver mind;
        Vector3 boxSize, boxCentre, lastHit;
        float safeTimer;
        ImpactSparks sparks;
        float lastDistance, wreckTimer, ghostTimer, sinceSlam = 10f, sinceHit = 100f, stuckTimer, lostTimer;
        float returnSpeed = 40f, launchSpeed, pillarSide;
        bool counting;

        public bool CanWreck { get => canWreck; set => canWreck = value; }
        public string DriverName => driverName;
        public bool IsPlayer => isPlayer;
        public CarController Car { get; private set; }
        public Racer LastHitter { get; private set; }
        public bool IsWrecked { get; private set; }
        public bool IsGhost => ghostTimer > 0f;
        public float Distance { get; private set; }
        public float Offset { get; private set; }
        /// <summary>The road it is on: 0 is the main one, others are branches.</summary>
        public int Route { get; private set; }
        /// <summary>Metres raced since the start line. Negative on the grid.</summary>
        public float Progress { get; private set; }
        public int Takedowns { get; private set; }
        /// <summary>Times this car had to be put back because it was wedged.</summary>
        public int TimesStuck { get; private set; }
        bool BrakeChecking => mind && mind.BrakeChecking;

        /// <summary>Who hit this car, and how fast.</summary>
        public event Action<Racer, float> Slammed;
        /// <summary>This car, who gets the credit (may be nobody), and how.</summary>
        public event Action<Racer, Racer, WreckCause> Wrecked;
        public event Action Recovered;

        void Awake()
        {
            Car = GetComponent<CarController>();
            box = GetComponent<BoxCollider>();
            TryGetComponent(out mind);
            boxSize = box.size;
            boxCentre = box.center;
            sparks = GetComponent<ImpactSparks>();
        }

        /// <summary>Metres to another racer along the road, positive when they are ahead.</summary>
        public float GapTo(Racer other) => track.Gap(Distance, other.Distance);

        public void StartCounting(float startLine)
        {
            Locate();
            lastDistance = Distance;
            Progress = track.Gap(startLine, Distance);
            counting = true;
        }

        void Locate()
        {
            Distance = track.Project(Car.Body.position, out float offset, out int route);
            Offset = offset;
            Route = route;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            Locate();
            if (counting) Progress += track.Gap(lastDistance, Distance);
            lastDistance = Distance;
            sinceHit += dt;
            sinceSlam += dt;
            safeTimer -= dt;
            if (sinceHit > tuning.creditSeconds) LastHitter = null;

            if (IsWrecked)
            {
                if (launchSpeed > 0f && Offset * pillarSide > 2.7f)
                {
                    track.Sample(Distance, 0f, Route, out _, out Quaternion road);
                    Vector3 v = Quaternion.Inverse(road) * Car.Body.linearVelocity;
                    Car.Body.linearVelocity = road * new Vector3(v.x * 0.4f, v.y, launchSpeed);
                    launchSpeed = 0f;
                }
                // The crash system decides when the player comes back.
                if (!isPlayer && (wreckTimer -= dt) <= 0f) Recover();
                return;
            }
            if (ghostTimer > 0f && (ghostTimer -= dt) <= 0f)
            {
                // Stay a ghost until clear of everyone, or the cars would burst apart.
                if (race.Overlapping(this)) ghostTimer = 0.1f; else SetGhost(false);
            }

            track.Sample(Distance, 0f, Route, out Vector3 centre, out _);
            bool overEdge = Mathf.Abs(Offset) > track.HalfWidth + 1f && Car.Body.position.y < centre.y - 1f;
            if (overEdge && canWreck) { Wreck(LastHitter, WreckCause.Ledge); return; }

            if (WaitingAhead && -GapTo(race.Player) < 12f) WaitingAhead = false;
            // In Road Rage a rival left behind, or gone too far ahead, is no use to anyone, so it turns up again ahead.
            bool lost = race.RoadRage && !isPlayer && race.State == RaceState.Racing && !race.Player.IsWrecked
                && (GapTo(race.Player) > tuning.rageLostAt || -GapTo(race.Player) > tuning.rageAhead.y + 160f);
            lostTimer = lost ? lostTimer + dt : 0f;
            if (lostTimer > tuning.rageLostSeconds) { Rejoin(); return; }

            // A rival wedged against something gives up and rejoins.
            stuckTimer = !isPlayer && !Car.Locked && Car.Speed < 4f ? stuckTimer + dt : 0f;
            if (stuckTimer > 2.5f) { TimesStuck++; Rejoin(); }
        }

        void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0) return;
            Vector3 normal = collision.GetContact(0).normal;
            lastHit = collision.GetContact(0).point;
            if (collision.gameObject.TryGetComponent(out Racer other)) { Touch(other, normal, true); return; }
            float into = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));

            if (collision.gameObject.layer == WallLayer)
            {
                bool pillar = collision.collider.TryGetComponent(out Pillar _);
                if (into > WallLimit(pillar)) Crash(pillar ? WreckCause.Pillar : WreckCause.Wall);
            }
            else if (collision.gameObject.TryGetComponent(out TrafficVehicle vehicle))
            {
                // Knocking a truck into a rival counts too.
                if (vehicle.ThrownBy && vehicle.ThrownBy != Car && vehicle.ThrownBy.TryGetComponent(out Racer thrower)) SetHitter(thrower);
                if (into > (isPlayer ? PlayerTrafficLimit(vehicle) : TrafficLimit)) Crash(WreckCause.Traffic);
            }
        }

        // The player's limits are looser than the rivals', and looser still in a drift.
        float Forgiving => Car.Drift.IsDrifting ? crashTuning.driftForgiveness : 1f;

        float WallLimit(bool pillar)
        {
            if (!isPlayer) return LastHitter ? tuning.wallSpeed : tuning.soloWallSpeed;
            if (pillar) return crashTuning.pillarSpeed;
            return (LastHitter ? crashTuning.shovedWallSpeed : crashTuning.wallSpeed) * Forgiving;
        }

        /// <summary>Rubbing doors and clipping corners is fine. Driving squarely into something is not.</summary>
        float PlayerTrafficLimit(TrafficVehicle vehicle)
        {
            float apart = Mathf.Abs(Vector3.Dot(Car.Body.position - vehicle.transform.position, vehicle.transform.right));
            float overlap = ((boxSize.x + vehicle.Width) * 0.5f - apart) / Mathf.Min(boxSize.x, vehicle.Width);
            float square = Mathf.InverseLerp(crashTuning.trafficOverlap.x, crashTuning.trafficOverlap.y, overlap);
            return Mathf.Lerp(crashTuning.trafficClipSpeed, crashTuning.trafficSpeed * Forgiving, square);
        }

        float TrafficLimit => LastHitter ? tuning.trafficSpeed : tuning.soloTrafficSpeed;

        /// <summary>Nothing can wreck this car for a while.</summary>
        public void Protect(float seconds) => safeTimer = Mathf.Max(safeTimer, seconds);

        void OnCollisionStay(Collision collision)
        {
            // Holding someone against a wall keeps the credit alive.
            if (collision.contactCount > 0 && collision.gameObject.TryGetComponent(out Racer other)) Touch(other, collision.GetContact(0).normal, false);
        }

        void Touch(Racer other, Vector3 normal, bool fresh)
        {
            // A flying player wreck takes out anyone it lands on.
            if (other.IsWrecked && other.isPlayer && !IsWrecked && !IsGhost) { Wreck(other, WreckCause.Wreckage); return; }
            if (IsWrecked || other.IsWrecked || IsGhost || other.IsGhost) return;
            normal.y = 0f;
            normal.Normalize();
            // The contact normal is square to whichever car is angled, which would blame the wrong driver in a
            // side hit. So judge side hits straight across the road: whoever is moving sideways is attacking.
            track.Sample(Distance, 0f, Route, out _, out Quaternion road);
            Vector3 beside = Vector3.ProjectOnPlane(road * Vector3.right, Vector3.up).normalized;
            float facing = Vector3.Dot(normal, beside);
            if (Mathf.Abs(facing) > 0.6f) normal = beside * Mathf.Sign(facing);
            // The normal points at this car. Speeds are from just before the hit.
            float theirs = Vector3.Dot(other.Car.TravelDirection * other.Car.Speed, normal);
            float mine = Vector3.Dot(Car.TravelDirection * Car.Speed, -normal);
            float closing = theirs + mine;
            // Running into someone who slammed the brakes on is their doing, not yours.
            bool behind = Mathf.Abs(facing) <= 0.6f && GapTo(other) > 0f;
            bool checkedBy = other.BrakeChecking && behind;
            if (BrakeChecking && Mathf.Abs(facing) <= 0.6f && !behind) return;
            if (!checkedBy && theirs <= mine + 0.3f) return; // this car did the hitting
            if (!fresh) { if (theirs > 0.5f && LastHitter == other) sinceHit = 0f; return; }
            if (closing < tuning.slamSpeed) return;

            SetHitter(other);
            if (sinceSlam < 0.35f) return;
            sinceSlam = 0f;
            float shove = Mathf.Min(tuning.shoveMax, tuning.shoveBase + closing * tuning.shovePerSpeed);
            Vector3 across = Vector3.Cross(Vector3.up, Car.TravelDirection);
            // A hit from behind still knocks the car off line, away from the hitter.
            float sideways = Vector3.Dot(normal, across);
            float direction = Mathf.Abs(sideways) > 0.25f ? Mathf.Sign(sideways) : Offset >= other.Offset ? 1f : -1f;
            float now = Vector3.Dot(Car.Body.linearVelocity, across) * direction;
            Car.Body.AddForce(across * (direction * Mathf.Max(0f, shove - now)), ForceMode.VelocityChange);
            Car.Stagger(tuning.staggerSeconds * (isPlayer ? 0.55f : 1f));
            Slammed?.Invoke(other, closing);
            race.ReportSlam(other, this, closing);
            if (!isPlayer && closing > tuning.crushingSlam) Crash(WreckCause.Slam);
        }

        void SetHitter(Racer who)
        {
            LastHitter = who;
            sinceHit = 0f;
        }

        void Crash(WreckCause cause)
        {
            if (canWreck) Wreck(LastHitter, cause);
        }

        public void Wreck(Racer by, WreckCause cause)
        {
            if (IsWrecked || IsGhost || safeTimer > 0f) return;
            IsWrecked = true;
            wreckTimer = tuning.wreckSeconds;
            Car.Wrecked = true;
            Car.Drift.Cancel();
            if (respawner) respawner.enabled = false;
            box.sharedMaterial = wreckSurface;
            // Taller, so a car on its roof doesn't sink into the road.
            box.size = new Vector3(boxSize.x, 1.2f, boxSize.z * 0.9f);
            box.center = new Vector3(0f, 0.7f, 0f);
            if (sparks) sparks.IncludeRoad = true;
            if (wreckSmoke) wreckSmoke.Play();

            // Fling it back into view, spinning.
            track.Sample(Distance, 0f, Route, out _, out Quaternion road);
            Vector3 ahead = road * Vector3.forward;
            ahead *= Mathf.Sign(Vector3.Dot(ahead, Car.TravelDirection));
            Vector3 along = ahead * (Mathf.Max(Car.Speed, 30f) * 0.72f);
            float inward = -Mathf.Sign(Offset);
            Vector3 across = Vector3.Cross(Vector3.up, ahead);
            inward *= Vector3.Dot(across, road * Vector3.right) > 0f ? 1f : -1f;
            bool falling = cause == WreckCause.Ledge;
            Car.Body.linearVelocity = along + across * (falling ? -inward * 6f : inward * UnityEngine.Random.Range(2f, 5f)) + Vector3.up * (falling ? 0f : UnityEngine.Random.Range(5f, 8f));
            wreck.Break(cause == WreckCause.Ledge ? transform.position : lastHit);
            Car.Body.angularVelocity = Car.TravelDirection * (-inward * UnityEngine.Random.Range(5f, 9f)) + Vector3.up * UnityEngine.Random.Range(-4f, 4f)
                + across * UnityEngine.Random.Range(0f, 4f);

            launchSpeed = 0f;
            if (cause == WreckCause.Pillar)
            {
                // Bounce off and swing round the pillar first, then carry on down the road.
                launchSpeed = along.magnitude * 0.8f;
                pillarSide = Offset >= 0f ? 1f : -1f;
                Vector3 right = road * Vector3.right;
                Car.Body.linearVelocity = ahead * -4f + right * (pillarSide * 13f) + Vector3.up * 9f;
            }

            if (by) by.Takedowns++;
            Wrecked?.Invoke(this, by, cause);
            race.ReportWreck(this, by, cause);
        }

        /// <summary>Puts the wrecked player back on the road straight away.</summary>
        public void ComeBack(float speed)
        {
            if (!IsWrecked) return;
            returnSpeed = speed;
            Recover();
        }

        void Recover()
        {
            IsWrecked = false;
            Car.Wrecked = false;
            box.sharedMaterial = drivingSurface;
            box.size = boxSize;
            box.center = boxCentre;
            wreck.Restore();
            if (sparks) sparks.IncludeRoad = false;
            if (wreckSmoke) wreckSmoke.Stop();
            if (respawner) respawner.enabled = true;
            LastHitter = null;
            Rejoin();
            Recovered?.Invoke();
        }

        /// <summary>Back on the road at speed, out of the player's sight if they are close by.</summary>
        void Rejoin()
        {
            stuckTimer = lostTimer = 0f;
            float place = Distance;
            bool rage = race.RoadRage && !isPlayer && race.State == RaceState.Racing;
            if (rage) place = SpotAhead();
            else if (!isPlayer)
            {
                float fromPlayer = GapTo(race.Player);
                if (Mathf.Abs(fromPlayer) < 90f) place = race.Player.Distance - 45f - UnityEngine.Random.Range(0f, 15f);
                // Left for dead: back in the hunt, still behind and out of sight.
                else if (fromPlayer > 0f) place = race.Player.Distance - 90f - UnityEngine.Random.Range(0f, 35f);
            }
            float lane = race.ClearLane(this, place);
            track.Sample(place, lane, out Vector3 position, out Quaternion rotation);
            Car.Teleport(position + Vector3.up * 0.1f, rotation, isPlayer ? returnSpeed : Mathf.Max(45f, race.Player.Car.Speed * (rage ? tuning.rageReturnPace : 0.95f)));
            Locate();
            ghostTimer = isPlayer ? crashTuning.safeSeconds : tuning.ghostSeconds; // the player pulls away from a standstill
            SetGhost(true);
        }

        /// <summary>Up the road from the player, behind a bend or a building if there is one, and clear of the other rivals.</summary>
        float SpotAhead()
        {
            Vector3 eye = Camera.main ? Camera.main.transform.position : race.Player.transform.position + Vector3.up * 2f;
            float best = 0f, bestScore = float.MinValue;
            for (float ahead = tuning.rageAhead.x; ahead <= tuning.rageAhead.y; ahead += 20f)
            {
                float place = race.Player.Distance + ahead;
                track.Sample(place, 0f, out Vector3 at, out _);
                bool hidden = Physics.Linecast(eye, at + Vector3.up * 1.2f, 1 << WallLayer | 1 << 6);
                float score = (hidden ? 200f : 0f) + (hidden ? -ahead : ahead) * 0.2f + UnityEngine.Random.Range(0f, 12f);
                foreach (Racer other in race.Racers)
                    if (other != this && !other.isPlayer && !other.IsWrecked && Mathf.Abs(track.Gap(place, other.Distance)) < 45f) score -= 120f;
                if (score > bestScore) { bestScore = score; best = place; }
            }
            CameBackAhead++;
            WaitingAhead = true;
            return best;
        }

        /// <summary>Times this car came back up the road, for Road Rage.</summary>
        public int CameBackAhead { get; private set; }
        /// <summary>Back up the road and easing off until the player has caught up.</summary>
        public bool WaitingAhead { get; private set; }

        void Blink()
        {
            // Rivals can't touch a flickering car.
            bool show = !IsGhost || Mathf.Repeat(Time.time * 9f, 1f) > 0.35f;
            if (show == shown) return;
            shown = show;
            foreach (Renderer part in looks) part.enabled = show;
        }

        bool shown = true;
        Renderer[] looks;

        void Start() => looks = wreck.CleanModel.GetComponentsInChildren<Renderer>(true);
        void Update() => Blink();

        void SetGhost(bool on) => race.IgnoreOthers(this, box, on);
        public Collider Box => box;
    }
}
