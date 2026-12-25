using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>The building kit from Tools/Blender/make_city_kit.py: pieces to copy from, and one material per style.</summary>
    public static class KitAssets
    {
        // ------------------------------------------------ settings. The sizes match the script.
        public const float Tile = 24f, Bay = 3f, Floor = 3.4f, Street = 4.8f, Unit = 6f;
        public const float FloorsAt = 4.8f, PlainAt = 20.4f, TrimAt = 22.4f, MetalAt = 23.2f, SignSheet = 10.4f;
        /// <summary>The same order as the shares in MapDefinition.District.</summary>
        public static readonly string[] Styles = { "Glass", "Stone", "Brick", "Concrete", "Works" };
        /// <summary>Each patch of town gets one of these, so whole blocks of the same style don't look alike.</summary>
        static readonly string[][] Tints =
        {
            new[] { "#FFFFFF", "#D8DEE0", "#E6D9C6" }, new[] { "#FFFFFF", "#D9D6D0", "#E8D8BE" }, new[] { "#FFFFFF", "#D3C2B4", "#C2AFA8" },
            new[] { "#FFFFFF", "#D4D2CC", "#E4D6C4" }, new[] { "#FFFFFF", "#DCCDBB", "#C9BFB9" }
        };
        public const int Shades = 3;
        const string Models = "Assets/Art/Models/Kit/", Textures = "Assets/Art/Textures/Kit/";
        // ------------------------------------------------

        /// <summary>Points are metres along the wall to the viewer's right, up, and out towards the viewer.</summary>
        public class Piece { public Vector3[] Points, Normals; public Vector2[] UV; public int[] Triangles; }

        static readonly Dictionary<string, Dictionary<string, Piece>> models = new Dictionary<string, Dictionary<string, Piece>>();
        static readonly HashSet<string> imported = new HashSet<string>();

        public static Dictionary<string, Piece> Model(string name)
        {
            if (models.TryGetValue(name, out var pieces)) return pieces;
            string path = Models + "Kit" + name + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer) throw new FileNotFoundException("Run Tools/Blender/make_city_kit.py first", path);
            if (!importer.isReadable || importer.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                importer.globalScale = 1f;
                importer.useFileScale = true;
                importer.isReadable = true;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importNormals = ModelImporterNormals.Import;
                importer.importTangents = ModelImporterTangents.None;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importCameras = importer.importLights = false;
                importer.meshCompression = ModelImporterMeshCompression.Off;
                importer.SaveAndReimport();
            }
            pieces = new Dictionary<string, Piece>();
            foreach (MeshFilter filter in AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponentsInChildren<MeshFilter>())
            {
                Mesh mesh = filter.sharedMesh;
                Matrix4x4 place = filter.transform.localToWorldMatrix;
                // Unity sees the wall from behind its left shoulder: right for the viewer is -x.
                Vector3 Turn(Vector3 v) => new Vector3(-v.x, v.y, v.z);
                pieces[filter.name] = new Piece
                {
                    Points = mesh.vertices.Select(v => Turn(place.MultiplyPoint3x4(v))).ToArray(), Normals = mesh.normals.Select(n => Turn(place.MultiplyVector(n)).normalized).ToArray(),
                    UV = mesh.uv, Triangles = mesh.triangles
                };
            }
            if (name != "Roof")
            {
                Piece bay = pieces["Bay"], top = pieces["Cornice"];
                float left = bay.Points.Min(p => p.x), right = bay.Points.Max(p => p.x), high = bay.Points.Max(p => p.y), back = top.Points.Min(p => p.z), front = top.Points.Max(p => p.z);
                if (left < -.1f || Mathf.Abs(right - Bay) > .1f || Mathf.Abs(high - Floor) > .1f || back > -.2f || back < -.35f || front < .15f)
                    throw new System.Exception($"{path} came in the wrong way round: bay {left} to {right}, {high} high, cornice {back} to {front}");
            }
            return models[name] = pieces;
        }

        static Texture2D Picture(string name)
        {
            string path = Textures + name + ".png";
            if (imported.Add(name))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (!importer) throw new FileNotFoundException("Run Tools/Blender/make_city_kit.py first", path);
                TextureImporterType type = name.EndsWith("_N") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool colour = !name.EndsWith("_N") && !name.EndsWith("_M");
                if (importer.textureType != type || importer.sRGBTexture != colour || importer.anisoLevel != 8 || importer.wrapModeV != TextureWrapMode.Clamp)
                {
                    importer.textureType = type;
                    importer.sRGBTexture = colour;
                    importer.anisoLevel = 8;
                    importer.maxTextureSize = 2048;
                    importer.mipmapEnabled = true;
                    importer.wrapModeU = TextureWrapMode.Repeat;
                    importer.wrapModeV = TextureWrapMode.Clamp;
                    importer.filterMode = FilterMode.Trilinear;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material Make(string name, string set, string tint, bool lit)
        {
            Material m = Palette.Load(name, "Universal Render Pipeline/Lit");
            ColorUtility.TryParseHtmlString(tint, out Color colour);
            m.SetColor("_BaseColor", colour);
            m.SetTexture("_BaseMap", Picture(set));
            m.SetTexture("_BumpMap", Picture(set + "_N"));
            m.EnableKeyword("_NORMALMAP");
            // Metal in red, creases in green, shine in alpha.
            Texture2D mask = Picture(set + "_M");
            m.SetTexture("_MetallicGlossMap", mask);
            m.EnableKeyword("_METALLICSPECGLOSSMAP");
            m.SetTexture("_OcclusionMap", mask);
            m.SetFloat("_OcclusionStrength", .8f);
            m.EnableKeyword("_OCCLUSIONMAP");
            m.SetFloat("_Smoothness", 1f);
            if (lit)
            {
                m.SetTexture("_EmissionMap", Picture(set + "_E"));
                m.SetColor("_EmissionColor", Color.white * .02f);
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static readonly Dictionary<int, Material> walls = new Dictionary<int, Material>();
        public static Material Wall(int style, int shade)
        {
            int key = style * Shades + shade;
            if (!walls.TryGetValue(key, out Material m) || !m) walls[key] = m = Make("Kit" + Styles[style] + (shade == 0 ? "" : shade.ToString()), Styles[style], Tints[style][shade], true);
            return m;
        }
        public static Material Signs => Make("KitSigns", "Signs", "#FFFFFF", false);

        /// <summary>Everything with windows, which LightBuilder lights up at night.</summary>
        public static IEnumerable<Material> Lit()
        {
            for (int style = 0; style < Styles.Length; style++) for (int shade = 0; shade < Shades; shade++) yield return Wall(style, shade);
        }
    }
}
