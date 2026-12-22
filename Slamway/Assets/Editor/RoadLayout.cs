using System.Collections.Generic;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Turns a list of corners into evenly spaced road samples. Each corner has a radius, so every bend's
    /// tightness is known: above about 150 m is flat out, below about 120 m wants a drift.
    /// </summary>
    public class RoadLayout
    {
        MapDefinition map;
        MapDefinition.Corner[] Corners => map.Corners;

        public Vector3[] Points, Rights;
        /// <summary>Height of the land at each sample. The same as the road except at bridges, cuttings and tunnels.</summary>
        public float[] Land;
        public float[] Curvature; // 1/radius, positive bends right
        public float Length;
        float planLength; // ignoring hills, which is how the map heights are measured

        public static RoadLayout Build(MapDefinition map, float spacing) => new RoadLayout { map = map }.Fill(spacing);

        RoadLayout Fill(float spacing)
        {
            List<Vector2> dense = DenseLine(0.5f);
            float length = 0f;
            for (int i = 0; i < dense.Count; i++) length += Vector2.Distance(dense[i], dense[(i + 1) % dense.Count]);

            planLength = length;
            int count = Mathf.RoundToInt(length / spacing);
            Vector2[] flat = Smooth(Resample(dense, length, count), 5, 3);

            RoadLayout layout = this;
            Points = new Vector3[count]; Rights = new Vector3[count]; Curvature = new float[count]; Land = new float[count];
            for (int i = 0; i < count; i++)
                layout.Points[i] = new Vector3(flat[i].x, HeightAt((float)i / count, length), flat[i].y);

            for (int i = 0; i < count; i++)
            {
                Vector2 a = flat[(i + count - 4) % count], b = flat[i], c = flat[(i + 4) % count];
                float turn = -Vector2.SignedAngle(b - a, c - b) * Mathf.Deg2Rad;
                layout.Curvature[i] = turn / Vector2.Distance(a, b);
                Vector3 forward = layout.Points[(i + 1) % count] - layout.Points[(i + count - 1) % count];
                Vector3 level = Vector3.Cross(Vector3.up, forward).normalized;
                float bank = -Mathf.Clamp(layout.Curvature[i] * 115f, -1f, 1f) * map.Bank;
                layout.Rights[i] = Quaternion.AngleAxis(bank, forward.normalized) * level;
                layout.Length += Vector3.Distance(layout.Points[i], layout.Points[(i + 1) % count]);
            }
            FillLand();
            return layout;
        }

        List<Vector2> DenseLine(float step)
        {
            var line = new List<Vector2>();
            int n = Corners.Length;
            var starts = new Vector2[n]; var ends = new Vector2[n]; var turns = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 p = Corners[i].Point;
                Vector2 dirIn = (p - Corners[(i + n - 1) % n].Point).normalized;
                Vector2 dirOut = (Corners[(i + 1) % n].Point - p).normalized;
                turns[i] = Vector2.SignedAngle(dirIn, dirOut) * Mathf.Deg2Rad;
                float cut = Corners[i].Radius * Mathf.Tan(Mathf.Abs(turns[i]) / 2f);
                starts[i] = p - dirIn * cut;
                ends[i] = p + dirOut * cut;
            }
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % n;
                Vector2 a = ends[i], b = starts[next];
                Vector2 dir = (Corners[next].Point - Corners[i].Point).normalized;
                if (Vector2.Dot(b - a, dir) < 0f) throw new System.Exception("Corners " + i + " and " + next + " overlap");
                float straight = Vector2.Distance(a, b);
                for (float s = 0f; s < straight; s += step) line.Add(a + dir * s);

                float radius = Corners[next].Radius, sign = Mathf.Sign(turns[next]);
                Vector2 centre = b + new Vector2(-dir.y, dir.x) * (radius * sign);
                float arc = Mathf.Abs(turns[next]) * radius;
                for (float s = 0f; s < arc; s += step)
                {
                    float angle = s / radius * sign;
                    Vector2 r = b - centre;
                    float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
                    line.Add(centre + new Vector2(r.x * cos - r.y * sin, r.x * sin + r.y * cos));
                }
            }
            return line;
        }

        static Vector2[] Resample(List<Vector2> line, float length, int count)
        {
            var result = new Vector2[count];
            float step = length / count, travelled = 0f;
            int index = 0;
            for (int i = 0; i < count; i++)
            {
                float target = i * step;
                while (true)
                {
                    Vector2 a = line[index % line.Count], b = line[(index + 1) % line.Count];
                    float segment = Vector2.Distance(a, b);
                    if (travelled + segment >= target || index > line.Count)
                    {
                        result[i] = Vector2.Lerp(a, b, segment > 0f ? (target - travelled) / segment : 0f);
                        break;
                    }
                    travelled += segment;
                    index++;
                }
            }
            return result;
        }

        // Eases into each bend instead of switching from straight to full lock.
        static Vector2[] Smooth(Vector2[] source, int reach, int passes)
        {
            int n = source.Length;
            for (int p = 0; p < passes; p++)
            {
                var next = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    Vector2 sum = Vector2.zero;
                    for (int k = -reach; k <= reach; k++) sum += source[(i + k + n) % n];
                    next[i] = sum / (reach * 2 + 1);
                }
                source = next;
            }
            return source;
        }

        float HeightAt(float fraction, float length)
        {
            float height = Ease(map.Heights, map.HeightsAreShares ? fraction : fraction * length);
            if (map.Hump.y <= 0f) return height;
            float hump = (fraction * length - map.Hump.x) / map.Hump.y;
            if (Mathf.Abs(hump) < 0.5f) height += map.Hump.z * 0.5f * (1f + Mathf.Cos(hump * 2f * Mathf.PI));
            return height;
        }

        static float Ease(Vector2[] keys, float at)
        {
            for (int i = 0; i < keys.Length - 1; i++)
                if (at >= keys[i].x && at <= keys[i + 1].x)
                    return Mathf.Lerp(keys[i].y, keys[i + 1].y, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(keys[i].x, keys[i + 1].x, at)));
            return keys[keys.Length - 1].y;
        }

        void FillLand()
        {
            for (int i = 0; i < Points.Length; i++)
            {
                float at = i * planLength / Points.Length;
                bool given = map.Land.Length > 0 && at >= map.Land[0].x && at <= map.Land[map.Land.Length - 1].x;
                Land[i] = given ? Ease(map.Land, at) : Points[i].y;
            }
        }
    }
}
