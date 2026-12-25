using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Fills the land round the streets: shops and flats along the pavement, taller blocks behind, a skyline beyond.</summary>
    public class BuildingBuilder
    {
        // ------------------------------------------------ settings
        const float Floor = 3.4f, Bay = 3f, ShopHeight = 4.5f;
        const int InfillTries = 5200, SkylineTries = 900, ParkedCars = 46;
        static readonly string[] Parked = { "TrafficSedan_blue", "TrafficSedan_teal", "TrafficSedan_white", "TrafficVan_sky", "TrafficPickup_green" };
        // ------------------------------------------------
        enum Kind { Glass, Office, Brick, Homes }

        readonly World w;
        readonly MapDefinition map;
        readonly Material concrete = Surfaces.Concrete, dark = Surfaces.DarkConcrete, steel = Surfaces.Steel, black = Surfaces.DarkSteel, roof = Surfaces.Roof;
        public int Made { get; private set; }

        public BuildingBuilder(World world) { w = world; map = world.Map; }

        public void Build()
        {
            if (map.Kit)
            {
                var kit = new KitBuilder(w);
                kit.Build();
                Made = kit.Made;
                Park();
                return;
            }
            if (map.City)
            {
                foreach (int side in new[] { -1, 1 }) AlongRoute(side);
                foreach (World.Street s in w.Streets) AlongStreet(s);
                Park();
            }
            Infill();
            Skyline();
        }

        Kind Pick()
        {
            float total = 0f;
            foreach (float m in map.Mix) total += m;
            float r = w.Range(0f, total);
            for (int i = 0; i < 4; i++) if ((r -= map.Mix[i]) < 0f) return (Kind)i;
            return Kind.Office;
        }

        Material Wall(Kind kind) => kind == Kind.Homes && map.Pastel ? Surfaces.Pastel(w.Random.Next(5)) : Surfaces.Facade((int)kind);
        int Floors(Vector2Int range) => Mathf.RoundToInt(Mathf.Lerp(range.x, range.y, Mathf.Pow((float)w.Random.NextDouble(), 1.5f)));

        // ------------------------------------------------ where they go
        void AlongRoute(int side)
        {
            for (float at = 0f; at < w.Road.Length - 12f;)
            {
                float width = w.Random.Next(5, 11) * Bay, depth = w.Range(13f, 22f);
                int i = w.Index(at + width / 2f);
                if (w.Cut(i)) { at += 6f; continue; }
                float front = w.Raised(i) ? 17.6f : w.WallAt(i, side) + World.Furniture + .3f;
                bool placed = false;
                foreach (float back in new[] { 0f, 2.5f, 6f, 11f })
                {
                    Vector3 spot = w.Beside(i, side * (front + back + depth / 2f));
                    Quaternion turn = Quaternion.LookRotation(w.FlatRight(i) * side); // -z faces the road
                    if (!w.Claim(spot, turn, width, depth)) continue;
                    Raise(spot, turn, width, depth, Floors(map.Floors), Pick(), true, w.Raised(i) ? float.NaN : w.Point(i).y);
                    placed = true;
                    break;
                }
                at += placed ? width + (w.Chance(.12f) ? 4.5f : .05f) : 3f;
            }
        }

        void AlongStreet(World.Street s)
        {
            Vector3 right = Vector3.Cross(Vector3.up, s.Dir);
            foreach (int side in new[] { -1, 1 })
                for (float at = s.Start - 6f; at < s.Length + 14f;)
                {
                    float width = w.Random.Next(4, 9) * Bay, depth = w.Range(11f, 18f);
                    Vector3 spot = s.Origin + s.Dir * (at + width / 2f) + right * (side * (s.Half + World.Furniture + .3f + depth / 2f));
                    Quaternion turn = Quaternion.LookRotation(right * side);
                    if (!w.Claim(spot, turn, width, depth)) { at += 3f; continue; }
                    Raise(spot, turn, width, depth, Floors(map.Floors), Pick(), true, w.LandAt(spot - turn * Vector3.forward * depth / 2f));
                    at += width + .05f;
                }
            // Something to look at down the far end.
            {
                float width = 27f, depth = 18f;
                Vector3 spot = s.Origin + s.Dir * (s.Length + 7f + depth / 2f);
                Quaternion turn = Quaternion.LookRotation(s.Dir);
                if (w.Claim(spot, turn, width, depth)) Raise(spot, turn, width, depth, Floors(map.Floors) + 4, Pick(), true, w.LandAt(spot));
            }
        }

        Rect Bounds(float extra)
        {
            Vector2 min = Vector2.one * 1e6f, max = -min;
            foreach (Vector3 p in w.Road.Points) { min = Vector2.Min(min, new Vector2(p.x, p.z)); max = Vector2.Max(max, new Vector2(p.x, p.z)); }
            return Rect.MinMaxRect(min.x - extra, min.y - extra, max.x + extra, max.y + extra);
        }

        float RouteDistance(Vector3 p)
        {
            Vector3 q = w.Point(w.Nearest(p, out _)) - p;
            q.y = 0f;
            return q.magnitude;
        }

        void Infill()
        {
            Rect area = Bounds(300f);
            float closest = map.City ? 24f : 62f;
            for (int n = 0; n < InfillTries; n++)
            {
                var spot = new Vector3(w.Range(area.xMin, area.xMax), 0f, w.Range(area.yMin, area.yMax));
                float width = w.Random.Next(6, 14) * Bay, depth = w.Random.Next(6, 12) * Bay;
                if (w.Taken(spot) != World.Free) continue;
                float away = RouteDistance(spot);
                if (away < closest + depth / 2f || (!map.City && w.Chance(.72f))) continue;
                Quaternion turn = Quaternion.Euler(0f, 90f * w.Random.Next(4), 0f);
                if (!w.Claim(spot, turn, width, depth, true, map.City ? 2f : 9f)) continue;
                Raise(spot, turn, width, depth, Floors(map.TallFloors), Pick(), false, w.LandAt(spot));
            }
        }

        void Skyline()
        {
            Rect inner = Bounds(320f), outer = Bounds(1250f);
            var placed = new List<Vector2>();
            for (int n = 0; n < SkylineTries; n++)
            {
                var flat = new Vector2(w.Range(outer.xMin, outer.xMax), w.Range(outer.yMin, outer.yMax));
                if (inner.Contains(flat)) continue;
                var spot = new Vector3(flat.x, 0f, flat.y);
                if (!w.Dry(spot)) continue;
                bool crowded = false;
                foreach (Vector2 p in placed) crowded |= (p - flat).sqrMagnitude < 58f * 58f;
                if (crowded) continue;
                placed.Add(flat);
                float width = w.Random.Next(8, 17) * Bay, depth = w.Random.Next(8, 15) * Bay;
                Raise(spot, Quaternion.Euler(0f, 90f * w.Random.Next(4), 0f), width, depth, Floors(map.TallFloors * 5 / 4), Pick(), false, w.LandAt(spot), true);
            }
        }

        // ------------------------------------------------ one building
        void Raise(Vector3 spot, Quaternion turn, float width, float depth, int floors, Kind kind, bool detail, float street, bool far = false)
        {
            Made++;
            float low = float.MaxValue, high = float.MinValue;
            foreach (float x in new[] { -.5f, .5f })
                foreach (float z in new[] { -.5f, .5f })
                {
                    float y = w.LandAt(spot + turn * new Vector3(x * width, 0, z * depth));
                    low = Mathf.Min(low, y); high = Mathf.Max(high, y);
                }
            if (!float.IsNaN(street)) high = Mathf.Max(street, Mathf.Min(high, street + 1.2f));
            float y0 = high + .1f;
            spot.y = 0f;
            Material wall = Wall(kind);
            if (kind == Kind.Homes) floors = Mathf.Min(floors, 26);
            if (kind == Kind.Brick) floors = Mathf.Min(floors, 18);

            // Foundations reach down to the lowest corner on a slope.
            if (y0 - low > .1f) w.Batch.Box(dark, new Vector3(spot.x, (low - 2f + y0) / 2f, spot.z), turn, new Vector3(width + .1f, y0 - low + 2f, depth + .1f), "bt");
            float bottom = y0;
            if (detail)
            {
                Shops(spot, turn, width, depth, y0);
                y0 += ShopHeight;
                w.Batch.Box(kind == Kind.Glass ? black : concrete, new Vector3(spot.x, y0 + .15f, spot.z), turn, new Vector3(width + .5f, .35f, depth + .5f), "");
                y0 += .3f;
            }

            bool tiers = floors > 20 && !far || floors > 34;
            float top = y0;
            float ww = width, dd = depth;
            Vector3 centre = spot;
            int left = floors;
            for (int tier = 0; tier < (tiers ? 3 : 1); tier++)
            {
                int part = tier == 2 || !tiers ? left : Mathf.RoundToInt(floors * (tier == 0 ? .5f : .3f));
                left -= part;
                float height = part * Floor;
                Block(wall, centre, turn, ww, dd, top, height);
                if (!far && (detail || floors < 30)) Relief(kind, centre, turn, ww, dd, top, part, detail && tier == 0);
                top += height;
                Lid(centre, turn, ww, dd, top, kind, far);
                if (tiers) { ww = Mathf.Max(9f, Mathf.Round(ww * .78f / Bay) * Bay); dd = Mathf.Max(9f, Mathf.Round(dd * .78f / Bay) * Bay); }
                if (left <= 0) break;
            }
            if (!far) RoofThings(centre, turn, tiers ? ww : width, tiers ? dd : depth, top, floors);
            if (floors > 30)
            {
                // Mast with a warning light.
                w.Small.Tube(steel, new Vector3(centre.x, top, centre.z), new Vector3(centre.x, top + 16f, centre.z), .35f, .08f, 6);
                w.Small.Box(Surfaces.RedLight, new Vector3(centre.x, top + 16.2f, centre.z), turn, Vector3.one * .7f, "");
            }
            if (detail) HangSigns(spot, turn, width, depth, bottom, floors);
        }

        /// <summary>Four walls of windows. A whole number of bays and floors always fits.</summary>
        void Block(Material wall, Vector3 c, Quaternion turn, float width, float depth, float y, float height)
        {
            float fx = w.Random.Next(16) / 16f, fy = w.Random.Next(16) / 16f;
            for (int k = 0; k < 4; k++)
            {
                Quaternion q = turn * Quaternion.Euler(0f, k * 90f, 0f);
                float across = k % 2 == 0 ? width : depth, deep = k % 2 == 0 ? depth : width;
                Vector3 r = q * Vector3.right * (across / 2f), a = c - q * Vector3.forward * (deep / 2f);
                a.y = y;
                float bays = Mathf.Max(1f, Mathf.Round(across / Bay)) / 16f, up = height / Floor / 16f, u = fx + k * .25f;
                // Split tall walls, so lighting and fog have points to work with.
                w.Batch.Quad(wall, a - r, a - r + Vector3.up * height, a + r + Vector3.up * height, a + r, new Vector2(u, fy), new Vector2(u, fy + up), new Vector2(u + bays, fy + up), new Vector2(u + bays, fy));
            }
        }

        void Shops(Vector3 c, Quaternion turn, float width, float depth, float y)
        {
            float pick = w.Random.Next(8) / 8f;
            for (int k = 0; k < 4; k++)
            {
                Quaternion q = turn * Quaternion.Euler(0f, k * 90f, 0f);
                float across = k % 2 == 0 ? width : depth, deep = k % 2 == 0 ? depth : width;
                Vector3 r = q * Vector3.right * (across / 2f), a = c - q * Vector3.forward * (deep / 2f), up = Vector3.up * ShopHeight;
                a.y = y;
                if (k == 2) { w.Batch.Quad(dark, a - r, a - r + up, a + r + up, a + r); continue; }
                float shops = Mathf.Max(1f, Mathf.Round(across / 6f)) / 8f;
                w.Batch.Quad(Surfaces.Shops, a - r, a - r + up, a + r + up, a + r, new Vector2(pick, 0), new Vector2(pick, 1), new Vector2(pick + shops, 1), new Vector2(pick + shops, 0));
                if (k != 0) continue;
                // Piers between shops, a canopy over some of them.
                int n = Mathf.Max(1, Mathf.RoundToInt(across / 6f));
                for (int i = 0; i <= n; i++)
                    w.Batch.Box(concrete, a - r + r * (2f * i / n) + Vector3.up * ShopHeight / 2f, q, new Vector3(.5f, ShopHeight, .5f), "bt");
                for (int i = 0; i < n; i++)
                    if (w.Chance(.4f)) w.Batch.Box(black, a - r + r * (2f * (i + .5f) / n) + Vector3.up * 3.55f - q * Vector3.forward * .7f, q, new Vector3(across / n - .7f, .12f, 1.4f), "");
            }
        }

        /// <summary>Real depth on the walls: fins, piers, balconies and fire escapes that catch the light.</summary>
        void Relief(Kind kind, Vector3 c, Quaternion turn, float width, float depth, float y, int floors, bool front)
        {
            float height = floors * Floor;
            Vector3 Face(int k, float along, float up, float outwards)
            {
                Quaternion q = turn * Quaternion.Euler(0f, k * 90f, 0f);
                float deep = k % 2 == 0 ? depth : width;
                Vector3 p = c + q * new Vector3(along, 0f, -deep / 2f - outwards);
                p.y = y + up;
                return p;
            }
            for (int k = 0; k < 4; k++)
            {
                Quaternion q = turn * Quaternion.Euler(0f, k * 90f, 0f);
                float across = k % 2 == 0 ? width : depth;
                int bays = Mathf.Max(1, Mathf.RoundToInt(across / Bay));
                switch (kind)
                {
                    case Kind.Glass:
                        for (int i = 0; i <= bays; i += 2) w.Batch.Box(black, Face(k, (i / (float)bays - .5f) * across, height / 2f, .12f), q, new Vector3(.18f, height, .3f), "bk".Replace("k", "") + "f");
                        break;
                    case Kind.Office:
                        for (int i = 0; i <= bays; i += 2) w.Batch.Box(concrete, Face(k, (i / (float)bays - .5f) * across, height / 2f, .15f), q, new Vector3(.7f, height, .45f), "bf");
                        break;
                    case Kind.Brick:
                        for (int f = 3; f < floors; f += 4) w.Batch.Box(concrete, Face(k, 0f, f * Floor, .1f), q, new Vector3(across + .3f, .28f, .3f), "f");
                        break;
                }
            }
            if (!front) return;
            int across0 = Mathf.RoundToInt(width / Bay);
            if (kind == Kind.Homes)
                for (int f = 1; f < Mathf.Min(floors, 12); f++)
                    for (int i = f % 2 * 0; i < across0; i += 2)
                    {
                        Vector3 p = Face(0, ((i + .5f) / across0 - .5f) * width, f * Floor, .6f);
                        w.Batch.Box(concrete, p, turn, new Vector3(2.6f, .16f, 1.2f), "f");
                        w.Batch.Box(black, p + turn * new Vector3(0f, .95f, -.56f), turn, new Vector3(2.6f, .07f, .06f), "f");
                        w.Batch.Box(steel, p + turn * new Vector3(0f, .5f, -.57f), turn, new Vector3(2.5f, .7f, .03f), "tb");
                    }
            if (kind == Kind.Brick && w.Chance(.6f))
            {
                float x = ((w.Random.Next(1, across0 - 1) + .5f) / across0 - .5f) * width;
                for (int f = 0; f < floors; f++)
                {
                    Vector3 p = Face(0, x, f * Floor + .35f, .6f);
                    w.Small.Box(black, p, turn, new Vector3(4.6f, .07f, 1.15f), "f");
                    w.Small.Box(black, p + turn * new Vector3(0f, .95f, -.56f), turn, new Vector3(4.6f, .05f, .05f), "f");
                    w.Small.Box(black, p + turn * new Vector3(0f, .5f, -.56f), turn, new Vector3(4.6f, .05f, .05f), "f");
                    for (float e = -2.28f; e < 2.4f; e += 1.52f) w.Small.Box(black, p + turn * new Vector3(e, .48f, -.56f), turn, new Vector3(.05f, .95f, .05f), "bt");
                    if (f < floors - 1) w.Small.Box(black, p + turn * new Vector3(f % 2 == 0 ? .2f : -.2f, Floor / 2f, .1f), turn * Quaternion.Euler(0f, 0f, f % 2 == 0 ? 46f : -46f), new Vector3(4.6f, .08f, .6f), "");
                }
            }
        }

        void Lid(Vector3 c, Quaternion turn, float width, float depth, float y, Kind kind, bool far)
        {
            c.y = y;
            w.Batch.Box(roof, c + Vector3.down * .1f, turn, new Vector3(width, .4f, depth), "blrfk");
            if (far) return;
            Material edge = kind == Kind.Glass ? black : concrete;
            float lip = kind == Kind.Brick ? .5f : .2f;
            foreach (int s in new[] { -1, 1 })
            {
                w.Batch.Box(edge, c + turn * new Vector3(0f, .35f, s * (depth / 2f - .1f + lip / 2f)), turn, new Vector3(width + lip * 2f, 1.1f, .35f + lip), "");
                w.Batch.Box(edge, c + turn * new Vector3(s * (width / 2f - .1f + lip / 2f), .35f, 0f), turn, new Vector3(.35f + lip, 1.1f, depth + lip * 2f), "");
            }
        }

        void RoofThings(Vector3 c, Quaternion turn, float width, float depth, float y, int floors)
        {
            c.y = y;
            Vector3 At(float x, float z) => c + turn * new Vector3(x * width, 0f, z * depth);
            w.Batch.Box(dark, At(w.Range(-.25f, .25f), w.Range(.0f, .25f)) + Vector3.up * 1.5f, turn, new Vector3(4.5f, 3f, 3.4f));
            for (int i = 0; i < 3; i++) w.Small.Box(steel, At(w.Range(-.36f, .36f), w.Range(-.34f, .34f)) + Vector3.up * .8f, turn, new Vector3(w.Range(1.4f, 3f), 1.6f, w.Range(1.2f, 2f)));
            if (floors > 16 || !w.Chance(.35f)) return;
            // Old wooden water tank on legs.
            Vector3 t = At(w.Range(-.25f, .25f), w.Range(-.3f, 0f));
            foreach (float x in new[] { -1f, 1f }) foreach (float z in new[] { -1f, 1f }) w.Small.Tube(black, t + new Vector3(x, 0, z), t + new Vector3(x, 3f, z), .1f, .1f, 5);
            w.Batch.Tube(Surfaces.Bark, t + Vector3.up * 3f, t + Vector3.up * 6.4f, 1.7f, 1.6f, 14);
            w.Batch.Tube(black, t + Vector3.up * 6.4f, t + Vector3.up * 7.6f, 1.8f, .1f, 14);
        }

        void HangSigns(Vector3 c, Quaternion turn, float width, float depth, float y, int floors)
        {
            Material signs = Surfaces.Signs;
            if (w.Chance(.30f) && floors >= 4)
            {
                // A tall sign sticking out over the pavement, readable from both ways.
                int k = w.Random.Next(8);
                float tall = 7.2f, wide = 1.8f, x = (w.Chance(.5f) ? -1f : 1f) * (width / 2f - 1.2f);
                Vector3 p = c + turn * new Vector3(x, 0f, -depth / 2f - .5f - wide / 2f);
                p.y = y + 5.6f + tall / 2f;
                Vector3 f = turn * Vector3.forward * (wide / 2f), u = Vector3.up * (tall / 2f), r = turn * Vector3.right * .14f;
                float a = k / 8f + .001f, b = (k + 1) / 8f - .001f;
                w.Small.Quad(signs, p - r + f - u, p - r + f + u, p - r - f + u, p - r - f - u, new Vector2(a, 0), new Vector2(a, .5f), new Vector2(b, .5f), new Vector2(b, 0));
                w.Small.Quad(signs, p + r - f - u, p + r - f + u, p + r + f + u, p + r + f - u, new Vector2(a, 0), new Vector2(a, .5f), new Vector2(b, .5f), new Vector2(b, 0));
                w.Small.Box(black, p, turn, new Vector3(.26f, tall + .2f, wide + .16f), "");
                foreach (float h in new[] { -.4f, .4f }) w.Small.Box(black, p + Vector3.up * (h * tall) + turn * Vector3.forward * (wide / 2f + .3f), turn, new Vector3(.1f, .1f, .8f), "");
            }
            else if (w.Chance(.16f) && width >= 15f && floors <= 14)
            {
                int k = w.Random.Next(4);
                float wide = 12f, tall = 6f, base0 = y + 4.8f + floors * Floor + 1.8f;
                Vector3 p = c + turn * new Vector3(0f, 0f, -depth / 2f + 1.2f);
                p.y = base0 + tall / 2f;
                Vector3 r = turn * Vector3.right * (wide / 2f), u = Vector3.up * (tall / 2f), o = turn * Vector3.back * .16f;
                float a = k % 2 * .5f, b = .5f + k / 2 * .25f;
                w.Small.Quad(signs, p - r - u + o, p - r + u + o, p + r + u + o, p + r - u + o, new Vector2(a, b), new Vector2(a, b + .25f), new Vector2(a + .5f, b + .25f), new Vector2(a + .5f, b));
                w.Small.Box(black, p, turn, new Vector3(wide + .4f, tall + .4f, .24f), "");
                for (float x = -.42f; x < .5f; x += .28f)
                {
                    w.Small.Box(black, p + turn * new Vector3(x * wide, -tall / 2f - 1f, 0f), turn, new Vector3(.16f, 2.4f, .16f), "");
                    w.Small.Tube(black, p + turn * new Vector3(x * wide, tall * .3f, .1f), p + turn * new Vector3(x * wide, -tall / 2f - 1.8f, 3f), .07f, .07f, 5);
                }
            }
        }

        // ------------------------------------------------ parked cars
        void Park()
        {
            var holder = new GameObject("ParkedCars").transform;
            holder.SetParent(w.Root, false);
            var spots = new List<(Vector3, Quaternion)>();
            foreach (World.Street s in w.Streets)
            {
                Vector3 right = Vector3.Cross(Vector3.up, s.Dir);
                for (float d = s.Start + 9f; d < Mathf.Min(s.Length - 5f, s.Start + 60f); d += w.Range(6.4f, 17f))
                    foreach (int side in new[] { -1, 1 })
                        if (w.Chance(.55f)) spots.Add((s.Origin + s.Dir * (d + side) + right * (side * (s.Half - 1.25f)), Quaternion.LookRotation(s.Dir * (side > 0 ? 1f : -1f))));
                // And one stopped at the barrier, waiting for the race to go by.
                spots.Insert(0, (s.Origin + s.Dir * (s.Start + 11f) - right * 1.9f, Quaternion.LookRotation(-s.Dir)));
            }
            int skip = Mathf.Max(1, Mathf.CeilToInt(spots.Count / (float)ParkedCars));
            for (int n = 0; n < spots.Count; n += skip)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Models/" + Parked[w.Random.Next(Parked.Length)] + ".fbx"), holder);
                (Vector3 p, Quaternion q) = spots[n];
                float nose = w.LandAt(p + q * Vector3.forward * 1.4f), tail = w.LandAt(p - q * Vector3.forward * 1.4f);
                p.y = (nose + tail) / 2f;
                car.transform.SetPositionAndRotation(p, q * Quaternion.Euler(-Mathf.Atan2(nose - tail, 2.8f) * Mathf.Rad2Deg, 0f, 0f));
                foreach (Transform t in car.GetComponentsInChildren<Transform>()) { t.gameObject.isStatic = true; t.gameObject.layer = LiveReflections.HiddenLayer; }
            }
        }
    }
}
