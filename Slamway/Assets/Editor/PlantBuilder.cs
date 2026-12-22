using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Street trees, palms and wild trees, built from bark tubes and leafy cards. Leaves are lit as part of a round
    /// crown, not as flat cards. The pictures come from Tools/Textures/plant_textures.py.
    /// </summary>
    public class PlantBuilder
    {
        // ------------------------------------------------ settings
        const float StreetGap = 13f, PalmGap = 17f;
        const int WildTrees = 750;
        /// <summary>Parts of the palm picture, left to right: green frond, dry frond, trunk.</summary>
        static readonly Vector2 Green = new Vector2(.005f, .395f), Dry = new Vector2(.415f, .785f), Stem = new Vector2(.825f, .995f);
        // ------------------------------------------------
        readonly World w;
        System.Random dice;
        readonly MeshBatch leaves = new MeshBatch();
        readonly Material bark = Surfaces.Bark, leaf = Surfaces.Cutout("LeavesReal", "Leaves", "#B9BFA6"), frond = Surfaces.Cutout("PalmReal", "Palm", "#C4C6A8");

        public PlantBuilder(World world) { w = world; }

        public void Build()
        {
            if (w.Map.City) Streets(); else Wild();
            leaves.Finish("Leaves", w.Root, w.Store);
        }

        void Streets()
        {
            bool palms = w.Map.Trees == MapDefinition.Plant.Palm;
            float gap = palms ? PalmGap : StreetGap;
            foreach (int side in new[] { -1, 1 })
                for (float at = 9f; at < w.Road.Length; at += gap)
                {
                    int i = w.Index(at);
                    if (w.WalkAt(i, side) < 3f || w.Mouth(i, side, 3f) || w.Ledge(i, side, 6f) || w.Chance(.18f)) continue;
                    // Give the lamps room.
                    if (Mathf.Abs((i - 4) % 10) < 2) at += 5f;
                    i = w.Index(at);
                    if (w.WalkAt(i, side) < 3f || w.Mouth(i, side, 3f)) continue;
                    if (w.Busy.Contains((i, side))) continue;
                    Vector3 foot = w.Beside(i, side * (w.WallAt(i, side) + 1.6f));
                    foot.y = w.Point(i).y;
                    w.Small.Box(Surfaces.Dirt, foot + Vector3.up * .05f, Quaternion.LookRotation(w.Forward(i)), new Vector3(1.4f, .14f, 1.4f));
                    if (palms) Palm(foot, w.Range(7.5f, 11.5f)); else Tree(foot, w.Range(.62f, .85f), true);
                }
            // A few on the beach.
            for (int n = 0; palms && n < 900; n++)
            {
                int i = w.Random.Next(w.Count);
                Vector3 p = w.Beside(i, w.Range(22f, 60f));
                if (!w.Map.IsBeach(p.x, p.z) || w.GroundAt(p) < w.Map.SeaLevel + 1.6f || !w.Dry(p) || !w.Claim(p, Quaternion.identity, 5f, 5f)) continue;
                p.y = w.GroundAt(p) - .1f;
                Palm(p, w.Range(6f, 11f));
            }
        }

        void Wild()
        {
            for (int n = 0; n < WildTrees; n++)
            {
                int i = w.Random.Next(w.Count);
                float side = (w.Chance(.5f) ? 1f : -1f) * w.Range(20f, 95f);
                Vector3 p = w.Beside(i, side);
                if (!w.Dry(p) || !w.Claim(p, Quaternion.identity, 4.5f, 4.5f)) continue;
                w.Nearest(p, out float near);
                if (Mathf.Abs(near) < 20f) continue;
                p.y = w.GroundAt(p) - .15f;
                if (n % 4 == 0) Bush(p, w.Range(1.1f, 2f)); else Tree(p, w.Range(.8f, 1.3f), false);
            }
        }

        /// <summary>
        /// Each plant takes a fixed number of draws from the map's dice and then rolls its own, so changing how a
        /// plant looks never moves anything else on the map.
        /// </summary>
        void Seed(int draws)
        {
            dice = new System.Random((int)(w.Random.NextDouble() * int.MaxValue));
            for (int i = 1; i < draws; i++) w.Random.NextDouble();
        }
        float Range(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());

        /// <summary>
        /// One spray of leaves, bent across its middle so it has depth. look picks a picture: 0 sunlit, 1 middle,
        /// 2 warm, 3 shaded. The corners are lit as part of the crown and of the clump they sit in.
        /// </summary>
        void Spray(Vector3 at, Vector3 facing, float half, int look, Vector3 heart, Vector3 clump)
        {
            Quaternion q = Quaternion.LookRotation(facing) * Quaternion.Euler(0f, 0f, Range(0f, 360f));
            Vector3 x = q * Vector3.right * half, y = q * Vector3.up * half, back = q * Vector3.forward * (half * -.5f);
            Vector3 N(Vector3 p) => ((p - heart).normalized * .75f + (p - clump).normalized * .35f + Vector3.up * .2f).normalized;
            Vector3 a = at - x - y, b = at - x + y + back, c = at + x + y, d = at + x - y + back;
            float u = look % 2 * .5f, v = look / 2 * .5f;
            leaves.Quad(leaf, a, b, c, d, new Vector2(u, v), new Vector2(u, v + .5f), new Vector2(u + .5f, v + .5f), new Vector2(u + .5f, v), N(a), N(b), N(c), N(d));
        }

        void Tree(Vector3 foot, float size, bool neat)
        {
            Seed(87);
            float trunk = (neat ? 3.3f : 2.5f) * size, tall = 8.6f * size;
            Vector3 fork = foot + new Vector3(Range(-.15f, .15f), trunk, Range(-.15f, .15f)), flare = Vector3.Lerp(foot, fork, .14f);
            w.Batch.Tube(bark, foot + Vector3.down * .3f, flare, .29f * size, .19f * size, 6);
            w.Batch.Tube(bark, flare, fork, .19f * size, .14f * size, 6);
            Vector3 heart = foot + Vector3.up * (trunk + (tall - trunk) * .47f);
            float around = Range(0f, 360f), warm = Range(0f, .55f);
            // Five limbs and a leader, each holding a clump of leaves. Together they make a round, uneven crown.
            for (int k = 0; k < 6; k++)
            {
                bool leader = k == 5;
                Quaternion turn = Quaternion.Euler(0f, around + k * 72f + Range(-14f, 14f), 0f);
                Vector3 clump = leader ? heart + new Vector3(Range(-.3f, .3f), 1.35f, Range(-.3f, .3f)) * size
                    : heart + turn * new Vector3(0f, (k % 2 == 0 ? -.45f : .3f) + Range(-.25f, .25f), Range(1.35f, 1.8f)) * size;
                // Limbs leave the fork steeply, then lean out.
                Vector3 bend = Vector3.Lerp(fork, clump, .5f) + Vector3.up * (leader ? 0f : .3f * size);
                if (!leader) w.Batch.Tube(bark, fork + Vector3.down * (.12f * size), bend, .095f * size, .06f * size, 3);
                w.Batch.Tube(bark, leader ? fork : bend, clump, (leader ? .10f : .06f) * size, .022f * size, 3);
                float spin = Range(0f, 360f), bulk = Range(.88f, 1.12f);
                int sprays = k % 2 == 0 ? 7 : 6;
                for (int s = 0; s < sprays; s++)
                {
                    // Spread evenly over a ball.
                    float high = 1f - (s + .5f) * 2f / sprays, flat = Mathf.Sqrt(1f - high * high);
                    Vector3 way = Quaternion.Euler(0f, spin + s * 137.5f, 0f) * new Vector3(0f, high, flat);
                    Vector3 at = clump + way * (Range(.7f, 1.02f) * bulk * size), outward = (at - heart).normalized;
                    float depth = (at - heart).magnitude / size;
                    // No spray sticks out on its own.
                    if (depth > 2.25f) at = heart + outward * (2.25f * size);
                    int look = depth < 1.25f || outward.y < -.5f ? 3 : dice.NextDouble() < warm ? 2 : outward.y > .1f ? 0 : 1;
                    // Turn each spray in a clump a different way, mostly upright, so some always face the road.
                    Vector3 facing = Quaternion.Euler(Range(-38f, 22f), spin + s * 180f * 3f / sprays + Range(-12f, 12f), 0f) * Vector3.forward;
                    Spray(at, facing, Range(.95f, 1.32f) * bulk * size, look, heart, clump);
                }
            }
        }

        void Bush(Vector3 foot, float size)
        {
            Seed(13);
            float around = Range(0f, 360f);
            Vector3 heart = foot + Vector3.up * (size * .15f);
            for (int k = 0; k < 9; k++)
            {
                float lift = k < 5 ? Range(12f, 28f) : k < 8 ? Range(45f, 60f) : 88f;
                Vector3 way = Quaternion.Euler(-lift, around + (k < 5 ? k * 72f : k * 120f + 30f) + Range(-12f, 12f), 0f) * Vector3.forward;
                Vector3 facing = way + new Vector3(Range(-.5f, .5f), Range(0f, .5f), Range(-.5f, .5f));
                Spray(heart + way * (size * Range(.42f, .58f)), facing, size * Range(.44f, .56f), k < 5 ? 1 + 2 * (k % 2) : k % 3, heart, heart);
            }
        }

        /// <summary>A length of palm trunk. Its picture repeats upwards every 2.6 m.</summary>
        void Stalk(Vector3 from, Vector3 to, float r0, float r1, float v0, float v1)
        {
            const int Sides = 7;
            for (int i = 0; i < Sides; i++)
            {
                Vector3 n0 = Quaternion.Euler(0f, i * 360f / Sides, 0f) * Vector3.forward, n1 = Quaternion.Euler(0f, (i + 1) * 360f / Sides, 0f) * Vector3.forward;
                float u0 = Mathf.Lerp(Stem.x, Stem.y, (float)i / Sides), u1 = Mathf.Lerp(Stem.x, Stem.y, (i + 1f) / Sides);
                leaves.Quad(frond, from + n0 * r0, to + n0 * r1, to + n1 * r1, from + n1 * r0, new Vector2(u0, v0), new Vector2(u0, v1), new Vector2(u1, v1), new Vector2(u1, v0), n0, n0, n1, n1);
            }
        }

        /// <summary>One frond that curves down under its weight. Its two sides hang from the spine like a tent.</summary>
        void Frond(Vector3 root, float yaw, float lift, float length, float sag, Vector2 part, int bends, bool tent, Vector3 heart)
        {
            const float Half = .8f;
            float middle = (part.x + part.y) / 2f;
            Vector3 p = root, right = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
            Vector3 N(Vector3 at, Vector3 face) => ((at - heart).normalized * .6f + face * .6f + Vector3.up * .25f).normalized;
            for (int s = 0; s < bends; s++)
            {
                float v0 = (float)s / bends, v1 = (s + 1f) / bends, pitch = lift - sag * v0;
                Quaternion q = Quaternion.Euler(-pitch, yaw, 0f), q0 = Quaternion.Euler(-(pitch + sag / bends / 2f), yaw, 0f), q1 = Quaternion.Euler(-(pitch - sag / bends / 2f), yaw, 0f);
                Vector3 next = p + q * Vector3.forward * (length / bends), up0 = q0 * Vector3.up, up1 = q1 * Vector3.up;
                if (tent)
                    foreach (float side in new[] { -1f, 1f })
                    {
                        // Leaflets droop more towards the tip.
                        Vector3 r0 = (right * side - up0 * (.35f + .3f * v0)).normalized * Half, r1 = (right * side - up1 * (.35f + .3f * v1)).normalized * Half;
                        Vector3 f0 = (up0 + right * (side * .5f)).normalized, f1 = (up1 + right * (side * .5f)).normalized;
                        float edge = side < 0f ? part.x : part.y;
                        leaves.Quad(frond, p, next, next + r1, p + r0, new Vector2(middle, v0), new Vector2(middle, v1), new Vector2(edge, v1), new Vector2(edge, v0),
                            N(p, up0), N(next, up1), N(next + r1, f1), N(p + r0, f0));
                    }
                else
                    leaves.Quad(frond, p - right * Half, next - right * Half, next + right * Half, p + right * Half, new Vector2(part.x, v0), new Vector2(part.x, v1), new Vector2(part.y, v1), new Vector2(part.y, v0),
                        N(p, up0), N(next, up1), N(next, up1), N(p, up0));
                p = next;
            }
        }

        void Palm(Vector3 foot, float tall)
        {
            Seed(37);
            Vector3 lean = Quaternion.Euler(0f, Range(0f, 360f), 0f) * Vector3.forward * (tall * Range(.03f, .13f)), last = foot + Vector3.down * .3f;
            // A swollen foot, a slim trunk, and a thicker head where old fronds broke off.
            float[] at = { .07f, .36f, .66f, .92f, 1f }, thick = { .21f, .165f, .145f, .15f, .21f };
            float r = .33f, v = 0f;
            for (int k = 0; k < at.Length; k++)
            {
                Vector3 next = foot + Vector3.up * (tall * at[k]) + lean * (at[k] * at[k]);
                float v1 = v + (next - last).magnitude / 2.6f;
                Stalk(last, next, r, thick[k], v, v1);
                last = next; r = thick[k]; v = v1;
            }
            Vector3 heart = last + Vector3.down * .7f;
            last += Vector3.down * .08f;
            float around = Range(0f, 360f);
            for (int k = 0; k < 15; k++)
            {
                // Young fronds stand up in the middle, older ones arch out and hang.
                float age = 1f - k / 14f, lift = Mathf.Lerp(76f, -10f, Mathf.Pow(age, .95f)) + Range(-7f, 7f);
                Frond(last, around + k * 137.5f + Range(-9f, 9f), lift, Range(3.1f, 3.9f) * Mathf.Lerp(.85f, 1f, age), Range(62f, 88f), Green, 3, true, heart);
            }
            // Dry ones hang against the trunk.
            for (int k = 0; k < 4; k++)
                Frond(last + Vector3.down * .12f, around + k * 90f + Range(-30f, 30f), Range(-58f, -40f), Range(1.5f, 2.2f), Range(26f, 38f), Dry, 2, false, heart);
        }
    }
}
