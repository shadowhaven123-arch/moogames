using System.Collections.Generic;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Works out the line of one branch: off the main road, round its corners and back again.</summary>
    public class BranchLayout
    {
        const float Lead = 85f, Flare = 70f;

        public readonly MapDefinition.Branch Map;
        public readonly Vector3[] Points, Rights;
        public readonly float[] Widths;
        public readonly int First;
        public readonly float Step, Entry, Length;
        /// <summary>Middle to the outside of everything that belongs to it.</summary>
        public float Reach => Map.Half + (Map.Detour ? 3.5f : 2.2f);
        readonly Rect box;

        public BranchLayout(MapDefinition.Branch map, RoadLayout road, float[] edges)
        {
            Map = map;
            int total = road.Points.Length;
            Step = road.Length / total;
            First = Mathf.RoundToInt(map.From / Step);
            int last = Mathf.RoundToInt(map.To / Step), count = last - First + 1;
            // A shortcut peels off the outside lane. A detour starts and ends down the middle.
            Entry = map.Detour ? 0f : map.Side * (edges[First] - map.Half - .4f);
            float exit = map.Detour ? 0f : map.Side * (edges[last] - map.Half - .4f);
            Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
            Vector2 Way(int i) => Flat(road.Points[i + 1] - road.Points[i - 1]).normalized;
            Vector2 start = Flat(road.Points[First] + road.Rights[First] * Entry), end = Flat(road.Points[last] + road.Rights[last] * exit);
            var turns = new List<Vector3> { start, start + Way(First) * Lead };
            foreach (MapDefinition.Corner c in map.Corners) turns.Add(new Vector3(c.Point.x, c.Point.y, c.Radius));
            turns.Add(end - Way(last) * Lead);
            turns.Add(end);
            for (int i = 1; i < turns.Count - 1; i += Mathf.Max(1, turns.Count - 3)) turns[i] = new Vector3(turns[i].x, turns[i].y, 230f);

            List<Vector2> line = Fillet(turns);
            float length = 0f;
            for (int i = 1; i < line.Count; i++) length += Vector2.Distance(line[i - 1], line[i]);
            Length = length;
            Points = new Vector3[count]; Rights = new Vector3[count]; Widths = new float[count];
            int k = 0;
            float gone = 0f;
            Vector2 min = Vector2.one * 1e6f, max = -min;
            for (int i = 0; i < count; i++)
            {
                float t = i / (count - 1f), want = t * length;
                while (k < line.Count - 2 && gone + Vector2.Distance(line[k], line[k + 1]) < want) { gone += Vector2.Distance(line[k], line[k + 1]); k++; }
                Vector2 p = Vector2.Lerp(line[k], line[k + 1], (want - gone) / Mathf.Max(.001f, Vector2.Distance(line[k], line[k + 1])));
                Points[i] = new Vector3(p.x, Mathf.Lerp(road.Points[First].y, road.Points[last].y, Mathf.SmoothStep(0f, 1f, t)), p.y);
                float near = Mathf.Min(want, length - want);
                Widths[i] = map.Detour ? Mathf.Lerp(Mathf.Min(edges[First], edges[last]), map.Half, Mathf.SmoothStep(0f, 1f, near / Flare)) : map.Half;
                min = Vector2.Min(min, p); max = Vector2.Max(max, p);
            }
            for (int i = 0; i < count; i++)
                Rights[i] = Vector3.Cross(Vector3.up, Points[Mathf.Min(i + 1, count - 1)] - Points[Mathf.Max(i - 1, 0)]).normalized;
            Rights[0] = road.Rights[First]; Rights[count - 1] = road.Rights[last];
            box = Rect.MinMaxRect(min.x - 40f, min.y - 40f, max.x + 40f, max.y + 40f);
        }

        /// <summary>Straight lines with their corners rounded off. x and y are the place, z the radius wanted.</summary>
        static List<Vector2> Fillet(List<Vector3> turns)
        {
            var line = new List<Vector2> { turns[0] };
            for (int i = 1; i < turns.Count - 1; i++)
            {
                Vector2 a = turns[i - 1], p = turns[i], b = turns[i + 1], into = (p - a).normalized, away = (b - p).normalized;
                float turn = Vector2.SignedAngle(into, away) * Mathf.Deg2Rad, half = Mathf.Tan(Mathf.Abs(turn) / 2f);
                if (half < .002f) { line.Add(p); continue; }
                float cut = Mathf.Min(turns[i].z * half, .49f * Mathf.Min((p - a).magnitude, (b - p).magnitude)), radius = cut / half, sign = Mathf.Sign(turn);
                Vector2 from = p - into * cut, centre = from + new Vector2(-into.y, into.x) * (radius * sign), r = from - centre;
                int steps = Mathf.Max(4, Mathf.CeilToInt(Mathf.Abs(turn) * radius));
                for (int s = 0; s <= steps; s++)
                {
                    float w = turn * s / steps, cos = Mathf.Cos(w), sin = Mathf.Sin(w);
                    line.Add(centre + new Vector2(r.x * cos - r.y * sin, r.x * sin + r.y * cos));
                }
            }
            line.Add(turns[turns.Count - 1]);
            return line;
        }

        /// <summary>The nearest sample, if the place is within some metres of the middle.</summary>
        public bool Near(Vector3 p, float metres, out int spot)
        {
            spot = 0;
            if (!box.Contains(new Vector2(p.x, p.z))) return false;
            float best = float.MaxValue;
            for (int i = 0; i < Points.Length; i++)
            {
                float x = Points[i].x - p.x, z = Points[i].z - p.z, sqr = x * x + z * z;
                if (sqr < best) { best = sqr; spot = i; }
            }
            return best < metres * metres;
        }

        public bool Covers(Vector3 p, float margin) => Near(p, 30f, out int i) && Mathf.Abs(Vector3.Dot(p - Points[i], Rights[i])) < Widths[i] + margin && Mathf.Abs(Vector3.Dot(p - Points[i], Vector3.Cross(Rights[i], Vector3.up))) < 5f;

        public Vector3 Forward(int i) => Vector3.Cross(Rights[Mathf.Clamp(i, 0, Rights.Length - 1)], Vector3.up);
        public int Clamp(int i) => Mathf.Clamp(i, 0, Points.Length - 1);
        /// <summary>The sample nearest to a lap distance.</summary>
        public int At(float distance) => Clamp(Mathf.RoundToInt(distance / Step) - First);

        public TrackPath.Branch ForPath()
        {
            var pillars = new List<float>();
            foreach (MapDefinition.Row row in Map.Pillars) for (int i = 0; i < row.Count; i++) pillars.Add(row.Start + i * row.Spacing);
            return new TrackPath.Branch
            {
                name = Map.Name, first = First, points = (Vector3[])Points.Clone(), rights = (Vector3[])Rights.Clone(), widths = (float[])Widths.Clone(),
                pillars = pillars.ToArray(), entry = Entry, closed = Map.Detour, appeal = Map.Appeal
            };
        }
    }
}
