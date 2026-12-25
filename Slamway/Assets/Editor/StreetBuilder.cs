using System;
using System.Collections.Generic;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>The road and everything attached to it: pavements, barriers, junctions, bridges, tunnels, lamps and pillars.</summary>
    public class StreetBuilder
    {
        // ------------------------------------------------ settings
        const float WallHeight = 6f, TunnelCeiling = 6.1f, DeckHeight = 7.6f;
        const float LampSpacing = 30f, LampHeight = 9f, StreetHalf = 7.5f, LongestStreet = 165f;
        static readonly Color Sodium = new Color(1f, .74f, .48f), White = new Color(1f, .87f, .70f), TunnelTint = new Color(1f, .80f, .55f);
        // ------------------------------------------------

        readonly World w;
        readonly MapDefinition map;
        readonly Material concrete = Surfaces.Concrete, dark = Surfaces.DarkConcrete, steel = Surfaces.Steel, black = Surfaces.DarkSteel;
        readonly Material paving = Surfaces.Paving, street = Surfaces.Street, hazard = Surfaces.Hazard, ink = Surfaces.Black, lamp = Surfaces.Lamp;

        public StreetBuilder(World world) { w = world; map = world.Map; }

        public void Build()
        {
            if (map.City) FindStreets();
            Surface();
            Colliders();
            foreach (int side in new[] { -1, 1 })
            {
                Edges(side);
                Ledges(side);
            }
            Bridges();
            Tunnels();
            foreach (MapDefinition.Row row in map.Pillars) Pillars(row);
            if (map.Railway.y > 0f) Railway();
            foreach (World.Street s in w.Streets) SideStreet(s);
            Lamps();
            Arrows();
        }

        Vector3 P(int i) => w.Point(i);
        Vector3 R(int i) => w.Right(i);
        void Sweep(Material m, Func<int, Vector2[]> shape, float[] across = null, float along = 1f, MeshBatch batch = null) =>
            (batch ?? w.Batch).Sweep(m, P, R, 0, w.Count, w.Step, shape, across, along);
        /// <summary>True at a sample if the test holds there or right next to it, so strips meet with no gap.</summary>
        static bool Touch(Func<int, bool> test, int i) => test(i) || test(i - 1) || test(i + 1);
        /// <summary>Shapes are written for the right side. This flips one to the left when needed.</summary>
        static Vector2[] Face(int side, params Vector2[] shape)
        {
            if (side > 0) return shape;
            Array.Reverse(shape);
            for (int i = 0; i < shape.Length; i++) shape[i].x = -shape[i].x;
            return shape;
        }
        static Vector2 V(float x, float y) => new Vector2(x, y);

        // ------------------------------------------------ side streets
        void FindStreets()
        {
            // Real junctions: the street on the way into each sharp bend carries straight on, and so does the one coming out.
            for (int i = 0; i < w.Count; i++)
            {
                bool starts = Mathf.Abs(w.Road.Curvature[i]) > 1f / 140f && Mathf.Abs(w.Road.Curvature[w.Wrap(i - 1)]) <= 1f / 140f;
                bool ends = Mathf.Abs(w.Road.Curvature[i]) > 1f / 140f && Mathf.Abs(w.Road.Curvature[w.Wrap(i + 1)]) <= 1f / 140f;
                int hand = -(int)Mathf.Sign(w.Road.Curvature[i]);
                if (starts) TryStreet(i - 4, w.Forward(i - 6), hand, false);
                if (ends) TryStreet(i + 4, -w.Forward(i + 6), hand, false);
            }
            for (float at = 150f; at < w.Road.Length - 40f;)
            {
                int i = w.Index(at);
                bool clear = true;
                for (int k = -9; k <= 9; k++) clear &= !w.Bend(i + k) && Mathf.Abs(w.Rise(i + k)) < .2f && Mathf.Abs(w.Point(i + k).y - w.Point(i).y) < Mathf.Abs(k) * w.Step * .16f + .1f;
                foreach (MapDefinition.Row row in map.Pillars) clear &= at < row.Start - 25f || at > row.Start + row.Count * row.Spacing + 25f;
                if (!clear) { at += 9f; continue; }
                bool made = TryStreet(i, w.FlatRight(i), 1, true) | TryStreet(i, -w.FlatRight(i), -1, true);
                at += made ? map.SideStreets * w.Range(.85f, 1.2f) : 15f;
            }
        }

        bool TryStreet(int i, Vector3 dir, int hand, bool crossing)
        {
            dir.y = 0f;
            dir.Normalize();
            Vector3 origin = w.Point(i), across = Vector3.Cross(Vector3.up, dir);
            if (crossing && w.WallAt(i, hand) < World.HalfWidth + World.Pavement - .1f) return false;
            float start = -1f, length = 0f, keep = StreetHalf + World.Furniture;
            for (float s = 6f; s < LongestStreet; s += 3f)
            {
                Vector3 p = origin + dir * s;
                if (start < 0f)
                {
                    if (w.Taken(p) == World.Free && w.Taken(p + across * StreetHalf) == World.Free && w.Taken(p - across * StreetHalf) == World.Free) start = s;
                    else if (s > 100f) return false;
                    else continue;
                }
                bool open = w.Taken(p) == World.Free && w.Taken(p + across * keep) == World.Free && w.Taken(p - across * keep) == World.Free && w.Dry(p) && w.Dry(p + across * keep) && w.Dry(p - across * keep);
                if (!open && s > start + 4f) break;
                length = s;
            }
            if (start < 0f || length - start < 26f) return false;
            for (float s = start; s <= length; s += 1.5f)
                for (float x = -keep; x <= keep; x += 1.5f) w.MarkSpot(origin + dir * s + across * x, World.Side);
            w.Streets.Add(new World.Street { Origin = origin, Dir = dir, Half = StreetHalf, Length = length, Start = start, At = w.At(i), Hand = hand, Crossing = crossing });
            return true;
        }

        void SideStreet(World.Street s)
        {
            Vector3 right = Vector3.Cross(Vector3.up, s.Dir);
            // Starts under the main road so there is never a gap at an angled junction.
            float from = Mathf.Max(0f, s.Crossing ? World.HalfWidth - 1f : s.Start - 34f);
            int first = 0, last = Mathf.CeilToInt((s.Length - from) / 3f);
            float near = w.Point(w.Index(s.At)).y;
            Vector3 At(int i)
            {
                float d = from + i * 3f;
                Vector3 p = s.Origin + s.Dir * d;
                float y = w.LandAt(p);
                p.y = s.Crossing ? Mathf.Lerp(near - .02f, y, Mathf.InverseLerp(World.HalfWidth + 7f, World.HalfWidth + 22f, d)) : y - .02f;
                return p;
            }
            Vector3 Across(int i) => right;
            w.Batch.Sweep(street, At, Across, first, last, 3f, i => new[] { V(-s.Half, 0), V(s.Half, 0) });
            float walk = Mathf.Ceil((s.Start + 1.5f - from) / 3f);
            int begin = Mathf.Max(0, (int)walk);
            foreach (int side in new[] { -1, 1 })
            {
                w.Batch.Sweep(concrete, At, Across, begin, last, 3f, i => Face(side, V(s.Half, 0), V(s.Half + .02f, .14f), V(s.Half + .25f, .14f)));
                w.Batch.Sweep(paving, At, Across, begin, last, 3f, i => Face(side, V(s.Half + .25f, .14f), V(s.Half + World.Furniture + .4f, .14f), V(s.Half + World.Furniture + .4f, -1.6f)));
                w.Batch.Sweep(Surfaces.White, At, Across, begin, last, 3f, i => Face(side, V(s.Half - 2.4f, .015f), V(s.Half - 2.28f, .015f)));
                for (float d = s.Start + 20f + (side > 0 ? 0f : 18f); d < s.Length - 6f; d += 38f)
                {
                    Vector3 foot = s.Origin + s.Dir * d + right * (side * (s.Half + .8f));
                    foot.y = w.LandAt(foot);
                    LampPost(foot, -right * side, 3f, White);
                }
            }
            w.Batch.Sweep(hazard, At, Across, begin, last, 3f, i => new[] { V(-.08f, .015f), V(.08f, .015f) });

            if (!s.Crossing) return; // the turn arrows close this one
            // Closed to traffic: water-filled blocks, set just behind the main barrier.
            Vector3 gate = s.Origin + s.Dir * (s.Start + 3f);
            gate.y = At(Mathf.RoundToInt((s.Start + 3f - from) / 3f)).y;
            Quaternion face = Quaternion.LookRotation(s.Dir);
            for (int k = 0; k < 5; k++)
            {
                Vector3 place = gate + right * ((k - 2) * 2.9f);
                w.Small.Box(k % 2 == 0 ? Surfaces.Plain("BlockOrange", "#B8420E", 0f, .45f) : Surfaces.Plain("BlockWhite", "#BDBDB8", 0f, .45f), place + Vector3.up * .5f, face * Quaternion.Euler(0, (k * 7 % 5 - 2) * 3f, 0), new Vector3(2.2f, 1f, .6f));
            }
        }

        // ------------------------------------------------ road surface
        void Surface()
        {
            float tiles = Mathf.Round(w.Road.Length / 48f);
            float along = tiles / (w.Count * w.Step);
            RoadSkin(along);

            foreach (World.Street s in w.Streets)
            {
                if (!s.Crossing) continue;
                // Zebra stripes either side of the junction, and a stop line for oncoming lanes.
                foreach (int end in new[] { -1, 1 })
                {
                    float d = s.At + end * (s.Half + 3.2f);
                    for (float x = -12.3f; x < 12.5f; x += 1.23f) Stripe(d, x, .62f, 3f);
                    Stripe(d + end * 3.2f, end > 0 ? -6.6f : 6.6f, 12f, .45f);
                }
                if (s.Hand > 0) Signals(s);
            }
        }

        /// <summary>
        /// The picture has six lanes. Where the road narrows, its outer strips slide in over
        /// the lane markings, so lanes end the way real ones do. The join hides beside the edge line.
        /// </summary>
        void RoadSkin(float along)
        {
            const float strip = 1.95f, full = World.HalfWidth;
            for (int i = 0; i < w.Count; i++)
            {
                float wa = w.EdgeAt(i), wb = w.EdgeAt(i + 1), ea = Mathf.Min(wa, full), eb = Mathf.Min(wb, full);
                Vector3 pa = P(i), pb = P(i + 1), ra = R(i), rb = R(i + 1), up = Vector3.Cross(pb - pa, ra).normalized;
                float va = i * w.Step * along, vb = (i + 1) * w.Step * along;
                Material skin = Mathf.Max(ea, eb) < TrackPath.NarrowHalf + .3f ? Surfaces.RoadPlain : Surfaces.Road;
                // Each piece: metres right at both ends, and the same places in the picture.
                void Piece(float a0, float a1, float b0, float b1, float ta0, float ta1, float tb0, float tb1)
                {
                    float U(float x) => x / (2f * full) + .5f;
                    w.Batch.Quad(skin, pa + ra * a0, pb + rb * b0, pb + rb * b1, pa + ra * a1,
                        new Vector2(U(ta0), va), new Vector2(U(tb0), vb), new Vector2(U(tb1), vb), new Vector2(U(ta1), va), up);
                }
                float ia = ea - strip, ib = eb - strip;
                Piece(-ea, -ia, -eb, -ib, -full, strip - full, -full, strip - full);
                Piece(-ia, 0f, -ib, 0f, -ia, 0f, -ib, 0f);
                Piece(0f, ia, 0f, ib, 0f, ia, 0f, ib);
                Piece(ia, ea, ib, eb, full - strip, full, full - strip, full);
                // Wider than the picture: plain tarmac outside the edge lines.
                if (Mathf.Max(wa, wb) < full + .02f) continue;
                Vector2 G(Vector3 p) => new Vector2(p.x, p.z);
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 a0 = pa + ra * (s * ea), a1 = pa + ra * (s * wa), b0 = pb + rb * (s * eb), b1 = pb + rb * (s * wb);
                    if (s > 0) w.Batch.Quad(street, a0, b0, b1, a1, G(a0), G(b0), G(b1), G(a1), up); else w.Batch.Quad(street, a1, b1, b0, a0, G(a1), G(b1), G(b0), G(a0), up);
                }
            }
        }

        void Stripe(float at, float x, float wide, float deep)
        {
            Vector3 Spot(float d, float o) { w.Path.Sample(d, o, out Vector3 p, out Quaternion q); return p + q * Vector3.up * .017f; }
            w.Small.Quad(Surfaces.White, Spot(at - deep / 2, x - wide / 2), Spot(at + deep / 2, x - wide / 2), Spot(at + deep / 2, x + wide / 2), Spot(at - deep / 2, x + wide / 2));
        }

        void Colliders()
        {
            Material any = concrete;
            Vector2[] Shape(int i)
            {
                float l = w.WallAt(i, -1), r = w.WallAt(i, 1);
                float e = w.EdgeAt(i);
                float hl = w.Mouth(i, -1) || w.Opens(i, -1) || l - e < .6f ? 0f : World.Kerb, hr = w.Mouth(i, 1) || w.Opens(i, 1) || r - e < .6f ? 0f : World.Kerb;
                return !map.City ? new[] { V(-e, 0), V(e, 0) }
                    : new[] { V(-Mathf.Max(l, e + .52f), hl), V(-e - .5f, hl), V(-e, 0), V(e, 0), V(e + .5f, hr), V(Mathf.Max(r, e + .52f), hr) };
            }
            Sweep(any, Shape, null, 1f, w.Solid);
            // Walls collide much higher than they look, so a hop can't clear them.
            foreach (int side in new[] { -1, 1 })
                Sweep(any, i => w.Ledge(i, side) || w.Opens(i, side) && w.Opens(i - 1, side) && w.Opens(i + 1, side) ? null : Face(side, V(w.WallAt(i, side), -1f), V(w.WallAt(i, side), WallHeight)), null, 1f, w.Walls);
        }

        // ------------------------------------------------ edges of the road
        static readonly Vector2[] Jersey = { V(0, 0), V(.02f, .08f), V(.18f, .33f), V(.24f, .87f), V(.42f, .87f), V(.48f, .33f), V(.64f, .08f), V(.64f, -.5f) };

        static Vector2[] Bar(float x, float y, float wide, float tall) => new[] { V(x - wide / 2, y + tall / 2), V(x + wide / 2, y + tall / 2), V(x + wide / 2, y - tall / 2), V(x - wide / 2, y - tall / 2), V(x - wide / 2, y + tall / 2) };

        void Edges(int side)
        {
            bool Plain(int i) => !w.Raised(i) && !w.Cut(i) && !w.Ledge(i, side);
            bool Mouth(int i) => map.City && w.Mouth(i, side);
            // Where a street carries straight on at a bend, glowing arrows close it off instead of concrete.
            bool TurnMouth(int i) => map.City && w.Mouth(i, side, 0f, true);
            bool Open(int i) => w.Opens(i, side);
            bool Walk(int i) => Plain(i) && !Mouth(i) && !Open(i);
            float High(int i) => Mouth(i) || w.WalkAt(i, side) < .6f ? 0f : World.Kerb;
            float Out(int i) => w.WallAt(i, side) + World.Furniture + .4f;

            if (map.City)
            {
                Sweep(concrete, i => Touch(Walk, i) && Touch(Plain, i) ? Face(side, V(w.EdgeAt(i), 0), V(w.EdgeAt(i) + .03f, High(i)), V(w.EdgeAt(i) + .3f, High(i))) : null);
                Sweep(paving, i => Touch(Walk, i) && Touch(Plain, i) ? Face(side, V(w.EdgeAt(i) + .3f, High(i)), V(w.WallAt(i, side), High(i)), V(Out(i), High(i)), V(Out(i), -1.8f)) : null);
                Sweep(street, i => Mouth(i) && Plain(i) ? Face(side, V(13, -.004f), V(Out(i) + 1.5f, -.004f), V(Out(i) + 2f, -.6f)) : null);
            }
            else
            {
                // A gravel shoulder that runs down into the grass.
                Sweep(Surfaces.Dirt, i =>
                {
                    if (!Touch(Plain, i)) return null;
                    float fall(float x) => w.GroundAt(w.Beside(i, side * x)) - w.Point(i).y - side * x * w.Right(i).y;
                    return Face(side, V(13, 0), V(15.5f, -.15f), V(24f, Mathf.Min(-.2f, fall(24f) + .1f)), V(30f, fall(30f) - .35f));
                });
            }

            bool Blocked(int i) => !w.Ledge(i, side) && !Open(i) && !w.Cut(i) && (!TurnMouth(i) || w.Raised(i)) && (map.City ? w.WalkAt(i, side) < 3.2f || Mouth(i) || w.Raised(i) : w.Raised(i) || NearPillars(i));
            Sweep(concrete, i =>
            {
                if (!Touch(Blocked, i) || Open(i) || w.Ledge(i, side) || (TurnMouth(i) && !w.Raised(i))) return null;
                float x = w.WallAt(i, side) + .01f, y = High(i);
                var shape = new Vector2[Jersey.Length];
                for (int k = 0; k < shape.Length; k++) shape[k] = Jersey[k] + V(x, y);
                return Face(side, shape);
            });
            if (map.City)
            {
                // Pavement railings.
                bool Railed(int i) => Walk(i) && !Blocked(i);
                foreach (float y in new[] { .35f, 1.02f }) Sweep(black, i => Touch(Railed, i) && !Mouth(i) && !Open(i) ? Mirror(side, Bar(w.WallAt(i, side) + .12f, y + World.Kerb, .05f, .06f)) : null, null, 1f, w.Small);
                for (int i = 0; i < w.Count; i++)
                    if (Railed(i)) Post(i, side, w.WallAt(i, side) + .12f, 1.1f, .045f, black);
            }
            else
            {
                bool Railed(int i) => Plain(i) && !Blocked(i);
                Sweep(steel, i => Touch(Railed, i) ? Mirror(side, new[] { V(13.02f, .46f), V(13.10f, .52f), V(13.02f, .60f), V(13.02f, .66f), V(13.10f, .74f), V(13.02f, .80f), V(13.12f, .81f), V(13.2f, .63f), V(13.12f, .45f), V(13.02f, .46f) }) : null, null, 1f, w.Small);
                for (int i = 0; i < w.Count; i++)
                    if (Railed(i)) Post(i, side, 13.28f, .78f, .07f, steel);
            }
        }

        static Vector2[] Mirror(int side, Vector2[] shape) => Face(side, (Vector2[])shape.Clone());

        bool NearPillars(int i)
        {
            foreach (MapDefinition.Row r in map.Pillars) if (w.At(i) > r.Start - 45f && w.At(i) < r.Start + r.Count * r.Spacing + 30f) return true;
            return false;
        }

        void Post(int i, int side, float x, float tall, float thick, Material m)
        {
            Vector3 foot = w.Point(i) + w.Right(i) * (side * x);
            w.Small.Box(m, foot + Vector3.up * (tall / 2f), Quaternion.LookRotation(w.Forward(i)), new Vector3(thick, tall, thick), "bt");
        }

        void Ledges(int side)
        {
            for (int i = 0; i < w.Count; i++)
            {
                if (!w.Ledge(i, side)) continue;
                // Painted kerb blocks are all that marks the drop.
                Vector3 a = P(i), b = P(i + 1), ra = R(i) * side, rb = R(i + 1) * side;
                Material m = i % 2 == 0 ? hazard : ink;
                Vector3 lift = Vector3.up * .03f, top = Vector3.up * .06f;
                Vector3 i0 = a + ra * 12.35f + lift, i1 = b + rb * 12.35f + lift, o0 = a + ra * 13.2f + top, o1 = b + rb * 13.2f + top;
                if (side > 0) w.Small.Quad(m, i0, i1, o1, o0); else w.Small.Quad(m, o0, o1, i1, i0);
            }
            Material wall = map.City ? dark : Surfaces.Rock;
            Sweep(wall, i =>
            {
                if (!w.Ledge(i, side) && !w.Ledge(i - 1, side)) return null;
                float floor = (w.Ledge(i, side) ? w.LedgeAt(i, side) : w.LedgeAt(i - 1, side)).Floor - w.Point(i).y - 1f;
                return Face(side, V(13, -.01f), V(13.2f, .055f), V(13.35f, -.05f), V(13.5f, -.9f), V(13.4f, -1f), V(map.City ? 13.4f : 15f, floor));
            });
        }

        // ------------------------------------------------ bridges
        void Bridges()
        {
            Sweep(dark, i =>
            {
                if (!w.Raised(i) && !w.Raised(i + 1) && !w.Raised(i - 1)) return null;
                float drop = w.Point(i).y - Under(i), o = w.EdgeAt(i) + .75f, inner = o - .05f, keel = w.EdgeAt(i) * .6f;
                return drop < 3.4f
                    ? new[] { V(o, .3f), V(o, -drop - 1f), V(inner, -drop - 1f), V(-inner, -drop - 1f), V(-o, -drop - 1f), V(-o, .3f) }
                    : new[] { V(o, .3f), V(o, -1.1f), V(keel, -2f), V(-keel, -2f), V(-o, -1.1f), V(-o, .3f) };
            });
            foreach (int side in new[] { -1, 1 })
                foreach (float y in new[] { 1.05f, 1.35f })
                    Sweep(steel, i => w.Raised(i) ? Mirror(side, Bar(w.WallAt(i, side) + .33f, y, .07f, .07f)) : null, null, 1f, w.Small);
            for (int i = 0; i < w.Count; i += 9)
            {
                float drop = w.Point(i).y - Under(i);
                if (!w.Raised(i) || drop < 3.6f) continue;
                Quaternion turn = Quaternion.LookRotation(w.Forward(i));
                bool any = false;
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 top = w.Beside(i, side * w.EdgeAt(i) * .58f), foot = top;
                    if (w.Taken(foot) == World.Route) continue;
                    any = true;
                    foot.y = w.GroundAt(foot) - 1f;
                    top.y -= 2.6f;
                    w.Batch.Tube(concrete, foot, top, 1f, 1f, 14);
                }
                if (any) w.Batch.Box(concrete, w.Point(i) + Vector3.down * 2.6f, turn, new Vector3(w.EdgeAt(i) * 1.55f, 1.4f, 2.2f), "");
            }
            if (map.Sea && map.City) Suspension();
        }

        float Under(int i) => w.Dry(w.Point(i)) ? w.Road.Land[w.Wrap(i)] : w.GroundAt(w.Point(i));

        /// <summary>Two portal towers with cables, wherever the road crosses open water.</summary>
        void Suspension()
        {
            int first = -1, last = -1;
            for (int i = 0; i < w.Count; i++)
                if (w.Raised(i) && !w.Dry(w.Point(i))) { if (first < 0) first = i; last = i; }
            if (first < 0) return;
            first -= 5; last += 5;
            Material red = Surfaces.Plain("BridgeRed", "#7A2A1E", .1f, .45f);
            const float High = 36f;
            foreach (int i in new[] { first, last })
            {
                Quaternion turn = Quaternion.LookRotation(w.Forward(i));
                Vector3 p = w.Point(i);
                foreach (int side in new[] { -1, 1 })
                {
                    Vector3 leg = w.Beside(i, side * 15.4f);
                    float foot = w.GroundAt(leg) - 2f;
                    w.Batch.Box(red, new Vector3(leg.x, (foot + p.y + High) / 2f, leg.z), turn, new Vector3(2.2f, p.y + High - foot, 3f), "b");
                    w.Batch.Box(concrete, new Vector3(leg.x, foot + 3f, leg.z), turn, new Vector3(6f, 9f, 8f), "b");
                }
                foreach (float y in new[] { 13f, 24f, High - 1.5f }) w.Batch.Box(red, p + Vector3.up * y, turn, new Vector3(30f, 2.4f, 2f), "");
            }
            int back = 24;
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 Cable(int i)
                {
                    float h;
                    if (i < first) h = Mathf.Lerp(1f, High, 1f - (first - i) / (float)back);
                    else if (i > last) h = Mathf.Lerp(1f, High, 1f - (i - last) / (float)back);
                    else { float t = (i - first) / (float)(last - first) * 2f - 1f; h = Mathf.Lerp(4f, High, t * t); }
                    return w.Beside(i, side * 14.6f) + Vector3.up * h;
                }
                for (int i = first - back; i < last + back; i++)
                {
                    w.Batch.Tube(red, Cable(i), Cable(i + 1), .22f, .22f, 6);
                    if (i % 2 == 0) w.Small.Tube(steel, w.Beside(i, side * 14.6f), Cable(i), .05f, .05f, 4);
                }
            }
        }

        // ------------------------------------------------ cuttings and tunnels
        void Tunnels()
        {
            float Lip(int i) => -w.Rise(i);
            foreach (int side in new[] { -1, 1 })
            {
                Sweep(concrete, i => w.Cut(i) || w.Cut(i - 1) || w.Cut(i + 1) ? (w.Tunnel(i) ? null : Face(side, V(13.02f, -.1f), V(13.1f, Lip(i) + 1f), V(13.5f, Lip(i) + 1f), V(13.5f, Lip(i)))) : null);
                // Fill the last slice, where the wall meets the portal.
                Sweep(concrete, i => w.Tunnel(i) != w.Tunnel(i + 1) || w.Tunnel(i) != w.Tunnel(i - 1) ? Face(side, V(13.02f, -.1f), V(13.1f, Lip(i) + 1f), V(13.5f, Lip(i) + 1f), V(13.5f, Lip(i))) : null);
                Sweep(Surfaces.Tiles, i => w.Tunnel(i) ? Face(side, V(13.02f, -.1f), V(13.04f, .9f), V(13.1f, 4.9f), V(9.6f, TunnelCeiling)) : null);
                Sweep(ink, i => w.Tunnel(i) ? Face(side, V(12.98f, .95f), V(12.98f, 1.2f)) : null);
                Sweep(paving, i => w.Rise(i) < -.25f ? Face(side, V(13.5f, Lip(i)), V(28.5f, Lip(i)), V(28.5f, Lip(i) - 1.5f)) : null);
            }
            Sweep(dark, i => w.Tunnel(i) ? new[] { V(9.6f, TunnelCeiling), V(-9.6f, TunnelCeiling) } : null);
            Sweep(paving, i => w.Tunnel(i) ? new[] { V(-13.5f, Lip(i)), V(13.5f, Lip(i)) } : null);
            for (int i = 0; i < w.Count; i++)
            {
                if (!w.Tunnel(i)) continue;
                Quaternion turn = Quaternion.LookRotation(w.Forward(i));
                foreach (int side in new[] { -1, 1 })
                {
                    if (i % 2 == 0) w.Small.Box(Surfaces.TunnelLamp, w.Point(i) + w.Right(i) * (side * 6.4f) + Vector3.up * (TunnelCeiling - .1f), turn, new Vector3(.45f, .12f, 3.4f), "t");
                    if (i % 5 == 0) w.TunnelLamps.Add(w.Point(i) + w.Right(i) * (side * 6.4f) + Vector3.up * (TunnelCeiling - .3f));
                }
                foreach (int way in new[] { -1, 1 })
                {
                    if (w.Tunnel(i + way)) continue;
                    // The mouth of the tunnel: a wall above the opening, with a height bar.
                    float tall = Lip(i) + 1.2f - TunnelCeiling + .2f;
                    Vector3 front = w.Point(i) + w.Forward(i) * (way * .4f);
                    w.Batch.Box(concrete, front + Vector3.up * (TunnelCeiling - .2f + tall / 2f), turn, new Vector3(27f, tall, .9f), "");
                    w.Small.Box(hazard, front + w.Forward(i) * (way * .5f) + Vector3.up * (TunnelCeiling - .05f), turn, new Vector3(24f, .3f, .1f), "");
                    foreach (int side in new[] { -1, 1 })
                        w.Batch.Box(concrete, front + w.Right(i) * (side * 11.9f) + Vector3.up * 5.9f, turn * Quaternion.Euler(0, 0, side * -20f), new Vector3(4.6f, 1.4f, .85f), "");
                }
            }
        }

        // ------------------------------------------------ pillars and overpasses
        void Pillars(MapDefinition.Row row)
        {
            float height = map.Railway.y > 0f && !row.Deck ? 7.3f : row.Deck ? DeckHeight : 8f;
            for (int i = 0; i < row.Count; i++)
            {
                w.Path.Sample(row.Start + i * row.Spacing, 0f, out Vector3 position, out Quaternion rotation);
                Vector3 ahead = rotation * Vector3.forward;
                ahead.y = 0f;
                Quaternion turn = Quaternion.LookRotation(ahead);
                var pillar = new GameObject("Pillar") { layer = PlayerCarBuilder.WallLayer };
                pillar.transform.SetParent(w.Root, false);
                pillar.transform.SetPositionAndRotation(position, turn);
                pillar.AddComponent<Pillar>();
                var box = pillar.AddComponent<BoxCollider>();
                box.center = Vector3.up * (height / 2f - .5f);
                box.size = new Vector3(.8f, height + 1f, 1.6f);
                w.Batch.Box(concrete, position + box.center, turn, box.size, "bt");
                for (int b = 0; b < 6; b++)
                    w.Small.Box(b % 2 == 0 ? hazard : ink, position + Vector3.up * (.18f + b * .3f), turn, new Vector3(.88f, .3f, 1.68f), "b");
                w.Batch.Box(concrete, position + Vector3.up * (height - .35f), turn, new Vector3(row.Deck ? 2.4f : 3.4f, .9f, 1.9f), "t");
            }
            if (!row.Deck) return;
            float length = (row.Count - 1) * row.Spacing + 10f, wide = map.City ? 74f : 34f;
            w.Path.Sample(row.Start + (row.Count - 1) * row.Spacing / 2f, 0f, out Vector3 middle, out Quaternion facing);
            Vector3 straight = facing * Vector3.forward;
            straight.y = 0f;
            facing = Quaternion.LookRotation(straight);
            w.Batch.Box(dark, middle + Vector3.up * (DeckHeight + .5f), facing, new Vector3(wide, 1f, length), "");
            for (float z = -length / 2f + 2f; z < length / 2f; z += 5.2f)
                w.Batch.Box(black, middle + facing * new Vector3(0f, DeckHeight - .35f, z), facing, new Vector3(wide, .7f, .35f), "t");
            foreach (int end in new[] { -1, 1 })
            {
                w.Batch.Box(concrete, middle + facing * new Vector3(0f, DeckHeight + 1.35f, end * (length / 2f - .25f)), facing, new Vector3(wide, .9f, .4f));
                w.Batch.Box(steel, middle + facing * new Vector3(0f, DeckHeight + .35f, end * (length / 2f + .05f)), facing, new Vector3(wide, 1.3f, .25f), "");
                w.Small.Box(steel, middle + facing * new Vector3(0f, DeckHeight + 2.2f, end * (length / 2f - .25f)), facing, new Vector3(wide, .08f, .08f), "");
                float stand = map.City ? World.HalfWidth + World.Pavement + 1.5f : 15.2f;
                for (int i = 0; i < row.Count; i++)
                    w.Batch.Box(concrete, middle + facing * new Vector3(end * stand, DeckHeight / 2f - 1.5f, (i - (row.Count - 1) / 2f) * row.Spacing), facing, new Vector3(1.2f, DeckHeight + 3f, 1.6f), "bt");
                // Lights under the deck, so it is never a black hole at night.
                for (int i = 0; i < row.Count; i += 1)
                {
                    Vector3 under = middle + facing * new Vector3(end * 6.5f, DeckHeight - .75f, (i - (row.Count - 1) / 2f) * row.Spacing + 4f);
                    w.Small.Box(lamp, under, facing, new Vector3(.5f, .12f, 1.4f), "t");
                    if (i % 2 == 0) { w.Lamps.Add(under + Vector3.down * .15f); w.LampColours.Add(White * .3f); }
                }
            }
            if (!map.City) return;
            for (float x = -wide / 2f; x <= wide / 2f; x += 2.5f)
                for (float z = -length / 2f; z <= length / 2f; z += 2.5f) w.MarkSpot(middle + facing * new Vector3(x, 0, z), World.Building);
        }

        void Railway()
        {
            // Straight as an arrow above the middle of the road, and on over the streets at both ends.
            int a = w.Index(map.Railway.x + 40f), b = w.Index(map.Railway.y - 40f);
            Vector3 from = w.Point(a), to = w.Point(b), along = (to - from);
            along.y = 0f;
            float inner = along.magnitude;
            along.Normalize();
            from -= along * 190f;
            float length = inner + 380f, y = w.Point(b).y + 7.3f;
            Quaternion turn = Quaternion.LookRotation(along);
            Vector3 middle = from + along * (length / 2f);
            middle.y = y;
            Material green = Surfaces.Plain("RailwayGreen", "#2F4038", .2f, .45f);
            foreach (int side in new[] { -1, 1 })
            {
                w.Batch.Box(green, middle + turn * new Vector3(side * 3.6f, .2f, 0), turn, new Vector3(.4f, 1.5f, length), "");
                w.Batch.Box(green, middle + turn * new Vector3(side * 3.6f, 1.75f, 0), turn, new Vector3(.12f, .1f, length), "");
                foreach (float rail in new[] { .75f, 2.2f }) w.Small.Box(steel, middle + turn * new Vector3(side * rail, .75f, 0), turn, new Vector3(.09f, .16f, length));
            }
            for (float d = 0f; d < length; d += 3f)
            {
                Vector3 p = from + along * d;
                p.y = y;
                w.Batch.Box(green, p, turn, new Vector3(7f, .5f, .3f), "");
                w.Small.Box(black, p + along * 1.5f + Vector3.up * .55f, turn, new Vector3(5.6f, .2f, .5f), "");
                if (d % 6f == 0f) foreach (int side in new[] { -1, 1 }) w.Small.Box(green, p + turn * new Vector3(side * 3.6f, 1.3f, 0), turn, new Vector3(.1f, .9f, .1f), "bt");
            }
            // Columns past the ends of the route's own pillars.
            for (float d = 12f; d < length; d += 24f)
            {
                Vector3 p = from + along * d;
                float near = Vector3.Distance(new Vector3(p.x, 0, p.z), new Vector3(w.Point(w.Nearest(p, out _)).x, 0, w.Point(w.Nearest(p, out _)).z));
                if (near < 22f) continue;
                float foot = w.GroundAt(p) - 1f;
                w.Batch.Box(green, new Vector3(p.x, (foot + y) / 2f, p.z), turn, new Vector3(.9f, y - foot, .9f), "bt");
            }
        }

        // ------------------------------------------------ lamps, signals and signs
        void LampPost(Vector3 foot, Vector3 inward, float arm, Color colour, float height = LampHeight)
        {
            w.Small.Tube(black, foot + Vector3.down * .3f, foot + Vector3.up * .9f, .17f, .15f, 8);
            w.Small.Tube(black, foot + Vector3.up * .9f, foot + Vector3.up * (height - .4f), .10f, .07f, 8);
            Vector3 elbow = foot + Vector3.up * (height - .4f), tip = foot + Vector3.up * height + inward * arm;
            Vector3 half = Vector3.Lerp(elbow, tip, .35f) + Vector3.up * .22f;
            w.Small.Tube(black, elbow, half, .07f, .06f, 6);
            w.Small.Tube(black, half, tip, .06f, .05f, 6);
            Quaternion turn = Quaternion.LookRotation(inward);
            w.Small.Box(black, tip + inward * .35f + Vector3.up * .03f, turn, new Vector3(.36f, .13f, .95f), "");
            w.Small.Box(lamp, tip + inward * .38f + Vector3.down * .05f, turn, new Vector3(.26f, .05f, .7f), "");
            w.Lamps.Add(tip + inward * .38f + Vector3.down * .15f);
            w.LampColours.Add(colour);
        }

        void Lamps()
        {
            int every = Mathf.RoundToInt(LampSpacing / w.Step);
            for (int n = 0, i = 4; i < w.Count - 2; i += every, n++)
            {
                bool Bad(int s) => w.UnderStack(w.Beside(i, s * w.WallAt(i, s)), 3f) || w.Ledge(i, s, 4f) || w.Opens(i, s, 2f) || w.Cut(i) || (map.City && w.Mouth(i, s, 1f));
                // City streets are lit from both pavements, other roads from alternate sides.
                int first = n % 2 == 0 ? 1 : -1;
                if (!map.City && Bad(first)) first = -first;
                foreach (int side in map.City ? new[] { 1, -1 } : new[] { first })
                {
                if (Bad(side)) continue;
                float x = w.WallAt(i, side) + (w.Raised(i) ? .35f : map.City ? .9f : 1.6f);
                Vector3 foot = w.Point(i) + w.FlatRight(i) * (side * x);
                // A bracket where the post meets the top of the barrier.
                if (w.Raised(i)) w.Small.Box(black, foot + Vector3.up * .92f, Quaternion.LookRotation(w.FlatRight(i) * side), new Vector3(.44f, .5f, .5f), "");
                LampPost(foot, -w.FlatRight(i) * side, map.City ? 4.2f : 3f, map.City && map.Pastel ? White : Sodium);
                }
            }
        }

        void Signals(World.Street s)
        {
            int i = w.Index(s.At);
            foreach (int end in new[] { -1, 1 })
            {
                int at = i + end * 5, side = -end;
                // The mast stands on the far kerb and reaches out over the lanes it faces.
                Vector3 foot = w.Beside(at, side * -1f * (w.WallAt(at, -side) + .8f)), inward = w.FlatRight(at) * side;
                foot.y = w.Point(at).y;
                Quaternion turn = Quaternion.LookRotation(w.Forward(at) * -end);
                w.Small.Tube(black, foot, foot + Vector3.up * 6.6f, .14f, .1f, 8);
                w.Small.Tube(black, foot + Vector3.up * 6.5f, foot + Vector3.up * 6.9f + inward * 13f, .09f, .06f, 8);
                foreach (float reach in new[] { 6.5f, 12.4f })
                {
                    Vector3 head = foot + inward * reach + Vector3.up * 6.15f;
                    w.Small.Box(ink, head, turn, new Vector3(.42f, 1.25f, .3f), "");
                    bool go = end < 0;
                    w.Small.Box(go ? Surfaces.GreenLight : Surfaces.RedLight, head + turn * new Vector3(0f, go ? -.4f : .4f, .17f), turn, new Vector3(.26f, .26f, .04f), "");
                    w.Small.Box(ink, head + turn * new Vector3(0f, 0f, .17f), turn, new Vector3(.24f, .24f, .03f), "");
                }
            }
        }

        /// <summary>Glowing arrows that hang in the air round the outside of every real bend, and where the road narrows.</summary>
        void Arrows()
        {
            const float sharp = 1f / 165f;
            const int early = 9, every = 4;     // in road samples: how soon before the bend they start, and how far apart they are
            var bend = new int[w.Count];
            for (int i = 0; i < w.Count; i++)
                for (int k = 0; k <= early && bend[i] == 0; k++)
                {
                    float c = w.Road.Curvature[w.Wrap(i + k)];
                    if (Mathf.Abs(c) > sharp) bend[i] = -(int)Mathf.Sign(c);
                }
            MeshBatch batch = null;
            int run = 0;
            for (int i = 0; i <= w.Count; i++)
            {
                int side = i < w.Count ? bend[i] : 0;
                if (batch != null && (side == 0 || side != bend[i - 1])) { Hang(batch); batch = null; }
                if (side == 0) continue;
                if (batch == null) { batch = new MeshBatch(); run = 0; }
                if (run++ % every == 0) Arrow(batch, i, side, 1, 1f);
            }
            foreach (Vector2 s in map.Squeezes)
            {
                batch = new MeshBatch();
                foreach (int side in new[] { -1, 1 })
                    for (float back = 12f; back < World.TaperLength; back += 22f)
                    {
                        Arrow(batch, w.Index(s.x - back), side, 1, .7f);
                        Arrow(batch, w.Index(s.y + back), side, -1, .7f);
                    }
                Hang(batch);
            }
        }

        void Hang(MeshBatch batch)
        {
            var holder = new GameObject("TurnArrows");
            holder.transform.SetParent(w.Root, false);
            holder.AddComponent<FloatingArrows>();
            foreach (GameObject part in batch.Finish("TurnArrows", holder.transform, w.Store, false)) part.isStatic = false;
        }

        /// <summary>Way is 1 to face cars going round the lap, -1 to face the ones coming back.</summary>
        void Arrow(MeshBatch batch, int i, int side, int way, float size)
        {
            // Big and above the shop signs, or they drown in the city lights. Smaller between the walls of a cutting.
            if (w.Cut(i)) size *= .62f;
            float tall = 4.2f * size, wide = 3.1f * size, thick = 1.5f * size, deep = .2f;
            // In a cutting the wall is taller than the arrows, so they hang just in front of it.
            float out_ = w.WallAt(i, side) + (w.Cut(i) ? -.8f : .9f);
            Vector3 centre = w.Point(i) + w.FlatRight(i) * (side * out_) + Vector3.up * (2.3f + tall / 2f);
            // Turned part way to face the cars coming at it.
            Vector3 look = (-w.FlatRight(i) * side - w.Forward(i) * (1.3f * way)).normalized;
            Quaternion turn = Quaternion.LookRotation(-look);
            float point = -side * way;      // which way it points, as the driver sees it
            float x0 = -wide / 2f, x1 = wide / 2f;
            Vector2[] shape = { V(x0, tall / 2f), V(x0 + thick, tall / 2f), V(x1, 0f), V(x0 + thick, -tall / 2f), V(x0, -tall / 2f), V(x1 - thick, 0f) };
            Vector3 At(int k, float z) => centre + turn * new Vector3(shape[k % 6].x * point, shape[k % 6].y, z);
            Material face = Surfaces.TurnArrow, edge = Surfaces.TurnArrowEdge;
            // Both sides of a surface are listed in the order that faces outward, which flips with the arrow.
            void Face(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d) { if (point > 0f) batch.Quad(m, a, b, c, d); else batch.Quad(m, d, c, b, a); }
            Face(face, At(0, -deep), At(1, -deep), At(2, -deep), At(5, -deep));
            Face(face, At(5, -deep), At(2, -deep), At(3, -deep), At(4, -deep));
            Face(face, At(5, deep), At(2, deep), At(1, deep), At(0, deep));
            Face(face, At(4, deep), At(3, deep), At(2, deep), At(5, deep));
            for (int k = 0; k < 6; k++) Face(edge, At(k + 1, -deep), At(k, -deep), At(k, deep), At(k + 1, deep));
        }

        // Strokes of each letter in a box 1 high: left bottom, left top, right top, right bottom.
        static readonly Dictionary<char, (float Width, float[][] Strokes)> Letters = new Dictionary<char, (float, float[][])>
        {
            ['F'] = (.62f, new[] { new[] { 0, 0, 0, 1, .21f, 1, .21f, 0 }, new[] { .21f, .79f, .21f, 1, .62f, 1, .62f, .79f }, new[] { .21f, .40f, .21f, .60f, .54f, .60f, .54f, .40f } }),
            ['I'] = (.21f, new[] { new[] { 0, 0, 0, 1, .21f, 1, .21f, 0 } }),
            ['N'] = (.76f, new[] { new[] { 0, 0, 0, 1, .21f, 1, .21f, 0 }, new[] { .55f, 0, .55f, 1, .76f, 1, .76f, 0 }, new[] { .21f, .68f, .21f, 1, .55f, .32f, .55f, 0 } }),
            ['S'] = (.66f, new[] { new[] { 0, .79f, 0, 1, .66f, 1, .66f, .79f }, new[] { 0, .60f, 0, .79f, .21f, .79f, .21f, .60f }, new[] { 0, .40f, 0, .60f, .66f, .60f, .66f, .40f }, new[] { .45f, .21f, .45f, .40f, .66f, .40f, .66f, .21f }, new[] { 0, 0, 0, .21f, .66f, .21f, .66f, 0 } }),
            ['H'] = (.72f, new[] { new[] { 0, 0, 0, 1, .21f, 1, .21f, 0 }, new[] { .51f, 0, .51f, 1, .72f, 1, .72f, 0 }, new[] { .21f, .40f, .21f, .60f, .51f, .60f, .51f, .40f } })
        };

        /// <summary>A big yellow FINISH hanging in the air over the line.</summary>
        public void StartLine(float at)
        {
            const string word = "FINISH";
            const float tall = 3.6f, bottom = 6.3f, gap = .17f, lean = .2f, deep = .45f;
            w.Path.Sample(at, 0f, out Vector3 position, out Quaternion rotation);
            var sign = new MeshBatch();
            Material face = Surfaces.Finish, edge = Surfaces.FinishEdge;
            float width = -gap;
            foreach (char c in word) width += Letters[c].Width + gap;
            float x = -width / 2f;
            foreach (char c in word)
            {
                foreach (float[] stroke in Letters[c].Strokes)
                {
                    var near = new Vector3[4];
                    var back = new Vector3[4];
                    for (int i = 0; i < 4; i++)
                    {
                        float up = stroke[i * 2 + 1];
                        var p = new Vector3((x + stroke[i * 2] + (up - .5f) * lean) * tall, bottom + up * tall, -deep);
                        near[i] = position + rotation * p;
                        p.z = deep;
                        back[i] = position + rotation * p;
                    }
                    sign.Quad(face, near[0], near[1], near[2], near[3]);
                    sign.Quad(face, back[3], back[2], back[1], back[0]);
                    for (int i = 0; i < 4; i++) sign.Quad(edge, near[(i + 1) % 4], near[i], back[i], back[(i + 1) % 4]);
                }
                x += Letters[c].Width + gap;
            }
            var holder = new GameObject("FinishSign");
            holder.transform.SetParent(w.Root, false);
            var floating = holder.AddComponent<FloatingSign>();
            foreach (GameObject part in sign.Finish("FinishSign", holder.transform, w.Store)) part.isStatic = false;
            var light = new GameObject("Glow").AddComponent<Light>();
            light.transform.SetParent(holder.transform, false);
            light.transform.SetPositionAndRotation(position + rotation * new Vector3(0f, bottom - .4f, 0f), rotation * Quaternion.Euler(90f, 0f, 0f));
            light.type = LightType.Spot;
            light.spotAngle = 150f;
            light.innerSpotAngle = 60f;
            light.range = 30f;
            light.intensity = 500f;
            light.color = new Color(1f, .74f, .16f);
            Wiring.Set(floating, "glow", light.gameObject);
        }
    }
}
