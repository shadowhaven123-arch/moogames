using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>
    /// The shared state while one map is built: the road, the shape of the land, and a grid of what is already
    /// taken, so buildings never stand in a street. StreetBuilder, BuildingBuilder and PlantBuilder all add to it.
    /// </summary>
    public class World
    {
        // ------------------------------------------------ settings
        public const float HalfWidth = 13f, Pavement = 3.4f, Furniture = 3.2f, Kerb = .1f, TaperLength = 80f;
        const float Cell = 6f, Mark = 3f, Around = 420f, Horizon = 2600f, Taper = .12f;
        // ------------------------------------------------
        public const byte Free = 0, Route = 1, Side = 2, Building = 3;

        public struct Street { public Vector3 Origin, Dir; public float Half, Length, Start, At; public int Hand; public bool Crossing; }

        public readonly MapDefinition Map;
        public readonly RoadLayout Road;
        public readonly TrackPath Path;
        /// <summary>The other ways round, in the same order as on the path.</summary>
        public readonly BranchLayout[] Branches;
        public readonly Transform Root;
        public readonly System.Random Random;
        public readonly MeshBatch Batch = new MeshBatch(), Small = new MeshBatch(), Solid = new MeshBatch(), Walls = new MeshBatch();
        public readonly List<Street> Streets = new List<Street>();
        /// <summary>Stretches of pavement that already have something on them: index along the road, and side.</summary>
        public readonly HashSet<(int, int)> Busy = new HashSet<(int, int)>();
        public readonly List<Vector3> Lamps = new List<Vector3>(), TunnelLamps = new List<Vector3>();
        public readonly List<Color> LampColours = new List<Color>();
        public readonly float Step;
        public readonly int Count;
        public Action<Mesh> Store;

        readonly float[] edges;
        readonly float[][] walls = new float[2][];
        float[] gridX, gridZ;
        float[,] land, ground;
        byte[,] taken;
        Vector2 markFrom;
        Rect box;

        public World(MapDefinition map, RoadLayout road, TrackPath path, Transform root, BranchLayout[] branches = null)
        {
            Map = map; Road = road; Path = path; Root = root; Branches = branches ?? new BranchLayout[0];
            Random = new System.Random(map.Seed);
            Count = road.Points.Length;
            Step = road.Length / Count;
            Batch.IsFar = Small.IsFar = FarFromRoad;
            edges = path.Widths;
            FindWalls();
            Vector2 min = Vector2.one * 1e6f, max = -min;
            foreach (Vector3 p in road.Points) { min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z)); }
            box = Rect.MinMaxRect(min.x - Around, min.y - Around, max.x + Around, max.y + Around);
            MakeLand();
            markFrom = box.min;
            taken = new byte[(int)(box.width / Mark) + 2, (int)(box.height / Mark) + 2];
            for (int i = 0; i < Count; i++)
            {
                // A covered tunnel leaves the ground above it free, except for the plaza on its roof.
                float reach = Tunnel(i) || Cut(i) ? 28f : Raised(i) ? 16.5f : WallAt(i, 1) + Furniture;
                float left = Tunnel(i) || Cut(i) ? 28f : Raised(i) ? 16.5f : WallAt(i, -1) + Furniture;
                for (float s = -left; s <= reach; s += 1.4f) MarkSpot(Beside(i, s), Raised(i) ? Side : Route);
            }
            foreach (BranchLayout b in Branches)
                for (int i = 0; i < b.Points.Length; i++)
                    for (float s = -b.Reach; s <= b.Reach; s += 1.4f) MarkSpot(b.Points[i] + b.Rights[i] * s, Route);
            foreach (MapDefinition.Landmark l in map.Landmarks)
                for (float x = -l.Clear; x <= l.Clear; x += 2f) for (float z = -l.Clear; z <= l.Clear; z += 2f) MarkSpot(new Vector3(l.X + x, 0f, l.Z + z), Building);
            if (map.StackZone.y > 0f)
                for (float z = -10f; z <= map.Stack.w + 8f; z += 1.4f) for (float x = -11f; x <= 11f; x += 1.4f)
                    MarkSpot(new Vector3(map.Stack.x, 0f, map.Stack.y) + Quaternion.Euler(0f, map.Stack.z, 0f) * new Vector3(x, 0f, z), Building);
        }

        /// <summary>True where the falling chimney stands or lands.</summary>
        public bool UnderStack(Vector3 p, float margin = 0f)
        {
            if (Map.StackZone.y <= 0f) return false;
            Vector3 d = Quaternion.Euler(0f, -Map.Stack.z, 0f) * (p - new Vector3(Map.Stack.x, p.y, Map.Stack.y));
            return Mathf.Abs(d.x) < 11f + margin && d.z > -10f - margin && d.z < Map.Stack.w + 8f + margin;
        }

        readonly Dictionary<(int, int), bool> far = new Dictionary<(int, int), bool>();
        /// <summary>Beyond the reach of sun shadows, so it can be drawn in much bigger pieces.</summary>
        bool FarFromRoad(Vector3 p)
        {
            const float cell = 60f;
            var key = (Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.z / cell));
            if (far.TryGetValue(key, out bool known)) return known;
            float best = 1e9f;
            foreach (Vector3 q in Road.Points) best = Mathf.Min(best, (new Vector2((key.Item1 + .5f) * cell - q.x, (key.Item2 + .5f) * cell - q.z)).sqrMagnitude);
            return far[key] = best > 340f * 340f;
        }

        public float Range(float a, float b) => Mathf.Lerp(a, b, (float)Random.NextDouble());
        public bool Chance(float share) => Random.NextDouble() < share;
        public int Wrap(int i) => ((i % Count) + Count) % Count;
        public float At(int i) => Wrap(i) * Step;
        public int Index(float distance) => Wrap(Mathf.RoundToInt(distance / Step));
        public Vector3 Point(int i) => Road.Points[Wrap(i)];
        public Vector3 Right(int i) => Road.Rights[Wrap(i)];
        public Vector3 FlatRight(int i) { Vector3 r = Right(i); r.y = 0f; return r.normalized; }
        public Vector3 Forward(int i) => Vector3.Cross(FlatRight(i), Vector3.up);
        public Vector3 Beside(int i, float side) => Point(i) + FlatRight(i) * side;
        public float Rise(int i) => Point(i).y - Road.Land[Wrap(i)];
        public bool Raised(int i) => Rise(i) > .9f;
        public bool Cut(int i) => Rise(i) < -.9f;
        public bool Tunnel(int i) => Rise(i) < -6.95f;
        public bool Bend(int i) => Mathf.Abs(Road.Curvature[Wrap(i)]) > 1f / 600f;

        public bool Ledge(int i, int side, float margin = 0f) => LedgeAt(i, side, margin).To > 0f;
        public MapDefinition.Ledge LedgeAt(int i, int side, float margin = 0f)
        {
            float at = At(i);
            foreach (MapDefinition.Ledge l in Map.Ledges) if (l.Side == side && at >= l.From - margin && at < l.To + margin) return l;
            return default;
        }

        // ------------------------------------------------ where the walls stand
        /// <summary>Middle to kerb at every sample.</summary>
        public static float[] Widths(MapDefinition map, RoadLayout road)
        {
            var widths = new float[road.Points.Length];
            for (int i = 0; i < widths.Length; i++)
            {
                float at = i * road.Length / widths.Length, squeeze = 0f;
                foreach (Vector2 s in map.Squeezes)
                    squeeze = Mathf.Max(squeeze, Mathf.SmoothStep(0f, 1f, 1f - Mathf.Max(s.x - at, at - s.y, 0f) / TaperLength));
                widths[i] = Mathf.Lerp(HalfWidth, TrackPath.NarrowHalf, squeeze);
                foreach (Vector3 s in map.Wides) widths[i] += (s.z - HalfWidth) * Mathf.SmoothStep(0f, 1f, 1f - Mathf.Max(s.x - at, at - s.y, 0f) / 45f);
            }
            return widths;
        }
        public float EdgeAt(int i) => edges[Wrap(i)];
        /// <summary>Width of the pavement, or nothing where the wall stands right at the road.</summary>
        public float WalkAt(int i, int side) => WallAt(i, side) - EdgeAt(i);

        void FindWalls()
        {
            for (int s = 0; s < 2; s++)
            {
                var room = new float[Count];
                int reach = Mathf.CeilToInt(Pavement / (Step * Taper));
                for (int i = 0; i < Count; i++)
                {
                    bool narrow = !Map.City || Mathf.Abs(Rise(i)) > .25f || Ledge(i, s * 2 - 1, 20f);
                    foreach (Vector2 b in Map.Barriers) narrow |= At(i) >= b.x && At(i) <= b.y;
                    room[i] = EdgeAt(i) + (narrow ? 0f : Pavement);
                }
                walls[s] = new float[Count];
                for (int i = 0; i < Count; i++)
                {
                    float best = room[i];
                    for (int k = -reach; k <= reach; k++) best = Mathf.Min(best, room[Wrap(i + k)] + Mathf.Abs(k) * Step * Taper);
                    walls[s][i] = best;
                }
            }
        }
        public float WallAt(int i, int side) => walls[side < 0 ? 0 : 1][Wrap(i)];

        /// <summary>True on the roadway of a branch, where the main road's walls and pavements have to make way.</summary>
        public bool InBranch(Vector3 p, float margin = 0f)
        {
            foreach (BranchLayout b in Branches) if (b.Covers(p, margin)) return true;
            return false;
        }
        /// <summary>True where a branch passes through the edge of the main road.</summary>
        public bool Opens(int i, int side, float extra = 0f)
        {
            if (Branches.Length == 0) return false;
            var key = (Wrap(i), side, extra);
            if (!openings.TryGetValue(key, out bool open)) openings[key] = open = InBranch(Beside(i, side * (WallAt(i, side) + .3f)), extra);
            return open;
        }
        readonly Dictionary<(int, int, float), bool> openings = new Dictionary<(int, int, float), bool>();
        /// <summary>True on the main road, between its walls.</summary>
        public bool OnMain(Vector3 p, float margin = 0f)
        {
            int i = Nearest(p, out float side);
            Vector3 d = p - Point(i);
            float across = Vector3.Dot(d, FlatRight(i)), along = Vector3.Dot(d, Forward(i));
            return Mathf.Abs(along) < 7f && Mathf.Abs(across) < WallAt(i, across < 0f ? -1 : 1) + margin;
        }
        public MapDefinition.District DistrictAt(float at)
        {
            MapDefinition.District found = Map.Districts[Map.Districts.Length - 1];
            foreach (MapDefinition.District d in Map.Districts) if (at >= d.From) found = d;
            return found;
        }

        // ------------------------------------------------ land
        void MakeLand()
        {
            float[] Lines(float from, float to)
            {
                var list = new List<float>();
                for (float far = Horizon; far > 200f; far *= .72f) list.Add(from - far);
                for (float x = from; x <= to; x += Cell) list.Add(x);
                for (float far = 200f; far < Horizon * 1.3f; far *= 1.4f) list.Add(to + far);
                list.Sort();
                return list.ToArray();
            }
            gridX = Lines(box.xMin, box.xMax);
            gridZ = Lines(box.yMin, box.yMax);
            land = new float[gridX.Length, gridZ.Length];
            ground = new float[gridX.Length, gridZ.Length];
            int stride = 3;
            var xs = new float[Count / stride]; var zs = new float[xs.Length]; var ys = new float[xs.Length];
            for (int k = 0; k < xs.Length; k++) { xs[k] = Road.Points[k * stride].x; zs[k] = Road.Points[k * stride].z; ys[k] = Road.Land[k * stride]; }
            System.Threading.Tasks.Parallel.For(0, gridX.Length, a =>
            {
                for (int b = 0; b < gridZ.Length; b++)
                {
                    float x = gridX[a], z = gridZ[b], total = 0f, sum = 0f;
                    for (int k = 0; k < xs.Length; k++)
                    {
                        float dx = xs[k] - x, dz = zs[k] - z, d = dx * dx + dz * dz + 40f;
                        float w = 1f / (d * d);
                        total += w; sum += w * ys[k];
                    }
                    land[a, b] = sum / total;
                    ground[a, b] = Shaped(x, z, land[a, b]);
                }
            });
        }

        float Shaped(float x, float z, float y)
        {
            var p = new Vector3(x, 0f, z);
            int near = Nearest(p, out float side);
            float reach = Mathf.Abs(side);
            float open = Map.Shape(x, z, y);
            for (int s = -1; s <= 1; s += 2)
            {
                MapDefinition.Ledge ledge = LedgeAt(near, s);
                float away = side * s;
                if (ledge.To <= 0f || away <= 9f || away >= 170f) continue;
                // Sheer beside the road, easing into sloping banks further out.
                float edge = Mathf.Min(Mathf.Min(At(near) - ledge.From, ledge.To - At(near)), 170f - away);
                float slope = Mathf.Lerp(.5f, 38f, Mathf.InverseLerp(14f, 45f, away));
                return Mathf.Min(open, Mathf.Lerp(open, ledge.Floor, Mathf.SmoothStep(0f, 1f, edge / slope)));
            }
            float result = open;
            // Keep the land just under anything built on it.
            if (Cut(near) && reach < 23f) result = Mathf.Min(result, Point(near).y - 1.6f);
            else if (reach < WallAt(near, side < 0f ? -1 : 1) + Furniture + 6f) result -= Raised(near) ? .12f : Map.City ? .45f : 1.5f;
            else result -= Map.City ? .14f : .3f;
            if (!Raised(near) && reach < 23f) result = Mathf.Min(result, LowestNear(near) - .45f);
            foreach (BranchLayout b in Branches) if (b.Near(p, b.Reach + 7f, out int spot)) result = Mathf.Min(result, b.Points[spot].y - .45f);
            return result;
        }

        /// <summary>Lowest the road gets within one square of land. A corner any higher would come up through a slope as a ramp.</summary>
        float LowestNear(int i)
        {
            int reach = Mathf.CeilToInt(Cell * 1.5f / Step);
            float low = Point(i).y;
            for (int k = -reach; k <= reach; k++) low = Mathf.Min(low, Point(i + k).y);
            return low;
        }

        /// <summary>Nearest road sample by plan distance, and metres right of it. Prefers street level where the route crosses itself.</summary>
        public int Nearest(Vector3 p, out float side)
        {
            int best = 0;
            float bestSqr = float.MaxValue;
            for (int i = 0; i < Count; i += 2)
            {
                float dx = Road.Points[i].x - p.x, dz = Road.Points[i].z - p.z, sqr = dx * dx + dz * dz + (Raised(i) ? 250f : 0f);
                if (sqr < bestSqr) { bestSqr = sqr; best = i; }
            }
            Vector3 d = p - Road.Points[best];
            d.y = 0f;
            side = d.magnitude * Mathf.Sign(Vector3.Dot(d, Road.Rights[best]));
            return best;
        }

        static int Find(float[] lines, float x)
        {
            int i = Array.BinarySearch(lines, x);
            if (i < 0) i = ~i - 1;
            return Mathf.Clamp(i, 0, lines.Length - 2);
        }

        float Read(float[,] map, float x, float z)
        {
            int a = Find(gridX, x), b = Find(gridZ, z);
            float u = Mathf.InverseLerp(gridX[a], gridX[a + 1], x), v = Mathf.InverseLerp(gridZ[b], gridZ[b + 1], z);
            return Mathf.Lerp(Mathf.Lerp(map[a, b], map[a + 1, b], u), Mathf.Lerp(map[a, b + 1], map[a + 1, b + 1], u), v);
        }

        /// <summary>Street level: what the land would be without water, cuttings or drops.</summary>
        public float LandAt(Vector3 p) => Read(land, p.x, p.z);
        /// <summary>The ground you would actually stand on.</summary>
        public float GroundAt(Vector3 p) => Read(ground, p.x, p.z);
        public bool Dry(Vector3 p) => LandAt(p) - GroundAt(p) < 1.7f;

        public void BuildGround()
        {
            var batch = new MeshBatch();
            Material lot = Surfaces.Street, grass = Surfaces.Grass, sand = Surfaces.Sand, rock = Map.City && !Map.Sea ? Surfaces.DarkConcrete : Surfaces.Rock;
            int across = gridX.Length, along = gridZ.Length;
            Vector3 P(int a, int b) => new Vector3(gridX[a], ground[a, b], gridZ[b]);
            for (int a = 0; a < across - 1; a++)
                for (int b = 0; b < along - 1; b++)
                {
                    Vector3 p = P(a, b), q = P(a, b + 1), r = P(a + 1, b + 1), s = P(a + 1, b);
                    if (Map.Sea && Mathf.Max(Mathf.Max(p.y, q.y), Mathf.Max(r.y, s.y)) < Map.SeaLevel - 1.5f) continue;
                    float steep = (Mathf.Max(Mathf.Max(p.y, q.y), Mathf.Max(r.y, s.y)) - Mathf.Min(Mathf.Min(p.y, q.y), Mathf.Min(r.y, s.y))) / (s.x - p.x);
                    Vector3 centre = (p + r) / 2f;
                    Material m = Map.IsBeach(centre.x, centre.z) ? sand : steep > .55f ? rock : Map.City && box.Contains(new Vector2(centre.x, centre.z)) ? lot : grass;
                    Vector2 U(Vector3 v) => new Vector2(v.x, v.z);
                    batch.Quad(m, p, q, r, s, U(p), U(q), U(r), U(s));
                }
            List<GameObject> made = batch.Finish("Ground", Root, Store, false, PlayerCarBuilder.RoadLayer, true);
            foreach (GameObject go in made) if (go.GetComponent<MeshRenderer>().sharedMaterial == rock) go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (!Map.Sea) return;
            GameObject sea = Wiring.Shape(PrimitiveType.Plane, "Water", Root, new Vector3(box.center.x, Map.SeaLevel, box.center.y), new Vector3(560f, 1f, 560f), Surfaces.Water());
            sea.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Material water = Surfaces.Water();
            water.SetTextureScale("_BaseMap", Vector2.one * (5600f / 28f));
            // Cars shoved off a ledge splash down on this.
            var floor = new GameObject("SeaCollider") { layer = PlayerCarBuilder.RoadLayer };
            floor.transform.SetParent(Root, false);
            var solid = floor.AddComponent<BoxCollider>();
            solid.center = new Vector3(box.center.x, Map.SeaLevel - 5.6f, box.center.y);
            solid.size = new Vector3(5600f, 10f, 5600f);
        }

        // ------------------------------------------------ what is taken
        void Spot(Vector3 p, out int a, out int b)
        {
            a = Mathf.Clamp((int)((p.x - markFrom.x) / Mark), 0, taken.GetLength(0) - 1);
            b = Mathf.Clamp((int)((p.z - markFrom.y) / Mark), 0, taken.GetLength(1) - 1);
        }
        public void MarkSpot(Vector3 p, byte what) { Spot(p, out int a, out int b); if (taken[a, b] != Route) taken[a, b] = what; }
        public byte Taken(Vector3 p) { Spot(p, out int a, out int b); return taken[a, b]; }

        /// <summary>Claims a rectangle if all of it is free, dry land.</summary>
        public bool Claim(Vector3 centre, Quaternion turn, float width, float depth, bool dry = true, float border = 0f)
        {
            float w = width / 2f - .4f + border, d = depth / 2f - .4f + border;
            int nx = Mathf.CeilToInt(w * 2f / 2.4f), nz = Mathf.CeilToInt(d * 2f / 2.4f);
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a <= nx; a++)
                    for (int b = 0; b <= nz; b++)
                    {
                        Vector3 p = centre + turn * new Vector3(Mathf.Lerp(-w, w, (float)a / nx), 0f, Mathf.Lerp(-d, d, (float)b / nz));
                        if (pass == 1) MarkSpot(p, Building);
                        else if (width > 8f && Map.Open(p.x, p.z)) return false;
                        else if (Taken(p) != Free || (dry && !Dry(p))) return false;
                    }
            return true;
        }

        /// <summary>True where a side street meets the route, on one side of it. Can count only the ones that carry on at a bend.</summary>
        public bool Mouth(int i, int side, float extra = 0f, bool turnsOnly = false)
        {
            Vector3 p = Beside(i, side * (WallAt(i, side) + 1.5f));
            foreach (Street s in Streets)
            {
                if (turnsOnly && s.Crossing) continue;
                Vector3 d = p - s.Origin;
                d.y = 0f;
                if (d.sqrMagnitude > 8100f) continue;
                float along = Vector3.Dot(d, s.Dir), across = Vector3.Dot(d, Vector3.Cross(Vector3.up, s.Dir));
                if (Mathf.Abs(across) < s.Half + 1.6f + extra && along > 0f && along < 90f) return true;
            }
            return false;
        }
    }
}
