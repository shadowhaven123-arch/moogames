using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Collects static geometry and joins it into a few big meshes, one per material and patch of ground, so a
    /// whole city costs little to draw. UVs are in metres unless given.
    /// </summary>
    public class MeshBatch
    {
        const float Patch = 220f, FarPatch = 900f;
        const int FarKey = 100000;
        /// <summary>Says which places are too far from the road to need small patches or shadows.</summary>
        public Func<Vector3, bool> IsFar;

        class Pile
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();
        }

        readonly Dictionary<(int, int, Material), Pile> piles = new Dictionary<(int, int, Material), Pile>();
        public int Triangles { get; private set; }

        Pile At(Vector3 p, Material m)
        {
            bool far = IsFar != null && IsFar(p);
            float size = far ? FarPatch : Patch;
            var key = (Mathf.FloorToInt(p.x / size) + (far ? FarKey : 0), Mathf.FloorToInt(p.z / size), m);
            if (!piles.TryGetValue(key, out Pile pile)) piles[key] = pile = new Pile();
            return pile;
        }

        /// <summary>Four corners, clockwise as seen from the front.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3? normal = null)
        {
            Pile p = At(a, m);
            int v = p.V.Count;
            Vector3 n = normal ?? Vector3.Cross(b - a, c - a).normalized;
            p.V.Add(a); p.V.Add(b); p.V.Add(c); p.V.Add(d);
            p.UV.Add(ua); p.UV.Add(ub); p.UV.Add(uc); p.UV.Add(ud);
            for (int i = 0; i < 4; i++) p.N.Add(n);
            p.T.Add(v); p.T.Add(v + 1); p.T.Add(v + 2); p.T.Add(v); p.T.Add(v + 2); p.T.Add(v + 3);
            Triangles += 2;
        }

        /// <summary>Four corners with a normal each, for soft round shapes such as leaves. Splits from a to c.</summary>
        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
        {
            Pile p = At(a, m);
            int v = p.V.Count;
            p.V.Add(a); p.V.Add(b); p.V.Add(c); p.V.Add(d);
            p.UV.Add(ua); p.UV.Add(ub); p.UV.Add(uc); p.UV.Add(ud);
            p.N.Add(na); p.N.Add(nb); p.N.Add(nc); p.N.Add(nd);
            p.T.Add(v); p.T.Add(v + 1); p.T.Add(v + 2); p.T.Add(v); p.T.Add(v + 2); p.T.Add(v + 3);
            Triangles += 2;
        }

        public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            float w = (d - a).magnitude, h = (b - a).magnitude;
            Quad(m, a, b, c, d, Vector2.zero, new Vector2(0, h), new Vector2(w, h), new Vector2(w, 0));
        }

        /// <summary>A box about its centre. Leave faces out with skip: any of the letters t b l r f k.</summary>
        public void Box(Material m, Vector3 centre, Quaternion turn, Vector3 size, string skip = "b")
        {
            Vector3 h = size / 2f;
            Vector3 P(float x, float y, float z) => centre + turn * new Vector3(x * h.x, y * h.y, z * h.z);
            if (skip.IndexOf('k') < 0) Quad(m, P(-1, -1, -1), P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1));
            if (skip.IndexOf('f') < 0) Quad(m, P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), P(-1, -1, 1));
            if (skip.IndexOf('l') < 0) Quad(m, P(-1, -1, 1), P(-1, 1, 1), P(-1, 1, -1), P(-1, -1, -1));
            if (skip.IndexOf('r') < 0) Quad(m, P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1));
            if (skip.IndexOf('t') < 0) Quad(m, P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), P(1, 1, -1));
            if (skip.IndexOf('b') < 0) Quad(m, P(-1, -1, 1), P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1));
        }

        /// <summary>A round post between two points.</summary>
        public void Tube(Material m, Vector3 from, Vector3 to, float r0, float r1, int sides = 8, bool cap = false)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? Vector3.right : Vector3.up).normalized, w = Vector3.Cross(axis, u);
            Pile p = At(from, m);
            int v = p.V.Count;
            float length = (to - from).magnitude, round = Mathf.PI * 2f * Mathf.Max(r0, r1);
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                Vector3 n = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                p.V.Add(from + n * r0); p.V.Add(to + n * r1);
                p.N.Add(n); p.N.Add(n);
                p.UV.Add(new Vector2(round * i / sides, 0)); p.UV.Add(new Vector2(round * i / sides, length));
                if (i == sides) break;
                int k = v + i * 2;
                p.T.AddRange(new[] { k, k + 2, k + 1, k + 1, k + 2, k + 3 });
                Triangles += 2;
            }
            if (!cap) return;
            v = p.V.Count;
            p.V.Add(to); p.N.Add(axis); p.UV.Add(Vector2.zero);
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                Vector3 n = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                p.V.Add(to + n * r1); p.N.Add(axis); p.UV.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r1);
                if (i < sides) { p.T.AddRange(new[] { v, v + 1 + i, v + 2 + i }); Triangles++; }
            }
        }

        /// <summary>
        /// Sweeps a cross-section along a path. shape gives (metres right, metres up) points for each sample,
        /// or null to leave a gap. Listing points left to right makes a surface that faces up.
        /// </summary>
        public void Sweep(Material m, Func<int, Vector3> at, Func<int, Vector3> right, int first, int last, float spacing,
            Func<int, Vector2[]> shape, float[] across = null, float along = 1f)
        {
            Vector2[] a = shape(first);
            for (int i = first; i < last; i++)
            {
                Vector2[] b = shape(i + 1);
                if (a != null && b != null)
                {
                    Vector3 pa = at(i), pb = at(i + 1), ra = right(i), rb = right(i + 1);
                    Vector3 up = Vector3.Cross(pb - pa, ra).normalized;
                    float u = 0f;
                    for (int k = 0; k < a.Length - 1; k++)
                    {
                        Vector2 d = a[k + 1] - a[k];
                        float next = across != null ? across[k + 1] : u + d.magnitude;
                        if (across != null) u = across[k];
                        if (d.sqrMagnitude > 1e-6f || (b[k + 1] - b[k]).sqrMagnitude > 1e-6f)
                        {
                            if (d.sqrMagnitude < 1e-6f) d = b[k + 1] - b[k];
                            Vector3 n = (up * d.x - ra * d.y).normalized;
                            Quad(m, pa + ra * a[k].x + up * a[k].y, pb + rb * b[k].x + up * b[k].y, pb + rb * b[k + 1].x + up * b[k + 1].y, pa + ra * a[k + 1].x + up * a[k + 1].y,
                                new Vector2(u, i * spacing * along), new Vector2(u, (i + 1) * spacing * along), new Vector2(next, (i + 1) * spacing * along), new Vector2(next, i * spacing * along), n);
                        }
                        u = next;
                    }
                }
                a = b;
            }
        }

        /// <summary>Makes the objects. Returns them so callers can add colliders or change shadows.</summary>
        public List<GameObject> Finish(string name, Transform parent, Action<Mesh> store, bool shadows = true, int layer = 0, bool collide = false)
        {
            var made = new List<GameObject>();
            foreach (var pair in piles)
            {
                Pile p = pair.Value;
                var mesh = new Mesh { name = name + "_" + pair.Key.Item3.name + "_" + made.Count, indexFormat = p.V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(p.V);
                mesh.SetNormals(p.N);
                mesh.SetUVs(0, p.UV);
                mesh.SetTriangles(p.T, 0);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                store(mesh);
                var go = new GameObject(mesh.name) { isStatic = true, layer = layer };
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Key.Item3;
                renderer.shadowCastingMode = shadows && pair.Key.Item1 < FarKey / 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
                made.Add(go);
            }
            piles.Clear();
            return made;
        }
    }
}
