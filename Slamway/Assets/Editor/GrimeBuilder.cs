using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway.EditorTools
{
    /// <summary>Wears the road in: skid marks where people brake and drift, patches, tar, oil, drains and litter. Flat pictures just above the tarmac.</summary>
    public class GrimeBuilder
    {
        // ------------------------------------------------ settings
        const float Above = .014f, Piece = 5f, SkidWide = 2.35f, Lane = 3.75f;
        // ------------------------------------------------
        enum Square { Oil, Trail, Dark, Pale, Manhole, Drain, Litter, Ring }

        readonly World w;
        readonly MeshBatch batch = new MeshBatch();
        readonly System.Random random;
        readonly Material grime;
        float lift;
        public int Made { get; private set; }

        public GrimeBuilder(World world) { w = world; random = new System.Random(world.Map.Seed + 400); grime = Look(); }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)random.NextDouble());
        bool Chance(float share) => random.NextDouble() < share;

        static Material Look()
        {
            Material m = Palette.Load("RoadGrime", "Universal Render Pipeline/Lit");
            m.SetTexture("_BaseMap", Surfaces.Texture("Grime"));
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", .34f);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_EnvironmentReflections", 0f);
            m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent - 50;
            EditorUtility.SetDirty(m);
            return m;
        }

        public void Build()
        {
            float lap = w.Road.Length;
            Bends();
            foreach (MapDefinition.Zone z in w.Map.Zones)
                for (float at = z.From - 70f; at < z.To; at += Range(9f, 20f)) Skid(at, Range(-1f, 1f) * (Edge(at) - 2f), Range(14f, 38f), Range(-3f, 3f));
            foreach (Vector2 s in w.Map.Squeezes)
                for (int k = 0; k < 9; k++) Skid(s.x - Range(40f, 130f), Range(-10f, 10f), Range(18f, 40f), Range(-1f, 1f));
            for (float at = 0f; at < lap; at += Range(30f, 70f)) Skid(at, RandomLane() + Range(-.6f, .6f), Range(10f, 30f), Range(-.8f, .8f));
            for (float at = 0f; at < lap; at += Range(16f, 34f)) Strip(2, at, Range(-1f, 1f) * (Edge(at) - 2f), 2.6f, Range(24f, 60f), Range(-2f, 2f));
            foreach (int side in new[] { -1, 1 })
                for (float at = 0f; at < lap; at += 38f) if (!Chance(.15f)) Strip(3, at, side * (Edge(at) - 1.25f), side * 2.5f, 40f, 0f, side);
            for (float at = 0f; at < lap; at += Range(7f, 17f))
            {
                float edge = Edge(at), lane = RandomLane();
                float pick = Range(0f, 1f);
                if (pick < .24f) Spot(Square.Oil, at, lane, Range(1.4f, 3.2f), Range(1.6f, 4f));
                else if (pick < .42f) Spot(Square.Trail, at, lane, 2.2f, Range(4f, 9f));
                else if (pick < .56f) Spot(Square.Dark, at, lane, Range(1.6f, 3.6f), Range(2f, 9f));
                else if (pick < .66f) Spot(Square.Pale, at, lane, Range(1.6f, 3.6f), Range(2f, 6f));
                else if (pick < .74f) Spot(Square.Manhole, at, lane - 1.875f * .2f, .95f, .95f);
                else if (pick < .82f) Spot(Square.Drain, at, (Chance(.5f) ? 1f : -1f) * (edge - .45f), .85f, 1f);
                else if (pick < .97f) Spot(Square.Litter, at, (Chance(.5f) ? 1f : -1f) * (edge - Range(.6f, 1.8f)), 2.2f, 3f);
                else if (edge > 12f) Spot(Square.Ring, at, Range(-6f, 6f), 9f, 9f);
            }
            foreach (BranchLayout b in w.Branches) Branch(b);
            foreach (GameObject go in batch.Finish("Grime", w.Root, w.Store, false, LiveReflections.HiddenLayer))
                go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        float Edge(float at) => w.EdgeAt(w.Index(at));
        float RandomLane() => (random.Next(6) - 2.5f) * Lane;

        /// <summary>Rubber where the bends make people brake, and on through them, drifting wide.</summary>
        void Bends()
        {
            for (int i = 0; i < w.Count; i += Mathf.Max(1, Mathf.RoundToInt(6f / w.Step)))
            {
                float bend = w.Road.Curvature[i], sharp = Mathf.InverseLerp(1f / 420f, 1f / 110f, Mathf.Abs(bend));
                float soon = Mathf.InverseLerp(1f / 420f, 1f / 110f, Mathf.Abs(w.Road.Curvature[w.Wrap(i + Mathf.RoundToInt(70f / w.Step))]));
                if (Chance(Mathf.Max(sharp * .8f, soon * .55f))) Skid(w.At(i), Range(-1f, 1f) * (w.EdgeAt(i) - 2.2f), Range(18f, 45f), Range(-1f, 1f) * (1f + 4f * sharp));
            }
        }

        void Skid(float at, float x, float length, float drift) => Strip(random.Next(2), at, x, SkidWide, length, drift);

        /// <summary>One of the long pictures, laid along the road and sliding sideways by drift metres.</summary>
        void Strip(int which, float at, float x, float wide, float length, float drift, int hug = 0)
        {
            int parts = Mathf.CeilToInt(length / Piece);
            float up = Rise(), half = wide / 2f;
            Vector3 P(float t, float across)
            {
                float d = at + t * length;
                float middle = hug != 0 ? hug * (Edge(d) - Mathf.Abs(wide) / 2f) : x + drift * t * t;
                float edge = Edge(d) - .05f;
                return On(d, Mathf.Clamp(middle + across, -edge, edge), up);
            }
            if (hug == 0 && (Mathf.Abs(x) + Mathf.Abs(half) > Edge(at) || Mathf.Abs(x + drift) + Mathf.Abs(half) > Edge(at + length))) return;
            float u0 = which / 8f, u1 = (which + 1) / 8f;
            for (int k = 0; k < parts; k++)
            {
                float a = (float)k / parts, b = (k + 1f) / parts;
                // A left-hand gutter runs its picture the other way round, so turn the corners too.
                if (half > 0f) Quad(P(a, -half), P(b, -half), P(b, half), P(a, half), V(u0, a), V(u0, b), V(u1, b), V(u1, a));
                else Quad(P(a, half), P(b, half), P(b, -half), P(a, -half), V(u1, a), V(u1, b), V(u0, b), V(u0, a));
            }
            Made++;
        }

        void Spot(Square what, float at, float x, float wide, float length)
        {
            if (Mathf.Abs(x) + wide / 2f > Edge(at) || Mathf.Abs(x) + wide / 2f > Edge(at + length)) return;
            float up = Rise();
            int parts = Mathf.CeilToInt(length / Piece);
            Rect r = Cell(what);
            for (int k = 0; k < parts; k++)
            {
                float a = (float)k / parts, b = (k + 1f) / parts, l = x - wide / 2f, h = x + wide / 2f;
                float va = Mathf.Lerp(r.yMin, r.yMax, a), vb = Mathf.Lerp(r.yMin, r.yMax, b);
                Quad(On(at + a * length, l, up), On(at + b * length, l, up), On(at + b * length, h, up), On(at + a * length, h, up), V(r.xMin, va), V(r.xMin, vb), V(r.xMax, vb), V(r.xMax, va));
            }
            Made++;
        }

        static Rect Cell(Square what) => new Rect(.5f + (int)what % 2 * .25f, (int)what / 2 * .25f, .25f, .25f);

        void Branch(BranchLayout b)
        {
            int last = b.Points.Length - 1;
            float step = b.Length / last;
            Vector3 P(float d, float x, float up)
            {
                float f = Mathf.Clamp(d / step, 0f, last - .001f);
                int i = (int)f;
                return Vector3.Lerp(b.Points[i], b.Points[i + 1], f - i) + Vector3.Lerp(b.Rights[i], b.Rights[i + 1], f - i) * x + Vector3.up * up;
            }
            for (float d = 90f; d < b.Length - 110f; d += Range(5f, 13f))
            {
                float room = b.Widths[b.Clamp(Mathf.RoundToInt(d / step))], up = Rise();
                bool skid = Chance(.4f);
                float wide = skid ? SkidWide : Range(1.4f, 3f), length = skid ? Range(14f, 30f) : Range(1.6f, 5f), x = Range(-1f, 1f) * (room - wide / 2f - .1f);
                Rect r = skid ? new Rect(random.Next(2) / 8f, 0f, .125f, 1f) : Cell((Square)new[] { 0, 0, 1, 2, 3, 6, 6 }[random.Next(7)]);
                int parts = Mathf.CeilToInt(length / Piece);
                for (int k = 0; k < parts; k++)
                {
                    float s = (float)k / parts, t = (k + 1f) / parts, vs = Mathf.Lerp(r.yMin, r.yMax, s), vt = Mathf.Lerp(r.yMin, r.yMax, t);
                    Quad(P(d + s * length, x - wide / 2f, up), P(d + t * length, x - wide / 2f, up), P(d + t * length, x + wide / 2f, up), P(d + s * length, x + wide / 2f, up), V(r.xMin, vs), V(r.xMin, vt), V(r.xMax, vt), V(r.xMax, vs));
                }
                Made++;
            }
        }

        // Each picture sits a hair higher than the last, so overlaps don't flicker.
        float Rise() { lift = (lift + .0007f) % .008f; return Above + lift; }
        Vector3 On(float d, float x, float up)
        {
            float f = Mathf.Repeat(d, w.Road.Length) / w.Step;
            int i = (int)f;
            Vector3 a = w.Point(i) + w.Right(i) * x, b = w.Point(i + 1) + w.Right(i + 1) * x;
            return Vector3.Lerp(a, b, f - i) + Vector3.up * up;
        }
        static Vector2 V(float x, float y) => new Vector2(x, y);
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud) => batch.Quad(grime, a, b, c, d, ua, ub, uc, ud);
    }
}
