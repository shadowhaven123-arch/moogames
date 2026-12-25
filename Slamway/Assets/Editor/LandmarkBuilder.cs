using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway.EditorTools
{
    /// <summary>
    /// The big things you steer by: puts up each of the map's landmarks, and the cable-stayed pylon over the flyover.
    /// Run it after the streets and before the buildings, so nothing is built through the pylon's feet.
    /// </summary>
    public class LandmarkBuilder
    {
        // ------------------------------------------------ settings
        const string Models = "Assets/Art/Models/Landmarks/";
        /// <summary>Metres away at which the simpler and the simplest versions take over, at the usual lens.</summary>
        const float SimplerAt = 340f, SimplestAt = 900f, HalfLens = 31f;
        const float PylonAt = 1088f, CableFrom = 14f, CableGap = 9.2f, MastFrom = 57f, MastGap = 3.2f;
        const int Cables = 9;
        // ------------------------------------------------
        readonly World w;
        readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        Transform holder;

        public LandmarkBuilder(World world) { w = world; }

        // ------------------------------------------------ materials
        /// <summary>One sheet for windows, metal, copper, concrete and every light. The only one that glows.</summary>
        public static Material Trim => Shaded(Surfaces.Make("LandmarkTrim", "LandmarkTrim", 0f, "#FFFFFF", 1f, 1f, true, Color.white), "LandmarkTrim", false);
        static Material Brick => Shaded(Surfaces.Make("LandmarkBrick", "LandmarkBrick", 0f, "#FFFFFF", 1f, 1f, true), "LandmarkBrick", true);
        static Material Stone => Shaded(Surfaces.Make("LandmarkStone", "LandmarkStone", 0f, "#FFFFFF", 1f, 1f, true), "LandmarkStone", true);

        static Material Shaded(Material m, string set, bool grime)
        {
            m.SetTexture("_OcclusionMap", Surfaces.Texture(set + "_M"));
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_OCCLUSIONMAP");
            if (grime)
            {
                // Soot and rain streaks at 48 m to a repeat, so 8 m of brick never looks like 8 m of brick.
                m.SetTexture("_DetailAlbedoMap", Surfaces.Texture("LandmarkGrime_M"));
                m.SetTextureScale("_DetailAlbedoMap", Vector2.one * (8f / 48f));
                m.SetFloat("_DetailAlbedoMapScale", 1f);
                m.EnableKeyword("_DETAIL_MULX2");
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------ models
        GameObject Model(string name)
        {
            if (models.TryGetValue(name, out GameObject model)) return model;
            string path = Models + name + ".fbx";
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (!importer) throw new FileNotFoundException("Run Tools/Blender/make_landmarks.py first", path);
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var pair in new[] { ("LandmarkTrim", Trim), ("LandmarkBrick", Brick), ("LandmarkStone", Stone) })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Item1), pair.Item2);
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = importer.importLights = false;
            importer.isReadable = false;
            importer.SaveAndReimport();
            return models[name] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        GameObject Put(string name, Vector3 at, Quaternion turn)
        {
            var made = (GameObject)PrefabUtility.InstantiatePrefab(Model(name), holder);
            made.name = name;
            made.transform.SetPositionAndRotation(at, turn);
            var levels = new LOD[3];
            float bias = Mathf.Max(.1f, QualitySettings.lodBias), size = 0f;
            var steps = new Renderer[3];
            foreach (MeshRenderer r in made.GetComponentsInChildren<MeshRenderer>())
            {
                int level = r.name[r.name.Length - 1] - '0';
                if (!r.name.Contains("_LOD") || level < 0 || level > 2) throw new System.Exception(name + " has an unexpected part called " + r.name);
                CarModelImporter.Check(r.transform);
                steps[level] = r;
                r.shadowCastingMode = level < 2 ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (level == 0) size = Mathf.Max(r.bounds.size.x, Mathf.Max(r.bounds.size.y, r.bounds.size.z));
            }
            float Share(float metres) => bias * size / (2f * metres * Mathf.Tan(HalfLens * Mathf.Deg2Rad));
            float near = Mathf.Min(.94f, Share(SimplerAt)), far = Mathf.Min(near * .7f, Share(SimplestAt));
            for (int i = 0; i < 3; i++)
            {
                if (!steps[i]) throw new System.Exception(name + " has no LOD" + i);
                levels[i] = new LOD(i == 0 ? near : i == 1 ? far : 0f, new Renderer[] { steps[i] });
            }
            // Unity makes a group of its own from the part names.
            if (!made.TryGetComponent(out LODGroup group)) group = made.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.None;
            group.SetLODs(levels);
            group.RecalculateBounds();
            foreach (Transform t in made.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
            return made;
        }

        void Solid(Transform on, Vector3 centre, Vector3 size)
        {
            var solid = new GameObject("Solid") { layer = PlayerCarBuilder.WallLayer };
            solid.transform.SetParent(on, false);
            var box = solid.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
        }

        // ------------------------------------------------ where they go
        public void Build()
        {
            if (w.Map.Landmarks.Length == 0) return;
            holder = new GameObject("Landmarks").transform;
            holder.SetParent(w.Root, false);
            foreach (MapDefinition.Landmark l in w.Map.Landmarks)
            {
                var at = new Vector3(l.X, 0f, l.Z);
                at.y = w.LandAt(at) - .2f;
                GameObject made = Put(l.Model, at, Quaternion.Euler(0f, l.Turn, 0f));
                // The only one with a road beside it: the turbine hall's front, along the detour.
                if (l.Model == "PowerStation") Solid(made.transform, new Vector3(0f, 12f, 27f), new Vector3(103f, 24f, 28.6f));
            }
            Pylon();
        }

        void Pylon()
        {
            int i = w.Index(PylonAt);
            i += 4 - i % 9;                 // midway between two of the flyover's own piers
            if (!w.Raised(i)) return;
            Vector3 foot = w.Point(i);
            foot.y = w.Road.Land[w.Wrap(i)] - .2f;
            GameObject made = Put("FlyoverPylon", foot, Quaternion.LookRotation(w.Forward(i)));
            foreach (int side in new[] { -1, 1 })
            {
                Solid(made.transform, new Vector3(side * 13.7f, 9f, 0f), new Vector3(4.2f, 18f, 5.4f));
                for (float x = 11f; x <= 19f; x += 1.4f) for (float z = -5f; z <= 5f; z += 1.4f) w.MarkSpot(made.transform.TransformPoint(new Vector3(side * x, 0f, z)), World.Building);
            }
            // Cables fan out from the mast to the edges of the deck, on the outside of the railings.
            Material cable = Surfaces.DarkSteel, anchor = Surfaces.Steel;
            foreach (int way in new[] { -1, 1 })
                for (int k = 0; k < Cables; k++)
                {
                    int there = w.Wrap(i + way * Mathf.RoundToInt((CableFrom + CableGap * k) / w.Step));
                    if (!w.Raised(there)) continue;
                    foreach (int side in new[] { -1, 1 })
                    {
                        Vector3 low = w.Beside(there, side * (w.EdgeAt(there) + .95f)), high = made.transform.TransformPoint(new Vector3(side * 1.1f, MastFrom + MastGap * k, way * 2.2f));
                        w.Batch.Tube(cable, low, high, .09f, .09f, 5);
                        w.Small.Tube(anchor, low + Vector3.down * .9f, Vector3.Lerp(low, high, 1.6f / (high - low).magnitude), .2f, .16f, 6);
                    }
                }
        }
    }
}
