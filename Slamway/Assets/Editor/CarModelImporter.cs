using System.IO;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Turns a car FBX from Tools/Blender into a ready-to-use model prefab, and checks it on the way.</summary>
    public static class CarModelImporter
    {
        static readonly string[] BodyParts = { "Body", "Hood", "DoorL", "DoorR", "BumperF", "BumperR" };
        static readonly string[] Slots = { "paint", "glass", "lens", "taillens", "tail", "lamp", "indicator", "chrome", "rim", "disc", "caliper", "rubber", "black", "trim", "plate", "metal", "carbon", "stripe", "white", "yellow", "red" };
        static readonly string[] WheelParts = { "WheelFL", "WheelFR", "WheelRL", "WheelRR" };

        /// <summary>Import settings shared by every car model.</summary>
        public static void Configure(string path)
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer) throw new System.Exception("Missing " + path + ". Run the script in Tools/Blender first.");
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            string model = Path.GetFileNameWithoutExtension(path);
            foreach (string slot in Slots) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), Surfaces.Car(slot, model));
            importer.importNormals = ModelImporterNormals.Import;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = importer.importLights = false;
            importer.isReadable = false;
            importer.generateMeshLods = true; // simpler versions for the distance, made by Unity
            importer.SaveAndReimport();
        }

        /// <summary>Every slot must have found its material, or part of the car would be plain grey.</summary>
        public static void Check(Transform part)
        {
            foreach (Material m in part.GetComponent<MeshRenderer>().sharedMaterials)
                if (!m || !AssetDatabase.GetAssetPath(m).StartsWith("Assets/Art/Materials/")) throw new System.Exception(part.name + " has a material slot with nothing assigned: " + (m ? m.name : "none"));
        }

        public static int Triangles(Transform part)
        {
            Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
            long total = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) total += mesh.GetIndexCount(i) / 3;
            return (int)total;
        }

        public static GameObject Import(string name)
        {
            string path = "Assets/Art/Models/" + name + ".fbx";
            Configure(path);
            GameObject source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var root = new GameObject(name + "Model");
            var model = root.AddComponent<CarModel>();
            model.leaningBody = new GameObject("LeaningBody").transform;
            model.leaningBody.SetParent(root.transform, false);

            Transform Take(string part, Transform parent)
            {
                Transform t = source.transform.Find(part);
                if (!t) throw new System.Exception(name + " has no part called " + part);
                if ((t.lossyScale - Vector3.one).magnitude > .001f) throw new System.Exception(part + " scale is " + t.lossyScale);
                if (Quaternion.Angle(t.rotation, Quaternion.identity) > .1f) throw new System.Exception(part + " is rotated " + t.eulerAngles);
                t.SetParent(parent, true);
                Check(t);
                return t;
            }

            foreach (string part in BodyParts) Take(part, model.leaningBody);
            for (int i = 0; i < 4; i++) model.wheels[i] = Take(WheelParts[i], root.transform);
            Object.DestroyImmediate(source);

            Vector3 fl = model.wheels[0].position, front = model.leaningBody.Find("BumperF").position;
            if (front.z < 1f || fl.z < 1f || fl.x > 0f) throw new System.Exception(name + " does not face +Z. Front left wheel is at " + fl);

            var bounds = new Bounds();
            int triangles = 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>())
            {
                bounds.Encapsulate(r.bounds);
                triangles += Triangles(r.transform);
            }
            Debug.Log($"[Slamway] {name}: scale 1, faces +Z, {triangles} triangles, size {bounds.size}, front left wheel {fl}");

            Directory.CreateDirectory("Assets/Prefabs/Models");
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Models/" + name + "Model.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
