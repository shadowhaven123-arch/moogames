using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Benches, bins, hydrants, bus shelters and the rest, on the pavements and down the side streets.</summary>
    public class PropBuilder
    {
        // ------------------------------------------------ settings
        const float Gap = 15f, ShelterGap = 210f, HideBelow = .018f;
        const string Models = "Assets/Art/Models/Props/";
        /// <summary>Pavement props and how often each is picked.</summary>
        static readonly (string Name, float Often)[] Pavement =
        {
            ("LitterBin", 3f), ("Bench", 2.4f), ("FireHydrant", 2f), ("ParkingMeter", 2.5f), ("NewspaperBox", 1.4f),
            ("UtilityCabinet", 1.2f), ("VendingMachine", .9f), ("BikeRack", 1f), ("CafeSet", 1.6f)
        };
        // ------------------------------------------------
        readonly World w;
        readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
        Transform holder;
        public int Made { get; private set; }

        public PropBuilder(World world) { w = world; }

        GameObject Model(string name)
        {
            if (models.TryGetValue(name, out GameObject model)) return model;
            string path = Models + name + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer) throw new FileNotFoundException("Run Tools/Blender/make_street_props.py first", path);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (string slot in new[] { "glass", "lamp", "chrome", "black", "trim", "metal", "plate", "white", "yellow", "red", "rubber", "carbon" })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), Surfaces.Prop(slot, name));
            importer.importNormals = ModelImporterNormals.Import;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = importer.importLights = false;
            importer.generateMeshLods = true;
            importer.SaveAndReimport();
            return models[name] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        void Put(string name, Vector3 at, Quaternion turn)
        {
            var prop = (GameObject)PrefabUtility.InstantiatePrefab(Model(name), holder);
            prop.transform.SetPositionAndRotation(at, turn);
            var renderers = prop.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers) CarModelImporter.Check(r.transform);
            // Not worth drawing once they are a few pixels tall.
            var far = prop.AddComponent<LODGroup>();
            far.SetLODs(new[] { new LOD(HideBelow, renderers) });
            far.RecalculateBounds();
            foreach (Renderer r in renderers) r.gameObject.layer = LiveReflections.HiddenLayer;
            Made++;
        }

        public void Build()
        {
            holder = new GameObject("Props").transform;
            holder.SetParent(w.Root, false);
            if (w.Map.City) foreach (int side in new[] { -1, 1 }) AlongRoute(side);
            foreach (World.Street s in w.Streets) SideStreet(s);
        }

        void AlongRoute(int side)
        {
            float shelter = w.Range(40f, ShelterGap);
            for (float at = 4f; at < w.Road.Length - 6f; at += w.Range(Gap * .6f, Gap * 1.5f))
            {
                int i = w.Index(at);
                bool stop = at > shelter;
                // Lamp posts stand near the kerb too.
                string name = stop ? "BusShelter" : Pick();
                bool kerbside = name == "ParkingMeter" || name == "FireHydrant";
                if ((stop || kerbside || name == "CafeSet") && ((i - 4) % 10 + 12) % 10 < 5) i = w.Wrap(i + 5);
                if (w.UnderStack(w.Beside(i, side * w.WallAt(i, side)), 3f) || w.WalkAt(i, side) < 3f || w.Mouth(i, side, stop ? 5f : 2.5f) || w.Ledge(i, side, 8f)) continue;
                if (stop) shelter = at + ShelterGap * w.Range(.8f, 1.3f);
                Vector3 p = w.Beside(i, side * (w.WallAt(i, side) + (kerbside ? .55f : stop || name == "CafeSet" ? 1.95f : 2.5f)));
                p.y = w.Point(i).y + .02f;
                Vector3 toRoad = -w.FlatRight(i) * side;
                Put(name, p, Quaternion.LookRotation(toRoad) * Quaternion.Euler(0f, name == "CafeSet" ? w.Range(0f, 90f) : 0f, 0f));
                for (int k = stop ? -2 : -1; k <= (stop ? 2 : 1); k++) w.Busy.Add((w.Wrap(i + k), side));
            }
        }

        string Pick()
        {
            float total = 0f;
            foreach (var p in Pavement) total += p.Often;
            float roll = w.Range(0f, total);
            foreach (var p in Pavement) if ((roll -= p.Often) <= 0f) return p.Name;
            return Pavement[0].Name;
        }

        void SideStreet(World.Street s)
        {
            Vector3 right = Vector3.Cross(Vector3.up, s.Dir);
            void At(string name, float along, float across, float turn)
            {
                Vector3 p = s.Origin + s.Dir * along + right * across;
                p.y = w.LandAt(p) + .02f;
                Put(name, p, Quaternion.LookRotation(s.Dir) * Quaternion.Euler(0f, turn, 0f));
            }
            // Roadworks in front of the closed junction, where the route can't hit them.
            float line = s.Start + 5.5f;
            At("ConstructionBarrier", line, w.Range(-1.5f, 1.5f), 180f + w.Range(-14f, 14f));
            foreach (float across in new[] { -4.2f, 4.2f }) At("TrafficCone", line + w.Range(-.6f, .8f), across + w.Range(-.5f, .5f), w.Range(0f, 90f));
            if (s.Length > s.Start + 34f && w.Chance(.7f)) { float side = w.Chance(.5f) ? 1f : -1f; At("Dumpster", s.Start + w.Range(16f, 30f), side * (s.Half + 1.5f), side * -90f); }
        }
    }
}
