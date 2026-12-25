using System.Collections.Generic;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Fills the land with buildings made from the kit. Each part of town picks its own styles and heights. First it
    /// claims all the plots, then it raises them, because a wall is only modelled where somebody can see it.
    /// </summary>
    public class KitBuilder
    {
        // ------------------------------------------------ settings
        const int InfillTries = 5200, Tall = 60;
        /// <summary>Metres of air between buildings and a road that is up on a bridge or a hill.</summary>
        const float BridgeGap = 12.5f;
        const int BridgeFloors = 6, ModelledFloors = 9;
        /// <summary>How near the road a wall has to be to get modelled: on the route, down a side street, and behind those.</summary>
        const float SeenRoute = 95f, SeenStreet = 62f, SeenBehind = 48f;
        /// <summary>The most floors each style looks right with: glass, stone, brick, concrete, works.</summary>
        static readonly int[] Tallest = { 70, 24, 10, 34, 6 };
        /// <summary>How tall landmarks stand. Buildings near them, behind them and before them stay low, as seen from the straight that points at each.</summary>
        static readonly Dictionary<string, float> LandmarkHeights = new Dictionary<string, float> { ["MeridianTower"] = 275f, ["Gasholder"] = 60f, ["PowerStation"] = 80f, ["ClockTower"] = 95f, ["ExchangeDome"] = 70f };
        const float InFront = .3f, Around = .45f, Straight = 7f, Wedge = 14f, SightFar = 1000f, Near = 90f, LowLandmark = 75f, LeftOut = .5f;
        /// <summary>Groups of towers on the skyline: how many, how wide, and how tall in the middle. Between them it is low and open.</summary>
        const int Clusters = 8, ClusterTowers = 13, LowTries = 260;
        const float ClusterWide = 210f;
        // ------------------------------------------------
        const int Glass = 0, Stone = 1, Brick = 2, Concrete = 3, Works = 4;

        class Plot
        {
            public Vector3 Spot; public Quaternion Turn; public int Bays, Deep, Floors, Style; public float Street = float.NaN; public float Reach = SeenBehind; public bool Front, Far;
            public float Width => Bays * KitAssets.Bay;
            public float Depth => Deep * KitAssets.Bay;
            public Vector3 Corner(float x, float z) => Spot + Turn * new Vector3(x * Width / 2f, 0f, z * Depth / 2f);
        }

        readonly World w;
        readonly MapDefinition map;
        readonly KitBatch batch = new KitBatch();
        readonly List<Plot> plots = new List<Plot>();
        readonly List<(Vector3 A, Vector3 B, float Y, int Style)> fences = new List<(Vector3, Vector3, float, int)>();
        readonly List<Vector3> eyes = new List<Vector3>();
        readonly List<(Vector3 Eye, Vector3 Mark, float High)> sights = new List<(Vector3, Vector3, float)>();
        readonly Dictionary<string, KitAssets.Piece>[] kit = new Dictionary<string, KitAssets.Piece>[KitAssets.Styles.Length];
        readonly Dictionary<string, KitAssets.Piece> roof;
        int lastStyle = -1, lastSign = -1;
        public int Made { get; private set; }

        public KitBuilder(World world)
        {
            w = world; map = world.Map;
            for (int i = 0; i < kit.Length; i++) kit[i] = KitAssets.Model(KitAssets.Styles[i]);
            roof = KitAssets.Model("Roof");
        }

        public void Build()
        {
            Look();
            foreach (int side in new[] { -1, 1 }) AlongRoute(side);
            foreach (World.Street s in w.Streets) AlongStreet(s);
            foreach (BranchLayout b in w.Branches) if (!b.Map.Detour) foreach (int side in new[] { -1, 1 }) AlongBranch(b, side);
            Infill();
            Skyline();
            foreach (Plot p in plots) Raise(p);
            foreach (var f in fences) Fence(f.A, f.B, f.Y, f.Style);
            batch.Finish(w);
            Debug.Log($"[Slamway] {map.Scene} kit: {plots.Count} buildings, {fences.Count} yard walls, {batch.Triangles[0] / 1000}k modelled, {batch.Triangles[1] / 1000}k flat stand-ins, {batch.Triangles[2] / 1000}k plain, {batch.Triangles[3] / 1000}k skyline triangles, {batch.Renderers} meshes");
        }

        // ------------------------------------------------ who can see what
        void Look()
        {
            int every = Mathf.Max(1, Mathf.RoundToInt(12f / w.Step));
            for (int i = 0; i < w.Count; i += every) if (!w.Tunnel(i)) eyes.Add(w.Point(i));
            foreach (BranchLayout b in w.Branches) for (int i = 0; i < b.Points.Length; i += every) eyes.Add(b.Points[i]);
            foreach (MapDefinition.Landmark l in map.Landmarks)
            {
                float high = High(l.Model);
                var mark = new Vector3(l.X, 0f, l.Z);
                mark.y = w.LandAt(mark);
                for (int i = 0; i < w.Count; i += every * 2)
                {
                    Vector3 d = mark - w.Point(i);
                    d.y = 0f;
                    if (d.magnitude > 60f && d.magnitude < SightFar && Vector3.Angle(w.Forward(i), d) < Straight) sights.Add((w.Point(i) + Vector3.up * 1.6f, mark, high));
                }
            }
        }

        /// <summary>
        /// The height a building may reach here without hiding a landmark, or crowding its outline, from the road that points
        /// at it. Low is set beside landmarks that are not tall themselves. Buildings on the street only mind what is straight ahead.
        /// </summary>
        float SightLine(Vector3 spot, float radius, bool street, out bool low)
        {
            float best = 1e6f;
            low = false;
            if (!street)
                foreach (MapDefinition.Landmark l in map.Landmarks)
                    if (new Vector2(l.X - spot.x, l.Z - spot.z).magnitude < Near + radius) best = Mathf.Min(best, w.LandAt(spot) + High(l.Model) * Around);
            foreach (var s in sights)
            {
                Vector3 to = s.Mark - s.Eye, d = spot - s.Eye;
                to.y = d.y = 0f;
                float length = to.magnitude, along = Vector3.Dot(d, to / length), aside = Mathf.Abs(Vector3.Cross(to / length, d).y);
                if (along < 8f) continue;
                float share = along / length;
                bool ahead = share < 1f && aside < radius + 9f;
                if (!ahead && (street || aside - radius > along * Mathf.Tan(Wedge * Mathf.Deg2Rad))) continue;
                best = Mathf.Min(best, Mathf.LerpUnclamped(s.Eye.y, s.Mark.y + s.High * (ahead ? InFront : Around), share));
                low |= share > 1f && s.High < LowLandmark;
            }
            return best;
        }

        static float High(string landmark) => LandmarkHeights.TryGetValue(landmark, out float high) ? high : 45f;

        /// <summary>Lowers a building to what the view allows, or says no.</summary>
        bool Fit(Plot p, int least)
        {
            float limit = SightLine(p.Spot, p.Width / 2f, p.Front, out bool low);
            if (low && w.Chance(LeftOut)) return false;
            p.Floors = Mathf.Min(p.Floors, Mathf.FloorToInt((limit - w.LandAt(p.Spot) - KitAssets.Street - 1.5f) / KitAssets.Floor));
            if (p.Front) p.Floors = Mathf.Max(p.Floors, least);
            return p.Floors >= least;
        }

        bool Seen(Vector3 middle, Vector3 outward, float reach)
        {
            foreach (Vector3 eye in eyes)
            {
                Vector3 d = eye - middle;
                d.y = 0f;
                if (d.sqrMagnitude < reach * reach && Vector3.Dot(d.normalized, outward) > .12f) return true;
            }
            return false;
        }

        // ------------------------------------------------ choosing
        int Style(float[] mix)
        {
            for (int tries = 0; ; tries++)
            {
                float total = 0f;
                foreach (float m in mix) total += m;
                float r = w.Range(0f, total);
                int style = 0;
                while (style < mix.Length - 1 && (r -= mix[style]) >= 0f) style++;
                if (style == lastStyle && tries < 2 && w.Chance(.6f)) continue;
                return lastStyle = style;
            }
        }
        int Floors(Vector2Int range, int style, float power = 1.35f) => Mathf.Min(Tallest[style], Mathf.RoundToInt(Mathf.Lerp(range.x, range.y, Mathf.Pow((float)w.Random.NextDouble(), power))));
        /// <summary>A few centimetres either way, so ledges that run into the neighbours never lie in the same plane and flicker.</summary>
        float Uneven() => w.Range(0f, .16f);
        int Even(int low, int high) => w.Random.Next(low / 2, high / 2 + 1) * 2;
        MapDefinition.District District(Vector3 p) => w.DistrictAt(w.At(w.Nearest(p, out _)));

        // ------------------------------------------------ where they go
        bool Claim(Plot p, bool dry = true, float border = 0f)
        {
            foreach (float x in new[] { -1f, 0f, 1f }) foreach (float z in new[] { -1f, 0f, 1f })
            {
                Vector3 c = p.Corner(x, z);
                if (map.Open(c.x, c.z)) return false;
            }
            if (!w.Claim(p.Spot, p.Turn, p.Width, p.Depth, dry, border)) return false;
            if (p.Front) Fit(p, 2);
            plots.Add(p);
            Made++;
            return true;
        }

        void AlongRoute(int side)
        {
            Plot last = null;
            for (float at = 0f; at < w.Road.Length - 12f;)
            {
                int i = w.Index(at + 9f);
                if (w.Cut(i)) { at += 6f; last = null; continue; }
                MapDefinition.District town = w.DistrictAt(at);
                bool bridge = w.Raised(i);
                int style = Style(town.Mix), floors = Floors(town.Floors, style);
                if (bridge) floors = Mathf.Min(floors, BridgeFloors);
                Plot made = null;
                // The widest that fits, so corners get closed up with narrow ones.
                int widest = w.Bend(i) ? Even(4, 6) : Even(4, 10);
                foreach (int bays in new[] { widest, 4, 2 })
                {
                    if (bays > widest) continue;
                    i = w.Index(at + bays * KitAssets.Bay / 2f);
                    float front = w.Raised(i) ? Mathf.Max(17.6f, w.WallAt(i, side) + BridgeGap) : w.WallAt(i, side) + World.Furniture + .3f;
                    foreach (float back in new[] { 0f, 1.5f, 4f, 8f })
                    {
                        foreach (int deep in new[] { Even(4, 6), 4, 2 })
                        {
                            var plot = new Plot
                            {
                                Bays = bays, Deep = deep, Floors = bays < 4 ? Mathf.Min(floors, 7) : floors, Style = style, Front = true, Reach = SeenRoute, Street = w.Raised(i) ? float.NaN : w.Point(i).y,
                                Turn = Quaternion.LookRotation(w.FlatRight(i) * side), // -z faces the road
                                Spot = w.Beside(i, side * (front + back + Uneven() + deep * KitAssets.Bay / 2f))
                            };
                            if (Claim(plot)) { made = plot; break; }
                        }
                        if (made != null) break;
                    }
                    if (made != null) break;
                }
                if (made == null) { at += 3f; continue; }
                if (last != null) Close(last, made, i, side);
                last = made;
                at += made.Width + (w.Chance(.08f) ? 4.5f : .05f);
            }
        }

        /// <summary>A wall across the gap between two neighbours, unless a street or shortcut goes through it.</summary>
        void Close(Plot a, Plot b, int i, int side)
        {
            float best = 1e9f;
            Vector3 from = default, to = default;
            foreach (float x in new[] { -1f, 1f }) foreach (float y in new[] { -1f, 1f })
            {
                Vector3 p = a.Corner(x, -1f), q = b.Corner(y, -1f);
                if ((p - q).sqrMagnitude < best) { best = (p - q).sqrMagnitude; from = p; to = q; }
            }
            float gap = Mathf.Sqrt(best);
            if (gap < .5f || gap > 16f) return;
            for (float t = .1f; t < 1f; t += .2f)
            {
                Vector3 p = Vector3.Lerp(from, to, t);
                byte taken = w.Taken(p);
                if (taken == World.Route || taken == World.Side || w.InBranch(p, 2.5f) || w.Mouth(w.Nearest(p, out _), side, 1f)) return;
            }
            fences.Add((from, to, w.Raised(i) ? w.LandAt(from) : w.Point(i).y, a.Style));
        }

        void AlongStreet(World.Street s)
        {
            Vector3 right = Vector3.Cross(Vector3.up, s.Dir);
            MapDefinition.District town = w.DistrictAt(s.At);
            foreach (int side in new[] { -1, 1 })
                for (float at = s.Start - 6f; at < s.Length + 14f;)
                {
                    int style = Style(town.Mix);
                    var plot = new Plot { Bays = Even(4, 8), Deep = Even(4, 6), Style = style, Floors = Floors(town.Floors, style), Front = true, Reach = SeenStreet, Turn = Quaternion.LookRotation(right * side) };
                    bool made = false;
                    foreach (int bays in new[] { plot.Bays, 4, 2 })
                    {
                        plot.Bays = Mathf.Min(plot.Bays, bays);
                        plot.Spot = s.Origin + s.Dir * (at + plot.Width / 2f) + right * (side * (s.Half + World.Furniture + .3f + Uneven() + plot.Depth / 2f));
                        plot.Street = w.LandAt(plot.Corner(0f, -1f));
                        if (made = Claim(plot)) break;
                    }
                    at += made ? plot.Width + .05f : 3f;
                }
            // Something to look at down the far end.
            {
                int style = Style(town.Mix);
                var plot = new Plot { Bays = 10, Deep = 6, Style = style, Floors = Mathf.Min(Tallest[style], Floors(town.Floors, style) + 3), Front = true, Reach = SeenStreet, Turn = Quaternion.LookRotation(s.Dir) };
                plot.Spot = s.Origin + s.Dir * (s.Length + 7f + plot.Depth / 2f);
                plot.Street = w.LandAt(plot.Spot);
                Claim(plot);
            }
        }

        /// <summary>Backs of buildings, close up behind the walls of a shortcut.</summary>
        void AlongBranch(BranchLayout b, int side)
        {
            bool yard = b.Map.Look == MapDefinition.Way.GoodsYard;
            float[] mix = yard ? new[] { 0f, 0f, 1.5f, 1f, 5f } : new[] { 0f, 3f, 4f, .6f, 0f };
            float step = b.Length / (b.Points.Length - 1);
            for (float at = 6f; at < b.Length - 12f;)
            {
                int style = Style(mix), bays = Even(4, 8);
                bool made = false;
                foreach (int n in new[] { bays, 4, 2 })
                {
                    if (n > bays) continue;
                    int i = b.Clamp(Mathf.RoundToInt((at + n * KitAssets.Bay / 2f) / step));
                    var plot = new Plot
                    {
                        Bays = n, Deep = 4, Style = style, Floors = yard ? w.Random.Next(2, 5) : w.Random.Next(3, 7), Front = false, Street = b.Points[i].y,
                        Turn = Quaternion.LookRotation(b.Rights[i] * side), Spot = b.Points[i] + b.Rights[i] * (side * (b.Reach + .8f + Uneven() + 2f * KitAssets.Bay))
                    };
                    if (!Claim(plot)) continue;
                    at += plot.Width + .05f;
                    made = true;
                    break;
                }
                if (!made) at += 3f;
            }
        }

        Rect Bounds(float extra)
        {
            Vector2 min = Vector2.one * 1e6f, max = -min;
            foreach (Vector3 p in w.Road.Points) { min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z)); }
            return Rect.MinMaxRect(min.x - extra, min.y - extra, max.x + extra, max.y + extra);
        }

        void Infill()
        {
            Rect area = Bounds(300f);
            for (int n = 0; n < InfillTries; n++)
            {
                var spot = new Vector3(w.Range(area.xMin, area.xMax), 0f, w.Range(area.yMin, area.yMax));
                if (w.Taken(spot) != World.Free) continue;
                int near = w.Nearest(spot, out float side);
                MapDefinition.District town = w.DistrictAt(w.At(near));
                int style = Style(town.Mix);
                var plot = new Plot { Spot = spot, Bays = Even(6, 14), Deep = Even(6, 12), Style = style, Floors = Rough(town.Tall, style, spot), Turn = Quaternion.Euler(0f, 90f * w.Random.Next(4), 0f) };
                float closest = (w.Raised(near) ? w.WallAt(near, side < 0f ? -1 : 1) + BridgeGap + 6f : 24f) + plot.Depth / 2f;
                if (Mathf.Abs(side) < closest) continue;
                if (!Fit(plot, 1)) continue;
                plot.Street = w.LandAt(spot);
                Claim(plot, true, 2f);
            }
        }

        /// <summary>Tall in some places and low in others, block by block, so the roofs never line up.</summary>
        int Rough(Vector2Int range, int style, Vector3 at)
        {
            float hill = Mathf.PerlinNoise(at.x / 170f + 31.7f, at.z / 170f + 8.3f), share = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.35f, .8f, hill));
            float high = Mathf.Lerp(Mathf.Lerp(range.x, range.y, .25f), range.y, share);
            return Mathf.Min(Tallest[style], Mathf.RoundToInt(Mathf.Lerp(range.x * .7f, high, Mathf.Pow((float)w.Random.NextDouble(), 1.3f))));
        }

        /// <summary>Groups of towers a long way off, with low roofs and open sky between them.</summary>
        void Skyline()
        {
            Rect inner = Bounds(320f), outer = Bounds(1250f);
            var placed = new List<Vector2>();
            float[] mix = { 3f, 2f, 0f, 3f, 0f };
            void Stand(Vector2 flat, float floors, float apart)
            {
                if (inner.Contains(flat) || !outer.Contains(flat)) return;
                var spot = new Vector3(flat.x, 0f, flat.y);
                if (!w.Dry(spot)) return;
                foreach (Vector2 p in placed) if ((p - flat).sqrMagnitude < apart * apart) return;
                int style = Style(mix);
                var plot = new Plot { Spot = spot, Bays = Even(8, 14), Deep = Even(8, 12), Style = style, Floors = Mathf.Min(Tallest[style], Mathf.RoundToInt(floors)), Turn = Quaternion.Euler(0f, 90f * w.Random.Next(4), 0f), Street = w.LandAt(spot), Far = true };
                if (!Fit(plot, 2)) return;
                placed.Add(flat);
                plots.Add(plot);
                Made++;
            }
            for (int c = 0; c < Clusters; c++)
            {
                // Spread round the compass, unevenly.
                float turn = (c + w.Range(-.3f, .3f)) * Mathf.PI * 2f / Clusters, peak = w.Range(.55f, 1f) * Tall;
                var way = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn));
                Vector2 middle = outer.center + Vector2.Scale(way, inner.size / 2f) * w.Range(1.25f, 1.6f) + way * 120f;
                for (int n = 0; n < ClusterTowers; n++)
                {
                    float away = Mathf.Sqrt((float)w.Random.NextDouble()), round = w.Range(0f, Mathf.PI * 2f);
                    Stand(middle + new Vector2(Mathf.Cos(round), Mathf.Sin(round)) * (away * ClusterWide), Mathf.Lerp(peak, peak * .3f, away) * w.Range(.6f, 1.05f), 54f);
                }
            }
            for (int n = 0; n < LowTries; n++) Stand(new Vector2(w.Range(outer.xMin, outer.xMax), w.Range(outer.yMin, outer.yMax)), w.Range(3f, 13f), 95f);
        }

        // ------------------------------------------------ one building
        struct Side { public Vector3 Origin, Right, Out; public int Bays; }

        static Side[] Sides(Vector3 centre, Quaternion turn, int bays, int deep)
        {
            var sides = new Side[4];
            for (int k = 0; k < 4; k++)
            {
                Quaternion q = turn * Quaternion.Euler(0f, k * 90f, 0f);
                int across = k % 2 == 0 ? bays : deep, back = k % 2 == 0 ? deep : bays;
                Vector3 r = q * Vector3.right, o = q * Vector3.back;
                sides[k] = new Side { Right = r, Out = o, Bays = across, Origin = centre + o * (back * KitAssets.Bay / 2f) - r * (across * KitAssets.Bay / 2f) };
            }
            return sides;
        }

        void Raise(Plot p)
        {
            float low = float.MaxValue, high = float.MinValue;
            foreach (float x in new[] { -1f, 1f }) foreach (float z in new[] { -1f, 1f })
            {
                float y = w.LandAt(p.Corner(x, z));
                low = Mathf.Min(low, y); high = Mathf.Max(high, y);
            }
            if (!float.IsNaN(p.Street)) high = Mathf.Max(p.Street, Mathf.Min(high, p.Street + 1.2f));
            Vector3 centre = p.Spot;
            centre.y = high + .1f;

            Side[] sides = Sides(centre, p.Turn, p.Bays, p.Deep);
            var modelled = new bool[4];
            bool any = false;
            var hidden = new bool[4];
            if (!p.Far)
                for (int k = 0; k < 4; k++)
                {
                    Vector3 middle = sides[k].Origin + sides[k].Right * (sides[k].Bays * KitAssets.Bay / 2f);
                    // Nobody sees the side that stands against the neighbours.
                    if (k != 0)
                    {
                        int against = 0;
                        foreach (float t in new[] { -.35f, 0f, .35f }) if (w.Taken(middle + sides[k].Right * (t * sides[k].Bays * KitAssets.Bay) + sides[k].Out * 2.2f) == World.Building) against++;
                        hidden[k] = against >= 2;
                    }
                    any |= modelled[k] = !hidden[k] && Seen(middle, sides[k].Out, p.Reach);
                }
            batch.Begin(centre, any, p.Far);

            // Foundations reach down to the lowest corner on a slope.
            float drop = centre.y - low + 1f;
            if (drop > 1.05f)
                foreach (Side s in sides)
                    for (float y = 0f; y < drop; y += 1.7f)
                    {
                        float tall = Mathf.Min(1.7f, drop - y);
                        batch.Quad(p.Style, s.Origin + Vector3.down * (y + tall), s.Right * (s.Bays * KitAssets.Bay), Vector3.up * tall, new Rect(0f, KitAssets.PlainAt + .1f, s.Bays * KitAssets.Bay, tall), true, true);
                    }

            for (int k = 0; k < 4; k++) StreetFront(p, sides[k], k, modelled[k], any);

            bool tiers = p.Floors > 18;
            int bays = p.Bays, deep = p.Deep, left = p.Floors;
            float top = centre.y + KitAssets.Street;
            for (int tier = 0; tier < (tiers ? 3 : 1); tier++)
            {
                int part = tier == 2 || !tiers ? left : Mathf.RoundToInt(p.Floors * (tier == 0 ? .5f : .3f));
                left -= part;
                Side[] walls = Sides(new Vector3(centre.x, top, centre.z), p.Turn, bays, deep);
                for (int k = 0; k < 4; k++) Windows(p.Style, walls[k], part, tier == 0 && modelled[k]);
                if (tier == 0 && modelled[0] && p.Front && (p.Style == Brick || p.Style == Works) && part <= 10 && w.Chance(.6f)) FireEscape(p.Style, walls[0], part);
                top += part * KitAssets.Floor;
                Lid(p, new Vector3(centre.x, top, centre.z), bays, deep);
                if (left <= 0) break;
                bays = Mathf.Max(4, bays - (bays > 8 ? 4 : 2)); deep = Mathf.Max(4, deep - (deep > 8 ? 4 : 2));
                top += .35f;
            }
            if (!p.Far) RoofThings(p, new Vector3(centre.x, top + .35f, centre.z), bays, deep);
            if (p.Floors <= 30) return;
            // Mast with a warning light.
            w.Small.Tube(Surfaces.Steel, new Vector3(centre.x, top, centre.z), new Vector3(centre.x, top + 16f, centre.z), .35f, .08f, 6);
            w.Small.Box(Surfaces.RedLight, new Vector3(centre.x, top + 16.2f, centre.z), p.Turn, Vector3.one * .7f, "");
        }

        void StreetFront(Plot p, Side s, int k, bool modelled, bool any)
        {
            int units = s.Bays / 2, last = -1;
            if (!any)
            {
                // Far from anywhere: one long picture.
                batch.Quad(p.Style, s.Origin, s.Right * (s.Bays * KitAssets.Bay), Vector3.up * KitAssets.Street, new Rect(w.Random.Next(4) * KitAssets.Unit, 0f, s.Bays * KitAssets.Bay, KitAssets.Street), true, true);
                return;
            }
            int entrance = k == 0 && p.Front ? w.Random.Next(units) : -1;
            for (int i = 0; i < units; i++)
            {
                int pick;
                if (i == entrance) pick = 2;
                else if (k == 0 && p.Front) { do pick = new[] { 0, 1, 0, 3 }[w.Random.Next(4)]; while (pick == last && units > 2 && w.Chance(.7f)); }
                else pick = w.Chance(.75f) ? 3 : 1;
                last = pick;
                Vector3 at = s.Origin + s.Right * (i * KitAssets.Unit);
                batch.Quad(p.Style, at, s.Right * KitAssets.Unit, Vector3.up * KitAssets.Street, new Rect(pick * KitAssets.Unit, 0f, KitAssets.Unit, KitAssets.Street), !modelled, true);
                if (modelled) batch.Add(p.Style, kit[p.Style]["Street" + pick], at, s.Right, s.Out, default, 0f, true, false, Ends(i, units), KitAssets.Unit);
                if (k != 0 || !p.Front || !modelled) continue;
                bool shop = pick < 2 && (p.Style == Stone || p.Style == Brick || p.Style == Concrete);
                if (shop && w.Chance(.6f)) Name(at, s);
                Vector3 middle = at + s.Right * (KitAssets.Unit / 2f);
                if (shop && p.Style != Concrete && w.Chance(.3f)) batch.Add(p.Style, roof["Awning"], middle + s.Out * .05f, s.Right, s.Out);
                else if (pick == 2 && p.Style == Glass) batch.Add(p.Style, roof["Canopy"], middle + s.Out * .34f, s.Right, s.Out);
            }
        }

        static int Ends(int i, int count) => (i == 0 ? 1 : 0) | (i == count - 1 ? 2 : 0);

        /// <summary>A painted board over the shop. Never the same one twice running.</summary>
        void Name(Vector3 at, Side s)
        {
            const float wide = 5.2f, tall = .65f, trim = .02f;
            lastSign = (lastSign + 1 + w.Random.Next(9)) % 32;
            float x = lastSign % 2 * wide, y = lastSign / 2 * tall;
            batch.Quad(KitBatch.SignStyle, at + s.Right * .4f + Vector3.up * 3.56f + s.Out * .215f, s.Right * wide, Vector3.up * tall, Rect.MinMaxRect(x + trim, y + trim, x + wide - trim, y + tall - trim), true, true, KitAssets.SignSheet);
        }

        void Windows(int style, Side s, int floors, bool modelled)
        {
            int across = w.Random.Next(8), up = w.Random.Next(4), built = modelled ? Mathf.Min(floors, ModelledFloors) : 0;
            float wide = s.Bays * KitAssets.Bay;
            void Flat(int from, int to, bool near, bool afar)
            {
                for (int f = from; f < to;)
                {
                    int row = (f + up) % 4, n = Mathf.Min(4 - row, to - f);
                    batch.Quad(style, s.Origin + Vector3.up * (f * KitAssets.Floor), s.Right * wide, Vector3.up * (n * KitAssets.Floor), new Rect(across * KitAssets.Bay, KitAssets.FloorsAt + row * KitAssets.Floor, wide, n * KitAssets.Floor), near, afar);
                    f += n;
                }
            }
            Flat(0, floors, false, true);
            Flat(built, floors, true, false);
            KitAssets.Piece bay = kit[style]["Bay"];
            for (int f = 0; f < built; f++)
                for (int i = 0; i < s.Bays; i++)
                    batch.Add(style, bay, s.Origin + s.Right * (i * KitAssets.Bay) + Vector3.up * (f * KitAssets.Floor), s.Right, s.Out, new Vector2((i + across) % 8 * KitAssets.Bay, (f + up) % 4 * KitAssets.Floor) / KitAssets.Tile, 0f, true, false, Ends(i, s.Bays), KitAssets.Bay);
        }

        void FireEscape(int style, Side s, int floors)
        {
            float x = (w.Random.Next(1, Mathf.Max(2, s.Bays - 1)) + .5f) * KitAssets.Bay;
            for (int f = 0; f < floors; f++) batch.Add(style, roof["FireEscape"], s.Origin + s.Right * x + Vector3.up * (f * KitAssets.Floor + .3f), s.Right, s.Out);
        }

        /// <summary>The cornice and parapet round the top, and the roof inside it.</summary>
        void Lid(Plot p, Vector3 c, int bays, int deep)
        {
            foreach (Side s in Sides(c, p.Turn, bays, deep)) batch.Add(p.Style, kit[p.Style]["Cornice"], s.Origin, s.Right, s.Out, new Vector2(w.Random.Next(8) / 8f, 0f), s.Bays * KitAssets.Bay, true, true);
            float wide = bays * KitAssets.Bay, back = deep * KitAssets.Bay;
            batch.Quad(p.Style, c + p.Turn * new Vector3(-wide / 2f, .35f, -back / 2f), p.Turn * Vector3.right * wide, p.Turn * Vector3.forward * back, new Rect(0f, KitAssets.TrimAt + .1f, wide * .4f, .6f), true, true);
        }

        void RoofThings(Plot p, Vector3 c, int bays, int deep)
        {
            float wide = bays * KitAssets.Bay, back = deep * KitAssets.Bay;
            Vector3 right = p.Turn * Vector3.right, outward = p.Turn * Vector3.back;
            void Put(string name, float x, float fromFront, bool afar, bool sideways = false)
            {
                Vector3 at = c + right * (x * wide) + outward * (back / 2f - fromFront);
                batch.Add(p.Style, roof[name], at, sideways ? outward : right, sideways ? -right : outward, default, 0f, true, afar);
            }
            // The biggest things stand near the front, where they break up the skyline.
            Put("Hut", w.Range(-.2f, .2f), w.Range(.45f, .6f) * back, true);
            bool tank = p.Floors < 16 && p.Style != Glass && p.Style != Concrete && w.Chance(.45f);
            if (tank) Put("Tank", w.Chance(.5f) ? -.3f : .3f, 3f, true);
            if (p.Style == Brick || p.Style == Works) Put("Chimney", w.Chance(.5f) ? -.42f : .42f, w.Range(2f, back - 2f), true, true);
            else Put("Cooler", w.Range(-.25f, .25f), 3.2f, true);
            if (!batch.Modelled) return;
            Put("Vents", w.Range(-.1f, .1f), 2f, false);
            Put("Duct", w.Range(-.12f, .12f), back * .75f, false);
            if (w.Chance(.4f)) Put("Aerial", w.Range(-.4f, .4f), 2.2f, false);
        }

        /// <summary>A yard wall with a coping, plain on both sides.</summary>
        void Fence(Vector3 a, Vector3 b, float y, int style)
        {
            const float tall = 3.7f;
            a.y = b.y = y - .5f;
            Vector3 right = b - a;
            float wide = right.magnitude;
            batch.Begin((a + b) / 2f, true, false);
            for (int k = 0; k < 2; k++)
            {
                Vector3 from = k == 0 ? a : b, along = k == 0 ? right : -right, outward = Vector3.Cross(Vector3.up, along).normalized * -.15f;
                for (float h = 0f; h < tall; h += 1.85f)
                    batch.Quad(style, from - outward + Vector3.up * h, along, Vector3.up * 1.85f, new Rect(0f, KitAssets.PlainAt + .08f, wide, 1.85f), true, true);
                batch.Quad(style, from - outward * 1.6f + Vector3.up * tall, along, Vector3.up * .25f, new Rect(0f, KitAssets.TrimAt + .2f, wide, .25f), true, true);
            }
            Vector3 deep = Vector3.Cross(right, Vector3.up).normalized * .48f;
            batch.Quad(style, a - deep / 2f + Vector3.up * (tall + .25f), right, deep, new Rect(0f, KitAssets.TrimAt + .2f, wide, .4f), true, true);
        }
    }
}
