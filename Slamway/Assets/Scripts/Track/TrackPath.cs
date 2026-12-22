using UnityEngine;

namespace Slamway
{
    /// <summary>The road's centre line as evenly spaced samples around a closed loop.</summary>
    public class TrackPath : MonoBehaviour
    {
        [SerializeField] Vector3[] points = new Vector3[0];
        [SerializeField] Vector3[] rights = new Vector3[0];
        [SerializeField] float length;
        [SerializeField] float halfWidth;
        [Tooltip("Half the road's width at each sample, for roads that narrow.")]
        [SerializeField] float[] widths = new float[0];
        [Tooltip("Distances of pillars standing on the centre line.")]
        [SerializeField] float[] pillars = new float[0];

        public float Length => length;
        /// <summary>Middle to kerb where the road is at its full width.</summary>
        public float HalfWidth => halfWidth;
        public float[] Widths { get => widths; set => widths = value; }

        /// <summary>Half the width of a stretch with only one lane each way.</summary>
        public const float NarrowHalf = 7f;
        /// <summary>The middle of the lane there. Also where the middle lane of three ends up.</summary>
        public const float NarrowLane = 3.03f;

        /// <summary>Middle to kerb at one place.</summary>
        public float HalfWidthAt(float distance) =>
            widths.Length == 0 ? halfWidth : widths[Mathf.FloorToInt(Mathf.Repeat(distance, length) / length * widths.Length) % widths.Length];

        /// <summary>0 on the full road, 1 where it is down to one lane each way.</summary>
        public float Squeeze(float distance) => Mathf.InverseLerp(halfWidth, NarrowHalf, HalfWidthAt(distance));

        /// <summary>Where a lane has moved to. All the lanes on one side merge into one as the road narrows.</summary>
        public float LaneAt(float lane, float distance) => Mathf.Lerp(lane, Mathf.Sign(lane) * NarrowLane, Squeeze(distance));

        /// <summary>True if the road narrows here or within some metres. Direction is 1 or -1 along the loop.</summary>
        public bool MergesWithin(float distance, int direction, float metres)
        {
            if (widths.Length == 0) return false;
            for (float d = 0f; d <= metres; d += 40f) if (Squeeze(distance + d * direction) > 0.02f) return true;
            return false;
        }
        public float[] Pillars { get => pillars; set => pillars = value; }

        /// <summary>Metres along the loop from one point to another, the short way. Positive is forward.</summary>
        public float Gap(float from, float to) => Mathf.Repeat(to - from + length / 2f, length) - length / 2f;
        public int SampleCount => points.Length;

        public void SetData(Vector3[] newPoints, Vector3[] newRights, float newLength, float newHalfWidth)
        {
            points = newPoints;
            rights = newRights;
            length = newLength;
            halfWidth = newHalfWidth;
        }

        /// <summary>Position on the road. Offset is metres to the right of the centre line.</summary>
        public void Sample(float distance, float offset, out Vector3 position, out Quaternion rotation)
        {
            int count = points.Length;
            float t = Mathf.Repeat(distance, length) / length * count;
            int a = Mathf.FloorToInt(t) % count, b = (a + 1) % count;
            float f = t - Mathf.Floor(t);
            Vector3 right = Vector3.Slerp(rights[a], rights[b], f);
            Vector3 forward = Vector3.Slerp(Tangent(a), Tangent(b), f);
            position = Vector3.Lerp(points[a], points[b], f) + right * offset;
            rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
        }

        Vector3 Tangent(int i)
        {
            int count = points.Length;
            return (points[(i + 1) % count] - points[(i + count - 1) % count]).normalized;
        }

        /// <summary>Distance along the loop nearest to a point, and metres right of centre.</summary>
        public float Project(Vector3 position, out float offset)
        {
            int best = 0;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 d = points[i] - position;
                // Height counts extra, so a flyover never claims a car on the street below it.
                d.y *= 3f;
                float sqr = d.sqrMagnitude;
                if (sqr < bestSqr) { bestSqr = sqr; best = i; }
            }
            Vector3 delta = position - points[best];
            offset = Vector3.Dot(delta, rights[best]);
            float spacing = length / points.Length;
            return Mathf.Repeat(best * spacing + Vector3.Dot(delta, Tangent(best)), length);
        }
    }
}
