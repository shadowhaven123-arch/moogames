using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Joins kit pieces into big meshes, one per style and patch of ground. Patches by the road come twice, modelled
    /// and flat, and swap over with distance. Both show the same picture.
    /// </summary>
    public class KitBatch
    {
        // ------------------------------------------------ settings
        const float NearPatch = 110f, Patch = 220f, FarPatch = 900f;
        /// <summary>Metres from the middle of a patch where the flat walls take over, at a 60 degree view and the PC quality's LOD bias.</summary>
        const float SwapAt = 185f, ViewAngle = 60f, LodBias = 2f, GroupSize = 60f;
        // ------------------------------------------------
        /// <summary>Modelled is only seen close to, Flat only from afar, Plain always.</summary>
        public enum Level { Modelled, Flat, Plain, Far }
        public const int SignStyle = 5;

        class Pile { public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Vector2> UV = new List<Vector2>(); public readonly List<int> T = new List<int>(); }

        readonly Dictionary<(Level, int, int, int), Pile> piles = new Dictionary<(Level, int, int, int), Pile>();
        (int, int) cell;
        Level always;
        public readonly long[] Triangles = new long[4];
        public int Renderers { get; private set; }

        /// <summary>Everything up to the next call belongs to one building, and stays in one patch.</summary>
        public void Begin(Vector3 at, bool modelled, bool far)
        {
            always = far ? Level.Far : Level.Plain;
            Modelled = modelled;
            float size = modelled ? NearPatch : far ? FarPatch : Patch;
            cell = (Mathf.FloorToInt(at.x / size), Mathf.FloorToInt(at.z / size));
        }
        public bool Modelled { get; private set; }

        Pile At(Level level, int style)
        {
            var key = (level, cell.Item1, cell.Item2, style);
            if (!piles.TryGetValue(key, out Pile pile)) piles[key] = pile = new Pile();
            return pile;
        }

        /// <summary>Which piles something goes in: close to, from afar, or both.</summary>
        IEnumerable<Level> Levels(bool near, bool afar)
        {
            if (!Modelled) { if (afar) yield return always; yield break; }
            if (near) yield return Level.Modelled;
            if (afar) yield return Level.Flat;
        }

        /// <summary>A kit piece. Corner is 1 when it ends at the left corner of the building, 2 the right, 3 both: ledges and piers there run on to meet the next wall. Stretch pulls a cornice to the length of its wall, with its ends cut to meet round the corners.</summary>
        public void Add(int style, KitAssets.Piece piece, Vector3 at, Vector3 right, Vector3 outward, Vector2 shift = default, float stretch = 0f, bool near = true, bool afar = false, int corner = 0, float length = 0f)
        {
            foreach (Level level in Levels(near, afar))
            {
                Pile p = At(level, style);
                int first = p.V.Count;
                for (int i = 0; i < piece.Points.Length; i++)
                {
                    Vector3 v = piece.Points[i], n = piece.Normals[i];
                    Vector2 uv = piece.UV[i];
                    if (stretch > 0f)
                    {
                        v.x = v.x < 1f ? -v.z : stretch + v.z;
                        uv.x = v.x / KitAssets.Tile;
                    }
                    else if ((corner & 1) != 0 && v.x < .002f) v.x = -v.z;
                    else if ((corner & 2) != 0 && v.x > length - .002f) v.x = length + v.z;
                    p.V.Add(at + right * v.x + Vector3.up * v.y + outward * v.z);
                    p.N.Add(right * n.x + Vector3.up * n.y + outward * n.z);
                    p.UV.Add(uv + shift);
                }
                foreach (int t in piece.Triangles) p.T.Add(first + t);
                Triangles[(int)level] += piece.Triangles.Length / 3;
            }
        }

        /// <summary>A flat rectangle standing on at, w to the right and h up (or h back, for a roof). The picture is given in metres.</summary>
        public void Quad(int style, Vector3 at, Vector3 right, Vector3 up, Rect picture, bool near, bool afar, float sheet = KitAssets.Tile)
        {
            foreach (Level level in Levels(near, afar))
            {
                Pile p = At(level, style);
                int v = p.V.Count;
                p.V.Add(at); p.V.Add(at + up); p.V.Add(at + up + right); p.V.Add(at + right);
                Vector3 n = Vector3.Cross(up, right).normalized;
                for (int i = 0; i < 4; i++) p.N.Add(n);
                p.UV.Add(new Vector2(picture.xMin, picture.yMin) / sheet); p.UV.Add(new Vector2(picture.xMin, picture.yMax) / sheet);
                p.UV.Add(new Vector2(picture.xMax, picture.yMax) / sheet); p.UV.Add(new Vector2(picture.xMax, picture.yMin) / sheet);
                p.T.Add(v); p.T.Add(v + 1); p.T.Add(v + 2); p.T.Add(v); p.T.Add(v + 2); p.T.Add(v + 3);
                Triangles[(int)level] += 2;
            }
        }

        struct Point { public Vector3 Place; public uint Normal, Tangent; public Vector2 UV; }
        static uint Pack(Vector4 v)
        {
            uint One(float f) => (uint)(byte)(sbyte)Mathf.RoundToInt(Mathf.Clamp(f, -1f, 1f) * 127f);
            return One(v.x) | One(v.y) << 8 | One(v.z) << 16 | One(v.w) << 24;
        }

        /// <summary>A mesh with its directions squeezed into bytes, which nearly halves its size.</summary>
        static Mesh Compact(string name, Pile p)
        {
            var full = new Mesh { indexFormat = IndexFormat.UInt32 };
            full.SetVertices(p.V);
            full.SetNormals(p.N);
            full.SetUVs(0, p.UV);
            full.SetTriangles(p.T, 0);
            full.RecalculateTangents();
            Vector4[] tangents = full.tangents;
            Object.DestroyImmediate(full);
            var points = new Point[p.V.Count];
            for (int i = 0; i < points.Length; i++) points[i] = new Point { Place = p.V[i], Normal = Pack(p.N[i]), Tangent = Pack(tangents[i]), UV = p.UV[i] };
            var mesh = new Mesh { name = name, indexFormat = points.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(points.Length, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.SNorm8, 4), new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(points, 0, 0, points.Length);
            mesh.SetTriangles(p.T, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Finish(World w)
        {
            var holder = new GameObject("Buildings").transform;
            holder.SetParent(w.Root, false);
            var groups = new Dictionary<(int, int), (List<Renderer> Near, List<Renderer> Flat)>();
            foreach (var pair in piles)
            {
                (Level level, int x, int z, int style) = pair.Key;
                Pile p = pair.Value;
                string name = (style == SignStyle ? "Signs" : KitAssets.Styles[style]) + "_" + level + "_" + x + "_" + z;
                Mesh mesh = Compact("Kit" + name, p);
                w.Store(mesh);
                // Already joined, so there is nothing for static batching to add.
                var go = new GameObject(name);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var look = go.AddComponent<MeshRenderer>();
                look.sharedMaterial = style == SignStyle ? KitAssets.Signs : KitAssets.Wall(style, (int)((uint)(x * 7 + z * 13 + style) % KitAssets.Shades));
                look.shadowCastingMode = level == Level.Far || style == SignStyle ? ShadowCastingMode.Off : ShadowCastingMode.On;
                Renderers++;
                if (level >= Level.Plain) { go.transform.SetParent(holder, false); continue; }
                if (!groups.TryGetValue((x, z), out var group)) groups[(x, z)] = group = (new List<Renderer>(), new List<Renderer>());
                (level == Level.Modelled ? group.Near : group.Flat).Add(look);
            }
            foreach (var pair in groups)
            {
                var bounds = pair.Value.Near.Count > 0 ? pair.Value.Near[0].bounds : pair.Value.Flat[0].bounds;
                foreach (Renderer r in pair.Value.Near) bounds.Encapsulate(r.bounds);
                foreach (Renderer r in pair.Value.Flat) bounds.Encapsulate(r.bounds);
                var go = new GameObject("Block_" + pair.Key.Item1 + "_" + pair.Key.Item2);
                go.transform.SetParent(holder, false);
                go.transform.position = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                foreach (Renderer r in pair.Value.Near) r.transform.SetParent(go.transform, true);
                foreach (Renderer r in pair.Value.Flat) r.transform.SetParent(go.transform, true);
                var swap = go.AddComponent<LODGroup>();
                swap.fadeMode = LODFadeMode.None;
                float share = GroupSize * LodBias / (2f * SwapAt * Mathf.Tan(ViewAngle * Mathf.Deg2Rad / 2f));
                swap.SetLODs(new[] { new LOD(share, pair.Value.Near.ToArray()), new LOD(0f, pair.Value.Flat.ToArray()) });
                // Judged by distance alone, however tall the buildings are.
                swap.localReferencePoint = Vector3.up * 8f;
                swap.size = GroupSize;
            }
            piles.Clear();
        }
    }
}
