using System;
using UnityEngine;

namespace Slamway
{
    /// <summary>
    /// The road's centre line as evenly spaced samples around a closed loop, plus any other ways round part of it.
    /// Route 0 is the main road and 1 upwards are the branches. A branch shares the lap distances of the stretch it
    /// replaces, so progress, positions and gaps mean the same thing whichever way a car went.
    /// </summary>
    public class TrackPath : MonoBehaviour
    {
        /// <summary>Another way from one place on the lap to a later one, with one sample for each of the main road's.</summary>
        [Serializable]
        public class Branch
        {
            public string name;
            [Tooltip("The main road's sample where it leaves, and how far it runs.")]
            public int first;
            public Vector3[] points = new Vector3[0], rights = new Vector3[0];
            public float[] widths = new float[0];
            [Tooltip("Distances of pillars standing in the middle of it.")]
            public float[] pillars = new float[0];
            [Tooltip("Which side of the main road it leaves from, and how far across.")]
            public float entry;
            [Tooltip("Shut until something opens it.")]
            public bool closed;
            [Tooltip("Walled off with nobody on it, so no place counts as being on it.")]
            public bool hidden;
            [Tooltip("How tempting it is to rivals, 0 to 1.")]
            public float appeal = .35f;
        }

        [SerializeField] Vector3[] points = new Vector3[0];
        [SerializeField] Vector3[] rights = new Vector3[0];
        [SerializeField] float length;
        [SerializeField] float halfWidth;
        [Tooltip("Half the road's width at each sample, for roads that narrow.")]
        [SerializeField] float[] widths = new float[0];
        [Tooltip("Distances of pillars standing on the centre line.")]
        [SerializeField] float[] pillars = new float[0];
        [SerializeField] Branch[] branches = new Branch[0];

        public float Length => length;
        /// <summary>Middle to kerb where the road is at its full width.</summary>
        public float HalfWidth => halfWidth;
        public float[] Widths { get => widths; set => widths = value; }
        public Branch[] Branches { get => branches; set => branches = value; }
        public float Spacing => length / points.Length;

        /// <summary>Half the width of a stretch with only one lane each way.</summary>
        public const float NarrowHalf = 7f;
        /// <summary>The middle of the lane there. Also where the middle lane of three ends up.</summary>
        public const float NarrowLane = 3.03f;

        /// <summary>The main road has moved onto another way round, for good.</summary>
        public event Action<int> Rerouted;

        // ------------------------------------------------ branches
        public float From(int route) => branches[route - 1].first * Spacing;
        public float To(int route) => (branches[route - 1].first + branches[route - 1].points.Length - 1) * Spacing;
        public bool OnBranch(int route, float distance) => route > 0 && Gap(From(route), distance) >= 0f && Gap(distance, To(route)) >= 0f;

        /// <summary>The next open branch that leaves the main road within some metres, or 0.</summary>
        public int BranchAhead(float distance, float metres)
        {
            for (int i = 0; i < branches.Length; i++)
            {
                if (branches[i].closed) continue;
                float gap = Gap(distance, From(i + 1));
                if (gap > 0f && gap < metres) return i + 1;
            }
            return 0;
        }

        /// <summary>Swaps a branch with the stretch of main road it goes round. Whoever is still on the old stretch is now on the branch.</summary>
        public void Reroute(int route)
        {
            Branch b = branches[route - 1];
            float from = From(route), to = To(route);
            for (int i = 0; i < b.points.Length; i++)
            {
                int at = (b.first + i) % points.Length;
                (points[at], b.points[i]) = (b.points[i], points[at]);
                (rights[at], b.rights[i]) = (b.rights[i], rights[at]);
                (widths[at], b.widths[i]) = (b.widths[i], widths[at]);
            }
            float[] old = Array.FindAll(pillars, p => p >= from && p <= to), rest = Array.FindAll(pillars, p => p < from || p > to);
            Array.Resize(ref rest, rest.Length + b.pillars.Length);
            b.pillars.CopyTo(rest, rest.Length - b.pillars.Length);
            Array.Sort(rest);
            pillars = rest;
            b.pillars = old;
            b.closed = true;
            Rerouted?.Invoke(route);
        }

        // ------------------------------------------------ width and lanes
        /// <summary>Middle to kerb at one place.</summary>
        public float HalfWidthAt(float distance, int route = 0)
        {
            if (OnBranch(route, distance)) return branches[route - 1].widths[Mathf.Clamp(Mathf.RoundToInt(Gap(From(route), distance) / Spacing), 0, branches[route - 1].widths.Length - 1)];
            return widths.Length == 0 ? halfWidth : widths[Mathf.FloorToInt(Mathf.Repeat(distance, length) / length * widths.Length) % widths.Length];
        }

        /// <summary>0 on the full road, 1 where it is down to one lane each way.</summary>
        public float Squeeze(float distance, int route = 0) => Mathf.InverseLerp(halfWidth, NarrowHalf, HalfWidthAt(distance, route));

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
        public float[] PillarsOn(int route) => route > 0 ? branches[route - 1].pillars : pillars;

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

        // ------------------------------------------------ places
        /// <summary>Position on the road. Offset is metres to the right of the centre line.</summary>
        public void Sample(float distance, float offset, out Vector3 position, out Quaternion rotation) => Sample(distance, offset, 0, out position, out rotation);

        /// <summary>Position on one route. Outside a branch's stretch this is the main road.</summary>
        public void Sample(float distance, float offset, int route, out Vector3 position, out Quaternion rotation)
        {
            bool branch = OnBranch(route, distance);
            Vector3[] line = branch ? branches[route - 1].points : points, sides = branch ? branches[route - 1].rights : rights;
            int count = line.Length;
            float t = branch ? Gap(From(route), distance) / Spacing : Mathf.Repeat(distance, length) / length * count;
            int a = Mathf.FloorToInt(t), b;
            float f = t - a;
            if (branch) { a = Mathf.Clamp(a, 0, count - 1); b = Mathf.Min(a + 1, count - 1); }
            else { a %= count; b = (a + 1) % count; }
            Vector3 right = Vector3.Slerp(sides[a], sides[b], f);
            Vector3 forward = Vector3.Slerp(Tangent(line, a, !branch), Tangent(line, b, !branch), f);
            position = Vector3.Lerp(line[a], line[b], f) + right * offset;
            rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, right));
        }

        static Vector3 Tangent(Vector3[] line, int i, bool loop)
        {
            int count = line.Length;
            return loop ? (line[(i + 1) % count] - line[(i + count - 1) % count]).normalized : (line[Mathf.Min(i + 1, count - 1)] - line[Mathf.Max(i - 1, 0)]).normalized;
        }

        /// <summary>Real metres for each metre of lap distance. A longer way round has more.</summary>
        public float Stretch(float distance)
        {
            int count = points.Length, i = Mathf.FloorToInt(Mathf.Repeat(distance, length) / length * count) % count;
            return Vector3.Distance(points[(i + 1) % count], points[(i + count - 1) % count]) / (2f * Spacing);
        }

        /// <summary>Distance along the loop nearest to a point, and metres right of centre.</summary>
        public float Project(Vector3 position, out float offset) => Project(position, out offset, out _);

        /// <summary>The same, and which route the point is on. The offset is from the middle of that route.</summary>
        public float Project(Vector3 position, out float offset, out int route)
        {
            int best = Nearest(points, position, out _);
            route = 0;
            Vector3 delta = position - points[best];
            offset = Vector3.Dot(delta, rights[best]);
            float along = best * Spacing + Vector3.Dot(delta, Tangent(points, best, true)) / (branches.Length > 0 ? Mathf.Max(.5f, Stretch(best * Spacing)) : 1f);
            if (branches.Length == 0) return Mathf.Repeat(along, length);

            // Whichever road the point is furthest inside. On level terms the main road wins.
            float inside = Inside(HalfWidthAt(best * Spacing), points[best], delta, offset);
            for (int i = 0; i < branches.Length; i++)
            {
                Branch b = branches[i];
                if (b.hidden || b.points.Length < 2) continue;
                int near = Nearest(b.points, position, out float sqr);
                if (sqr > 3600f) continue;
                Vector3 d = position - b.points[near];
                float across = Vector3.Dot(d, b.rights[near]), here = Inside(b.widths[near], b.points[near], d, across);
                if (here <= inside + .3f) continue;
                inside = here;
                route = i + 1;
                offset = across;
                Vector3 way = b.points[Mathf.Min(near + 1, b.points.Length - 1)] - b.points[Mathf.Max(near - 1, 0)];
                int steps = Mathf.Min(near + 1, b.points.Length - 1) - Mathf.Max(near - 1, 0);
                along = (b.first + near + Mathf.Clamp(Vector3.Dot(d, way) * steps / Mathf.Max(.01f, way.sqrMagnitude), -1f, 1f)) * Spacing;
            }
            return Mathf.Repeat(along, length);
        }

        /// <summary>Metres in from the edge of a road. Negative outside it, or beyond its ends, or on another level.</summary>
        static float Inside(float half, Vector3 middle, Vector3 delta, float offset)
        {
            Vector3 flat = delta;
            flat.y = 0f;
            float past = Mathf.Sqrt(Mathf.Max(0f, flat.sqrMagnitude - offset * offset));
            return half - Mathf.Abs(offset) - Mathf.Max(0f, past - 4f) - Mathf.Max(0f, Mathf.Abs(delta.y) - 3f) * 3f;
        }

        static int Nearest(Vector3[] line, Vector3 position, out float bestSqr)
        {
            int best = 0;
            bestSqr = float.MaxValue;
            for (int i = 0; i < line.Length; i++)
            {
                float x = line[i].x - position.x, z = line[i].z - position.z;
                // Height counts extra, so a flyover never claims a car on the street below it.
                float y = (line[i].y - position.y) * 3f;
                float sqr = x * x + y * y + z * z;
                if (sqr < bestSqr) { bestSqr = sqr; best = i; }
            }
            return best;
        }
    }
}
