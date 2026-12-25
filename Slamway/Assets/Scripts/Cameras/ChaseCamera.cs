using Unity.Cinemachine;
using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Moves a CinemachineCamera behind the car. Cinemachine still owns the real camera, so takedown and
    /// crash shots can blend in later just by raising their priority.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CinemachineCamera))]
    public class ChaseCamera : MonoBehaviour
    {
        [SerializeField] CameraTuning tuning;
        [SerializeField] CarController car;
        [SerializeField] TrackRespawner respawner;
        [SerializeField] ParticleSystem streaks;
        [SerializeField] CarInputSource looker;
        [SerializeField] LayerMask walls;

        CinemachineCamera view;
        float yaw, pitch, height, fov, lean, boost, around, room = 100f, staged, jolt;

        /// <summary>Whose look stick turns the view. Tests swap in their own.</summary>
        public CarInputSource Looker { get => looker; set => looker = value; }
        /// <summary>Which quarter is being looked at, in degrees from ahead: 0, 90, 180 or -90.</summary>
        public int Quarter { get; private set; }

        /// <summary>For the race start: looks from this angle, 180 being in front of the car, and from close by when close is 1.</summary>
        public void Stage(float angle, float close) { around = angle; staged = close; }

        /// <summary>Shakes the view for a moment, 0 to 1.</summary>
        public void Shake(float amount) => jolt = Mathf.Max(jolt, amount);

        void Awake() => view = GetComponent<CinemachineCamera>();

        void OnEnable()
        {
            if (respawner) respawner.Respawned += Snap;
            Snap();
        }

        void OnDisable() { if (respawner) respawner.Respawned -= Snap; }

        public void Snap()
        {
            Vector3 forward = car.transform.forward;
            yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
            pitch = SlopeOf(forward);
            height = car.transform.position.y;
            float speed01 = Mathf.Clamp01(car.Speed / car.Tuning.topSpeed);
            fov = Mathf.Lerp(tuning.fov, tuning.fovAtSpeed, speed01 * speed01);
            lean = boost = 0f;
            Quarter = looker ? QuarterOf(looker.Look, Quarter, tuning.lookPush) : 0;
            around = Quarter;
            room = 100f;
        }

        /// <summary>Turns a stick position into one of four views. Near a diagonal it stays with the one it had.</summary>
        public static int QuarterOf(Vector2 stick, int now, float push)
        {
            if (stick.magnitude < (now == 0 ? push : push * 0.75f)) return 0;
            float angle = Mathf.Atan2(stick.x, stick.y) * Mathf.Rad2Deg;
            if (now != 0 && Mathf.Abs(Mathf.DeltaAngle(angle, now)) < 55f) return now;
            int quarter = Mathf.RoundToInt(angle / 90f) * 90;
            return quarter == -180 ? 180 : quarter;
        }

        void LookAround(float dt)
        {
            int wanted = looker ? QuarterOf(looker.Look, Quarter, tuning.lookPush) : 0;
            // Looking back is a cut. Swinging half way round would only make people dizzy.
            if (wanted != Quarter && (wanted == 180 || Quarter == 180)) around = wanted;
            Quarter = wanted;
            around = Mathf.LerpAngle(around, Quarter, Ease(tuning.lookSharpness, dt));
        }

        static float SlopeOf(Vector3 direction) => -Mathf.Asin(Mathf.Clamp(direction.y, -0.5f, 0.5f)) * Mathf.Rad2Deg;

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector3 position = car.transform.position;
            Vector3 nose = car.transform.forward;
            bool useTravel = car.ForwardSpeed > 5f;
            Vector3 facing = useTravel ? Vector3.Slerp(nose, car.TravelDirection, tuning.followTravel) : nose;
            float speed01 = Mathf.Clamp01(car.Speed / car.Tuning.topSpeed);

            float wantedYaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            yaw = Mathf.LerpAngle(yaw, wantedYaw, Ease(tuning.yawSharpness, dt));
            pitch = Mathf.Lerp(pitch, SlopeOf(facing), Ease(tuning.pitchSharpness, dt));
            // Smoothing height hides suspension bounce. The clamp stops it lagging on hills.
            height = Mathf.Lerp(height, position.y, Ease(tuning.heightSharpness, dt));
            height = Mathf.Clamp(height, position.y - 0.5f, position.y + 0.5f);
            boost = Mathf.Lerp(boost, car.Boosting ? 1f : 0f, Ease(car.Boosting ? tuning.boostIn : tuning.boostOut, dt));
            fov = Mathf.Lerp(fov, Mathf.Lerp(tuning.fov, tuning.fovAtSpeed, speed01 * speed01), Ease(tuning.fovSharpness, dt));
            float steer = car.Drift.IsDrifting ? car.Drift.Direction : car.Steer;
            lean = Mathf.Lerp(lean, -steer * tuning.lean * speed01 * Mathf.Cos(around * Mathf.Deg2Rad), Ease(4f, dt));

            if (staged <= 0f) LookAround(dt);
            float away = Mathf.Clamp01(Mathf.Abs(Mathf.DeltaAngle(0f, around)) / 45f);
            Quaternion aim = Quaternion.Euler(pitch * Mathf.Cos(around * Mathf.Deg2Rad), yaw + around, 0f);
            Vector3 pivot = new Vector3(position.x, height, position.z);
            float back = tuning.distance + tuning.distanceAtSpeed * speed01 + tuning.boostDistance * boost;
            back = Mathf.Lerp(back, tuning.stageDistance, staged);
            if (away > 0.01f)
            {
                // Beside or in front of the car there may be a wall where the camera wants to be.
                Vector3 from = pivot + Vector3.up * 1.2f, to = aim * Vector3.back;
                float free = Physics.SphereCast(from, 0.35f, to, out RaycastHit wall, back + 0.3f, walls) ? Mathf.Max(tuning.lookClosest, wall.distance - 0.1f) : 100f;
                room = free < room ? free : Mathf.Lerp(room, free, Ease(1.5f, dt));
                back = Mathf.Min(back, room);
            }
            else room = 100f;
            Vector3 eye = pivot + aim * new Vector3(0f, Mathf.Lerp(tuning.height + tuning.heightAtSpeed * speed01 * speed01, tuning.stageHeight, staged), -back);
            Vector3 look = pivot + aim * new Vector3(0f, Mathf.Lerp(tuning.lookHeight, tuning.stageLookHeight, staged), Mathf.Lerp(tuning.lookAhead, tuning.lookAroundAhead, away) * (1f - staged));

            float time = Time.time * tuning.rumbleFrequency;
            float shake = tuning.rumble * speed01 * speed01 + tuning.boostRumble * boost + jolt * jolt * .35f;
            jolt = Mathf.MoveTowards(jolt, 0f, dt * .9f);
            Vector3 offset = new Vector3(Mathf.PerlinNoise(time, 0f) - 0.5f, Mathf.PerlinNoise(0f, time) - 0.5f, 0f) * (2f * shake);

            Quaternion rotation = Quaternion.LookRotation(look - eye, Vector3.up) * Quaternion.Euler(0f, 0f, lean);
            transform.SetPositionAndRotation(eye + rotation * offset, rotation);
            view.Lens.FieldOfView = Mathf.Lerp(fov + tuning.boostFov * boost, tuning.stageFov, staged);

            if (streaks)
            {
                ParticleSystem.EmissionModule emission = streaks.emission;
                emission.rateOverTime = tuning.streaksPerSecond * Mathf.InverseLerp(tuning.streaksFrom, 1f, speed01) * (1f + boost) * (1f - away);
            }
        }

        static float Ease(float sharpness, float dt) => 1f - Mathf.Exp(-sharpness * dt);
    }
}
