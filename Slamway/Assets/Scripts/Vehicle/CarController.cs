using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Arcade driving. Instead of simulating tyres, it steers two things directly: which way the car is
    /// travelling and which way the nose points. That keeps drifts steady and makes spinning out rare.
    /// </summary>
    [DefaultExecutionOrder(-100)] // ready before the HUD, camera and effects look for it
    [RequireComponent(typeof(Rigidbody), typeof(RaycastSuspension), typeof(DriftController))]
    public class CarController : MonoBehaviour
    {
        [SerializeField] CarTuning tuning;
        [SerializeField] CarInputSource input;
        [SerializeField] Vector3 centreOfMass = new Vector3(0f, 0.35f, 0f);

        float wallYaw, staggerTimer;

        public CarTuning Tuning => tuning;
        public CarInputSource Input { get => input; set => input = value; }
        public Rigidbody Body { get; private set; }
        public RaycastSuspension Suspension { get; private set; }
        public DriftController Drift { get; private set; }
        public float Steer { get; private set; }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        /// <summary>Set by BoostSystem.</summary>
        public bool Boosting { get; set; }
        /// <summary>Multiplies engine power and top speed. Rivals use it to stay near the player.</summary>
        public float SpeedScale { get; set; } = 1f;
        /// <summary>Held on the start line.</summary>
        public bool Locked { get; set; }
        /// <summary>Out of control: no engine, steering or springs.</summary>
        public bool Wrecked { get; set; }
        public bool Staggered => staggerTimer > 0f;
        /// <summary>Speed along the ground in m/s, always positive.</summary>
        public float Speed { get; private set; }
        public float ForwardSpeed { get; private set; }
        /// <summary>Degrees between travel and nose. Positive means the nose points right of travel.</summary>
        public float SlipAngle { get; private set; }
        public Vector3 TravelDirection { get; private set; } = Vector3.forward;

        void Awake()
        {
            Body = GetComponent<Rigidbody>();
            Suspension = GetComponent<RaycastSuspension>();
            Drift = GetComponent<DriftController>();
            Body.centerOfMass = centreOfMass;
            Body.maxAngularVelocity = 12f;
            TravelDirection = transform.forward;
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            staggerTimer -= dt;
            if (Wrecked)
            {
                Speed = Body.linearVelocity.magnitude;
                ForwardSpeed = SlipAngle = 0f;
                Body.AddForce(Vector3.down * tuning.extraGravity, ForceMode.Acceleration);
                return;
            }
            Suspension.Step(Body, tuning);

            bool grounded = Suspension.Grounded;
            Vector3 up = grounded ? Suspension.GroundNormal : Vector3.up;
            Vector3 forward = Vector3.ProjectOnPlane(Body.rotation * Vector3.forward, up).normalized;
            Vector3 travel = Vector3.ProjectOnPlane(Body.linearVelocity, up);

            Speed = travel.magnitude;
            ForwardSpeed = Vector3.Dot(travel, forward);
            if (Speed > 1f) TravelDirection = travel / Speed;
            SlipAngle = Speed > 3f ? Vector3.SignedAngle(travel, forward, up) : 0f;

            ReadInput(dt, out bool brakeTapped);
            Drift.Step(tuning, dt, Steer, Throttle, brakeTapped, Speed, SlipAngle, grounded, CornerScale, Steer * GripTurnRate(Speed));

            Body.AddForce(Vector3.down * tuning.extraGravity, ForceMode.Acceleration);
            if (grounded)
            {
                float load = Mathf.Clamp01(Speed / tuning.topSpeed);
                Body.AddForce(-up * (tuning.downforce * load), ForceMode.Acceleration);
                DriveOnGround(up, forward, travel);
            }
            else
            {
                DriveInAir();
            }
            wallYaw = 0f;
        }

        void ReadInput(float dt, out bool brakeTapped)
        {
            float wanted = input ? Mathf.Clamp(input.Steer, -1f, 1f) : 0f;
            Throttle = input ? input.Throttle : 0f;
            Brake = input ? input.Brake : 0f;
            brakeTapped = input && input.ConsumeBrakeTap();
            if (Locked) { wanted = Throttle = Brake = 0f; brakeTapped = false; }
            if (Staggered) { wanted *= 0.3f; brakeTapped = false; }
            bool returning = Mathf.Abs(wanted) < Mathf.Abs(Steer) || wanted * Steer < 0f;
            Steer = Mathf.MoveTowards(Steer, wanted, (Drift.IsDrifting ? tuning.driftSteerSpeed : returning ? tuning.steerReturnSpeed : tuning.steerSpeed) * dt);
        }

        void DriveOnGround(Vector3 up, Vector3 forward, Vector3 travel)
        {
            // Sideways or backwards at speed, which only a hit can cause.
            bool knocked = ForwardSpeed < 3f && Speed > tuning.reverseSpeed + 2f;
            float yawRate, sideways;
            Vector3 sideAxis;

            if (knocked)
            {
                // Swing the nose round the short way until it faces travel again.
                yawRate = -Mathf.Sign(SlipAngle) * tuning.spinRecoveryRate;
                sideAxis = Vector3.Cross(up, forward);
                sideways = 0f;
            }
            else if (ForwardSpeed < 3f)
            {
                yawRate = Steer * GripTurnRate(Mathf.Abs(ForwardSpeed)) * (ForwardSpeed < -0.2f ? -1f : 1f);
                sideAxis = Vector3.Cross(up, forward);
                sideways = SidewaysGrip(Vector3.Dot(travel, sideAxis));
            }
            else
            {
                bool drifting = Drift.IsDrifting;
                float turn = drifting ? Drift.TurnRate : Steer * GripTurnRate(Speed);
                yawRate = turn + (Drift.TargetAngle - SlipAngle) * Mathf.Deg2Rad * (drifting ? tuning.driftSlipCorrection : tuning.slipCorrection);

                // First bend the direction of travel, then use grip to remove any slide left over.
                sideAxis = Vector3.Cross(up, TravelDirection);
                float slide = -Speed * Mathf.Sin(SlipAngle * Mathf.Deg2Rad);
                sideways = turn * Speed + SidewaysGrip(slide) * Drift.GripBlend;
            }

            Body.AddForce(sideAxis * sideways, ForceMode.Acceleration);
            // While knocked round the engine would push against travel and waste the speed.
            if (!knocked) Body.AddForce(EngineAcceleration(forward), ForceMode.Acceleration);
            bool parked = Speed < 1f && Throttle < 0.01f && Brake < 0.01f;
            if (parked) Body.AddForce(-travel * 20f, ForceMode.Acceleration);
            TurnToward(up, yawRate + wallYaw);
        }

        /// <summary>Extra cornering above the normal top speed, so boosting never makes a bend impossible.</summary>
        public float CornerScale
        {
            get { float over = Mathf.Max(1f, Speed / tuning.topSpeed); return over * over; }
        }

        float GripTurnRate(float speed)
        {
            float byRadius = speed / tuning.minTurnRadius;
            float byGrip = tuning.cornerAcceleration * CornerScale / Mathf.Max(speed, 1f);
            return Mathf.Min(byRadius, byGrip, tuning.maxTurnRate);
        }

        float SidewaysGrip(float slide) =>
            (Staggered ? 0.1f : 1f) * Mathf.Clamp(-slide * tuning.grip, -tuning.maxGripAcceleration * CornerScale, tuning.maxGripAcceleration * CornerScale);

        Vector3 EngineAcceleration(Vector3 forward)
        {
            bool drifting = Drift.IsDrifting;
            // Push along travel in a drift, so holding a big angle doesn't kill speed.
            Vector3 direction = drifting ? TravelDirection : forward;
            float speed = drifting ? Speed : ForwardSpeed;
            float result = 0f;

            float top = tuning.topSpeed * SpeedScale;
            if (Boosting)
            {
                float left = 1f - Mathf.Pow(Mathf.Clamp01(speed / (tuning.boostTopSpeed * SpeedScale)), tuning.powerCurve * 2f);
                result += (tuning.launchAcceleration * 0.5f + tuning.boostAcceleration) * left;
            }
            else if (speed > top)
            {
                result -= tuning.overspeedDrag;
            }
            else if (Throttle > 0.01f)
            {
                float left = 1f - Mathf.Pow(Mathf.Clamp01(speed / top), tuning.powerCurve);
                result += Throttle * tuning.launchAcceleration * SpeedScale * left;
            }
            else if (Mathf.Abs(speed) > 0.2f && Brake < 0.01f)
            {
                result -= Mathf.Sign(speed) * tuning.coastDeceleration;
            }

            if (Brake > 0.01f)
            {
                if (speed > 1f)
                {
                    // The tap that starts a drift must not feel like hitting the brakes.
                    float bite = drifting ? Mathf.InverseLerp(0.3f, 0.8f, Drift.Duration) * 0.5f : 1f;
                    result -= Brake * tuning.brakeDeceleration * bite;
                }
                else if (Throttle < 0.01f && speed > -tuning.reverseSpeed)
                {
                    result -= Brake * tuning.reverseAcceleration;
                }
            }

            if (drifting) result -= tuning.driftDrag * Mathf.Clamp01(Mathf.Abs(SlipAngle) / tuning.driftAngleIn);
            return direction * result;
        }

        void TurnToward(Vector3 up, float yawRate)
        {
            float most = Drift.IsDrifting ? tuning.driftMaxYawRate : tuning.maxYawRate;
            yawRate = Mathf.Clamp(yawRate, -most, most);
            Vector3 spin = Body.angularVelocity;
            float yaw = Vector3.Dot(spin, up);
            Vector3 tumble = spin - up * yaw;
            Body.AddTorque(up * ((yawRate - yaw) * (Drift.IsDrifting ? tuning.driftYawResponse : tuning.yawResponse)) - tumble * 3f, ForceMode.Acceleration);
        }

        void DriveInAir()
        {
            Vector3 spin = Body.angularVelocity;
            Vector3 carUp = Body.rotation * Vector3.up;
            Vector3 level = Vector3.Cross(carUp, Vector3.up) * tuning.airLevelling;
            Vector3 tumble = spin - Vector3.up * spin.y;
            float yaw = Steer * tuning.airYawRate - spin.y;
            Body.AddTorque(level - tumble * tuning.airLevellingDamping + Vector3.up * (yaw * 4f), ForceMode.Acceleration);
        }

        /// <summary>Extra turn for the next physics step, used by wall scrapes.</summary>
        public void AddWallYaw(float radiansPerSecond) => wallYaw = radiansPerSecond;

        /// <summary>Knocks away most grip and steering for a moment.</summary>
        public void Stagger(float seconds) => staggerTimer = Mathf.Max(staggerTimer, seconds);

        public void Teleport(Vector3 position, Quaternion rotation, float speed)
        {
            Drift.Cancel();
            transform.SetPositionAndRotation(position, rotation);
            Body.position = position;
            Body.rotation = rotation;
            Body.linearVelocity = rotation * Vector3.forward * speed;
            Body.angularVelocity = Vector3.zero;
            TravelDirection = rotation * Vector3.forward;
            Speed = ForwardSpeed = speed;
            Steer = SlipAngle = 0f;
            staggerTimer = 0f;
        }
    }
}
