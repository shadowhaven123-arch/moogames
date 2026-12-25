using System;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>What stands along a shortcut: rusty sheeting, stacked containers and pipes in the goods yard, brick piers, shutters and iron arches in the arcade.</summary>
    public class WayDresser
    {
        // ------------------------------------------------ settings
        const float SheetFrom = .9f, SheetTo = 4.1f, BrickTo = 5.2f, Pier = 6.5f, Arch = 13f, Gantry = 62f, BoxLong = 6.1f, BoxTall = 2.6f, BoxDeep = 2.44f;
        // ------------------------------------------------
        static readonly string[] Paint = { "#D9704A", "#7FA3BC", "#D2C878", "#B9574E", "#DDE2E2", "#6E9A82" };

        readonly World w;
        readonly BranchLayout b;
        readonly Func<int, int, bool> walled;
        readonly System.Random random;
        readonly float step;
        readonly Material black = Surfaces.DarkSteel, steel = Surfaces.Steel, concrete = Surfaces.Concrete;

        static Material Sheet => Surfaces.Make("Sheeting", "Sheeting", 4.8f, "#FFFFFF");
        static Material Brick => Surfaces.Make("WayBrick", "SootBrick", 0f);
        static Material Box(int i) => Surfaces.Make("Container" + i, "Sheeting", 4.8f, Paint[i]);

        /// <summary>walled says whether a side has a wall at a sample, or is open to the main road.</summary>
        public WayDresser(World world, BranchLayout branch, Func<int, int, bool> isWalled)
        {
            w = world; b = branch; walled = isWalled;
            random = new System.Random(world.Map.Seed + 90 + branch.First);
            step = b.Length / (b.Points.Length - 1);
        }

        bool Chance(float share) => random.NextDouble() < share;
        float Range(float a, float c) => Mathf.Lerp(a, c, (float)random.NextDouble());
        float Edge(int i) => b.Widths[b.Clamp(i)] + .1f;
        Vector3 At(int i, int side, float past, float high) => b.Points[b.Clamp(i)] + b.Rights[b.Clamp(i)] * (side * (Edge(i) + past)) + Vector3.up * high;
        bool Solid(int i, int side) => walled(i, side) && walled(i + 1, side);

        public void Build()
        {
            foreach (int side in new[] { -1, 1 })
                if (b.Map.Look == MapDefinition.Way.Arcade) Arcade(side); else Yard(side);
            if (b.Map.Look == MapDefinition.Way.Arcade) Arches(); else Gantries();
        }

        /// <summary>One upright strip of wall facing the road.</summary>
        void Strip(Material m, int i, int side, float past, float low, float high, float metresPerTile = 1f)
        {
            Vector3 a = At(i, side, past, low), c = At(i + 1, side, past, low), up = Vector3.up * (high - low);
            float from = i * step / metresPerTile, to = (i + 1) * step / metresPerTile, lo = low / metresPerTile, hi = high / metresPerTile;
            Vector2 V(float x, float y) => new Vector2(x, y);
            if (side < 0) w.Batch.Quad(m, a, a + up, c + up, c, V(from, lo), V(from, hi), V(to, hi), V(to, lo));
            else w.Batch.Quad(m, c, c + up, a + up, a, V(to, lo), V(to, hi), V(from, hi), V(from, lo));
        }

        /// <summary>The flat top of a wall, so it has thickness from the raised camera.</summary>
        void Cap(Material m, int i, int side, float past, float deep, float high)
        {
            Vector3 a = At(i, side, past, high), c = At(i + 1, side, past, high), d = At(i + 1, side, past + deep, high), e = At(i, side, past + deep, high);
            if (side < 0) w.Batch.Quad(m, a, e, d, c, new Vector2(0, 0), new Vector2(deep, 0), new Vector2(deep, step), new Vector2(0, step));
            else w.Batch.Quad(m, a, c, d, e, new Vector2(0, 0), new Vector2(0, step), new Vector2(deep, step), new Vector2(deep, 0));
        }

        // ------------------------------------------------ goods yard
        void Yard(int side)
        {
            float next = 12f;
            for (int i = 0; i < b.Points.Length - 1; i++)
            {
                if (!Solid(i, side)) continue;
                Strip(Sheet, i, side, .16f, SheetFrom, SheetTo);
                Cap(black, i, side, .1f, .2f, SheetTo);
                w.Small.Box(steel, At(i, side, .13f, 2.5f), Turn(i), new Vector3(.05f, .12f, step * 1.02f), "");
                float along = i * step;
                if (along < next) continue;
                next = along + BoxLong + (Chance(.3f) ? Range(6f, 20f) : .35f);
                // Two or three high, behind the fence, where nothing else is built.
                Vector3 foot = At(i, side, 1.9f + BoxDeep / 2f, 0f);
                byte there = w.Taken(foot + b.Rights[i] * (side * 1.2f));
                if (w.OnMain(foot, 3.2f) || there == World.Side || there == World.Building) continue;
                for (float x = -BoxLong / 2f; x <= BoxLong / 2f; x += 1.5f) w.MarkSpot(foot + b.Forward(i) * x + b.Rights[i] * (side * 1.6f), World.Building);
                int high = Chance(.5f) ? 3 : 2;
                for (int k = 0; k < high; k++)
                {
                    Quaternion turn = Turn(i) * Quaternion.Euler(0f, Range(-1.5f, 1.5f), 0f);
                    Vector3 middle = foot + b.Forward(i) * Range(-.25f, .25f) + Vector3.up * (BoxTall * (k + .5f));
                    w.Batch.Box(Box(random.Next(Paint.Length)), middle, turn, new Vector3(BoxDeep, BoxTall - .04f, BoxLong), "b");
                    foreach (int end in new[] { -1, 1 })
                        w.Small.Box(black, middle + turn * new Vector3(-side * BoxDeep / 2f, 0f, end * (BoxLong / 2f - .07f)), turn, new Vector3(.1f, BoxTall, .16f), "tb");
                }
            }
        }
        Quaternion Turn(int i) => Quaternion.LookRotation(b.Forward(b.Clamp(i)));

        /// <summary>Lattice frames across the road with pipes along the top.</summary>
        void Gantries()
        {
            for (float at = 40f; at < b.Length - 40f; at += Gantry)
            {
                int i = Mathf.RoundToInt(at / step);
                if (!Solid(i, -1) || !Solid(i, 1)) continue;
                Vector3 l = At(i, -1, .5f, 0f), r = At(i, 1, .5f, 0f);
                foreach (float o in new[] { -.6f, .6f })
                {
                    Vector3 shift = b.Forward(i) * o;
                    w.Batch.Tube(black, l + shift, l + shift + Vector3.up * 7.2f, .11f, .11f, 6);
                    w.Batch.Tube(black, r + shift, r + shift + Vector3.up * 7.2f, .11f, .11f, 6);
                    foreach (float y in new[] { 6.3f, 7.1f }) w.Batch.Tube(black, l + shift + Vector3.up * y, r + shift + Vector3.up * y, .08f, .08f, 6);
                    const int bays = 7;
                    for (int k = 0; k < bays; k++)
                        w.Small.Tube(black, Vector3.Lerp(l, r, k / (float)bays) + shift + Vector3.up * (k % 2 == 0 ? 6.3f : 7.1f), Vector3.Lerp(l, r, (k + 1f) / bays) + shift + Vector3.up * (k % 2 == 0 ? 7.1f : 6.3f), .045f, .045f, 5);
                }
                for (int k = 0; k < 3; k++)
                {
                    float radius = .16f + .09f * k;
                    Vector3 along = b.Forward(i) * (.75f - .55f * k);
                    w.Batch.Tube(k == 1 ? Box(0) : steel, l + along - b.Rights[i] * 3f + Vector3.up * (7.25f + radius), r + along + b.Rights[i] * 3f + Vector3.up * (7.25f + radius), radius, radius, 10);
                }
            }
        }

        // ------------------------------------------------ arcade
        void Arcade(int side)
        {
            float next = 0f;
            bool shut = false;
            for (int i = 0; i < b.Points.Length - 1; i++)
            {
                if (!Solid(i, side)) continue;
                float along = i * step;
                Strip(Brick, i, side, .3f, SheetFrom, BrickTo, 4.8f);
                Strip(concrete, i, side, .16f, BrickTo - .02f, BrickTo + .4f);
                Cap(concrete, i, side, .14f, .6f, BrickTo + .4f);
                if (shut) Strip(Box(Mathf.Abs((int)(next * 7f)) % Paint.Length), i, side, .24f, SheetFrom, 3.4f);
                if (along < next) continue;
                next = along + Pier;
                shut = Chance(.6f);
                w.Batch.Box(concrete, At(i, side, .3f, BrickTo / 2f + .1f), Turn(i), new Vector3(.36f, BrickTo + .2f, .7f), "b");
                w.Batch.Box(concrete, At(i, side, .26f, BrickTo + .5f), Turn(i), new Vector3(.62f, .3f, .95f), "");
                if (shut) w.Batch.Box(black, At(i, side, .2f, 3.55f) + b.Forward(i) * (Pier / 2f), Turn(i), new Vector3(.34f, .34f, Pier - .7f), "");
            }
        }

        /// <summary>Iron ribs over the road, as if the glass had gone long ago, with a lamp under every other one.</summary>
        void Arches()
        {
            const int parts = 10;
            Vector3[] last = null;
            int n = 0;
            for (float at = 8f; at < b.Length - 8f; at += Arch / 2f)
            {
                int i = Mathf.RoundToInt(at / step);
                if (!Solid(i, -1) || !Solid(i, 1)) { last = null; continue; }
                float half = Edge(i) + .3f;
                var rib = new Vector3[parts + 1];
                for (int k = 0; k <= parts; k++)
                {
                    float a = Mathf.PI * k / parts;
                    rib[k] = b.Points[i] - b.Rights[i] * (Mathf.Cos(a) * half) + Vector3.up * (BrickTo + .6f + Mathf.Sin(a) * 2.6f);
                    if (k > 0) w.Batch.Tube(black, rib[k - 1], rib[k], .085f, .085f, 6);
                }
                if (last != null) foreach (int k in new[] { 2, 4, 5, 6, 8 }) w.Small.Tube(black, last[k], rib[k], .045f, .045f, 5);
                last = rib;
                w.Small.Tube(black, rib[1], rib[parts - 1], .035f, .035f, 5);
                if (n++ % 3 != 0) continue;
                Vector3 hang = rib[parts / 2] + Vector3.down * 1.5f;
                w.Small.Tube(black, rib[parts / 2], hang, .02f, .02f, 4);
                w.Small.Tube(black, hang, hang + Vector3.down * .22f, .08f, .34f, 10, true);
                w.Small.Box(Surfaces.Lamp, hang + Vector3.down * .25f, Turn(i), new Vector3(.3f, .06f, .3f), "");
                w.Lamps.Add(hang + Vector3.down * .4f);
                w.LampColours.Add(new Color(1f, .72f, .42f) * .8f);
            }
        }
    }
}
