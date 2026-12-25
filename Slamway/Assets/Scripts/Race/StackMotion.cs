using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// Moves the chimney: standing, falling in pieces, then rubble. The fall is scripted, so it lands in the same place
    /// every time. This object sits at the foot, level with the road, and faces the way the stack falls.
    /// </summary>
    public class StackMotion : MonoBehaviour
    {
        /// <summary>Height of the stump the stack breaks off, and the length of each piece.</summary>
        public const float Foot = 3f, Piece = 11.625f;
        const float Flat = 90.8f, Lag = .16f, SinkSeconds = .8f;

        [SerializeField] GameObject standing, stump;
        [Tooltip("From the bottom up.")]
        [SerializeField] Transform[] sections = new Transform[0];
        [SerializeField] Transform[] heaps = new Transform[0];

        Vector2[] feet;     // along the fall, height
        float[] angles;     // degrees from upright
        float sinking = -1f;

        public bool Down { get; private set; }

        /// <summary>Outside of the shaft at some height, as in make_stack.py.</summary>
        public static float Radius(float height)
        {
            float t = height / 96f;
            return 4.6f - 2.3f * t + .4f * t * t;
        }

        void Awake()
        {
            feet = new Vector2[sections.Length];
            angles = new float[sections.Length];
            foreach (Transform s in sections) s.gameObject.SetActive(false);
            foreach (Transform h in heaps) h.gameObject.SetActive(false);
            stump.SetActive(false);
        }

        public void Break()
        {
            standing.SetActive(false);
            stump.SetActive(true);
            foreach (Transform s in sections) s.gameObject.SetActive(true);
            Pose(0f);
        }

        /// <summary>Degrees the foot has turned, with the fall some share of the way through.</summary>
        /// <remarks>Leans early, so it hangs over the road while the player goes under, then lets go.</remarks>
        public static float Angle(float share) => Flat * (.8f * Mathf.Pow(share, 1.6f) + .2f * Mathf.Pow(share, 8f));

        /// <summary>Puts every piece where it is, 0 being upright and 1 on the ground.</summary>
        public void Pose(float share)
        {
            float turn = Angle(share);
            var at = new Vector2(0f, Foot);
            for (int i = 0; i < sections.Length; i++)
            {
                // Brick can't bend, so the top trails behind in pieces until the ground stops it.
                float late = turn * Lag * Mathf.Sqrt(Mathf.Max(0, i - 2)) * (1f - Mathf.Pow(share, 6f));
                float a = turn - late, r = a * Mathf.Deg2Rad;
                feet[i] = at;
                angles[i] = a;
                sections[i].localPosition = new Vector3(0f, at.y, at.x);
                sections[i].localRotation = Quaternion.Euler(a, 0f, 0f);
                at += new Vector2(Mathf.Sin(r), Mathf.Cos(r)) * Piece;
            }
        }

        /// <summary>True if a piece of the stack is low enough over a point to crush something this tall. The point is local to this object.</summary>
        public bool Over(Vector3 point, float tall)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                float r = angles[i] * Mathf.Deg2Rad, sin = Mathf.Sin(r);
                if (sin < .2f) return false;
                float up = (point.z - feet[i].x) / sin;
                if (up < 0f || up > Piece) continue;
                float radius = Radius(Foot + i * Piece + up);
                float under = feet[i].y + Mathf.Cos(r) * up - radius / sin;
                return under < point.y + tall && Mathf.Abs(point.x) < radius + 1f;
            }
            return false;
        }

        public void Land()
        {
            Down = true;
            sinking = 0f;
            foreach (Transform h in heaps) { h.gameObject.SetActive(true); h.localScale = new Vector3(1f, .2f, 1f); }
        }

        void Update()
        {
            if (sinking < 0f) return;
            // The whole pieces burst: they drop out of sight as the heap spreads, under the dust.
            sinking += Time.deltaTime;
            float t = sinking / SinkSeconds;
            foreach (Transform h in heaps) h.localScale = new Vector3(1f, Mathf.SmoothStep(.2f, 1f, t * 2.5f), 1f);
            for (int i = 0; i < sections.Length; i++)
            {
                sections[i].localPosition = new Vector3(0f, feet[i].y - 9f * t * t, feet[i].x);
                if (t >= 1f) sections[i].gameObject.SetActive(false);
            }
            if (t >= 1f) sinking = -1f;
        }
    }
}
