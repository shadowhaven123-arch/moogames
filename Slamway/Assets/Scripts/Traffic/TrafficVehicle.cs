using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// One traffic vehicle. It glides along its lane until something hits it, then it is an ordinary
    /// physics object until TrafficManager takes it back.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
    public class TrafficVehicle : MonoBehaviour
    {
        public const int CruisingLayer = 9, WreckLayer = 10;

        [SerializeField] Transform[] wheels = new Transform[0];
        [SerializeField] float wheelRadius = 0.36f;
        [SerializeField] AudioClip engine;
        [Tooltip("Pitch of the engine, so two paint jobs of one model don't sound the same.")]
        [SerializeField] float engineTone = 1f;

        Rigidbody body;
        BoxCollider box;
        TrafficTuning tuning;
        Collider ghosted;
        float wheelTurn, laneCentre;

        public AudioClip Engine => engine;
        public float EngineTone => engineTone;
        public float Length => box.size.z;
        public float Width => box.size.x;
        public int PoolIndex { get; set; }
        public int Lane { get; private set; }
        /// <summary>1 with the player's direction, -1 against it.</summary>
        public int Direction { get; private set; }
        public float Distance { get; set; }
        /// <summary>Metres right of the road's centre.</summary>
        public float Offset { get; set; }
        /// <summary>The road it is on. Only wrecks, and vehicles caught on a road that has been replaced, are ever off the main one.</summary>
        public int Route { get; private set; }
        public float Speed { get; set; }
        public bool Wrecked { get; private set; }
        public float WreckTime { get; private set; }
        /// <summary>The car that knocked this vehicle loose.</summary>
        public CarController ThrownBy { get; private set; }

        // Near miss bookkeeping, owned by NearMissDetector.
        public bool Passing { get; set; }
        public float ClosestGap { get; set; }

        void Awake()
        {
            body = GetComponent<Rigidbody>();
            box = GetComponent<BoxCollider>();
        }

        public void Launch(TrackPath track, int lane, int direction, float distance, float offset, float speed, TrafficTuning newTuning)
        {
            Lane = lane;
            Direction = direction;
            Route = 0;
            Distance = distance;
            laneCentre = offset;
            Offset = LaneOn(track, distance);
            Speed = speed;
            tuning = newTuning;
            StopGhosting();
            Wrecked = Passing = false;
            ThrownBy = null;
            WreckTime = 0f;
            Pose(track, out Vector3 position, out Quaternion rotation);
            transform.SetPositionAndRotation(position, rotation);
            gameObject.SetActive(true);
            SetLayer(CruisingLayer);
            body.position = position;
            body.rotation = rotation;
            body.useGravity = false;
            body.linearVelocity = rotation * Vector3.forward * speed;
            body.angularVelocity = Vector3.zero;
        }

        /// <summary>The main road has moved, but this one carries on along the old way until it comes out of the end.</summary>
        public void StayOn(int route) => Route = route;

        /// <summary>Flattened where it stands by something falling on it.</summary>
        public void Crush()
        {
            Wrecked = true;
            Passing = false;
            body.useGravity = true;
            SetLayer(WreckLayer);
            body.linearVelocity = body.linearVelocity * 0.3f + Vector3.down * 3f;
        }

        float LaneOn(TrackPath track, float distance) => Mathf.Lerp(laneCentre, Mathf.Sign(laneCentre) * TrackPath.NarrowLane, track.Squeeze(distance, Route));

        public void Cruise(TrackPath track, float dt)
        {
            float stretch = Route > 0 ? 1f : Mathf.Max(0.5f, track.Stretch(Distance));
            Distance = Mathf.Repeat(Distance + Speed * Direction * dt / stretch, track.Length);
            if (Route > 0 && !track.OnBranch(Route, Distance)) Route = 0;
            Offset = LaneOn(track, Distance);
            Pose(track, out Vector3 position, out Quaternion rotation);
            // Moving by velocity means collisions feel the vehicle's real speed.
            body.linearVelocity = (position - body.position) / dt;
            (rotation * Quaternion.Inverse(body.rotation)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            body.angularVelocity = Mathf.Abs(angle) < 0.001f ? Vector3.zero : axis * (angle * Mathf.Deg2Rad / dt);
        }

        public void Tumble(TrackPath track, float dt)
        {
            WreckTime += dt;
            if (ghosted && WreckTime > 0.8f && !box.bounds.Intersects(ghosted.bounds)) StopGhosting();
            Distance = track.Project(body.position, out float offset, out int route);
            Offset = offset;
            Route = route;
            Speed = 0f;
        }

        void Pose(TrackPath track, out Vector3 position, out Quaternion rotation)
        {
            track.Sample(Distance, Offset, Route, out position, out rotation);
            // Point along the lane where it bends in or out.
            float drift = LaneOn(track, Distance + 5f) - LaneOn(track, Distance - 5f);
            if (drift != 0f) rotation *= Quaternion.Euler(0f, Mathf.Atan2(drift, 10f) * Mathf.Rad2Deg, 0f);
            if (Direction < 0) rotation *= Quaternion.Euler(0f, 180f, 0f);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (Wrecked || collision.contactCount == 0) return;
            Vector3 normal = collision.GetContact(0).normal;
            if (Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)) < tuning.knockSpeed) return;
            Wrecked = true;
            Passing = false;
            body.useGravity = true;
            SetLayer(WreckLayer);
            if (collision.gameObject.TryGetComponent(out CarController car)) Fling(car, collision, normal);
        }

        /// <summary>Throws this vehicle out of the player's way, so a hit costs speed but never blocks the road.</summary>
        void Fling(CarController car, Collision collision, Vector3 normal)
        {
            ThrownBy = car;
            // The car's own readings are from just before the hit.
            Vector3 heading = car.TravelDirection;
            float before = car.Speed;
            float severity = Mathf.Clamp01(Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal)) / 30f);
            float heavy = Mathf.InverseLerp(1500f, 5000f, body.mass);
            float keep = Mathf.Lerp(1f, Mathf.Lerp(tuning.keepSpeedLight, tuning.keepSpeedHeavy, heavy), severity);
            float now = Vector3.Dot(car.Body.linearVelocity, heading);
            car.Body.AddForce(heading * Mathf.Max(0f, before * keep - now), ForceMode.VelocityChange);

            Vector3 right = Vector3.Cross(Vector3.up, heading);
            float side = Vector3.Dot(body.position - car.Body.position, right) >= 0f ? 1f : -1f;
            float weight = Mathf.Lerp(1f, 0.55f, heavy);
            float along = Mathf.Max(Vector3.Dot(body.linearVelocity, heading), before * keep + 5f * severity);
            body.linearVelocity = heading * along + right * (side * tuning.flingSideways * weight * Mathf.Lerp(0.5f, 1f, severity))
                + Vector3.up * (tuning.flingUp * weight * severity);
            body.angularVelocity = (Vector3.up * side * Random.Range(1.5f, 3.5f) - heading * side * Random.Range(1f, 3.5f)) * weight * severity;

            // Ignore each other for a moment, or the two boxes lock together.
            ghosted = car.GetComponent<Collider>();
            Physics.IgnoreCollision(box, ghosted, true);
        }

        void StopGhosting()
        {
            if (!ghosted) return;
            Physics.IgnoreCollision(box, ghosted, false);
            ghosted = null;
        }

        void SetLayer(int layer) => gameObject.layer = layer;

        void Update()
        {
            wheelTurn = Mathf.Repeat(wheelTurn + Speed / wheelRadius * Mathf.Rad2Deg * Time.deltaTime, 360f);
            Quaternion spin = Quaternion.Euler(wheelTurn, 0f, 0f);
            foreach (Transform wheel in wheels) wheel.localRotation = spin;
        }
    }
}
