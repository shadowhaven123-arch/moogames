using UnityEngine;

namespace Slamway
{
    /// <summary>Four springs, each one ray. Holds the car up and reports the ground under it.</summary>
    public class RaycastSuspension : MonoBehaviour
    {
        [Tooltip("Front left, front right, rear left, rear right. Placed at the top of the spring.")]
        [SerializeField] Transform[] anchors = new Transform[4];
        [SerializeField] LayerMask groundMask;

        readonly float[] lengths = new float[4];
        readonly bool[] contacts = new bool[4];
        readonly Vector3[] points = new Vector3[4];

        public int GroundedWheels { get; private set; }
        public bool Grounded => GroundedWheels >= 2;
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public int WheelCount => anchors.Length;
        public Transform Anchor(int i) => anchors[i];
        public float Length(int i) => lengths[i];
        public bool Contact(int i) => contacts[i];
        public Vector3 ContactPoint(int i) => points[i];

        /// <summary>Called by CarController so the order inside a physics step is fixed.</summary>
        public void Step(Rigidbody body, CarTuning tuning)
        {
            Vector3 up = body.rotation * Vector3.up;
            Vector3 normalSum = Vector3.zero;
            float reach = tuning.suspensionLength + tuning.wheelRadius;
            GroundedWheels = 0;

            for (int i = 0; i < anchors.Length; i++)
            {
                Vector3 origin = anchors[i].position;
                contacts[i] = Physics.Raycast(origin, -up, out RaycastHit hit, reach, groundMask,
                    QueryTriggerInteraction.Ignore);
                if (!contacts[i])
                {
                    lengths[i] = tuning.suspensionLength;
                    continue;
                }

                GroundedWheels++;
                normalSum += hit.normal;
                points[i] = hit.point;
                lengths[i] = hit.distance - tuning.wheelRadius;

                float compression = tuning.suspensionLength - lengths[i];
                float speedAlongSpring = Vector3.Dot(body.GetPointVelocity(origin), hit.normal);
                float force = compression * tuning.springStrength - speedAlongSpring * tuning.springDamping;
                if (force > 0f) body.AddForceAtPosition(hit.normal * force, origin);
            }

            GroundNormal = GroundedWheels > 0 ? normalSum.normalized : Vector3.up;
        }
    }
}
