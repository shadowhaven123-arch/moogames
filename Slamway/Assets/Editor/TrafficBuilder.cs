using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Builds one prefab per traffic model, and the manager that drives them.</summary>
    public static class TrafficBuilder
    {
        struct Kind
        {
            public string Name; public string[] Paints; public float Mass, WheelRadius; public int Share;
            public Kind(string name, float mass, float wheelRadius, int share, params string[] paints)
            { Name = name; Mass = mass; WheelRadius = wheelRadius; Share = share; Paints = paints; }
        }

        // Share is how many times each colour goes into the draw, so sedans are the most common.
        static readonly Kind[] Kinds =
        {
            new Kind("Sedan", 1100f, .35f, 3, "blue", "teal", "white"),
            new Kind("Van", 1700f, .38f, 2, "yellow", "sky"),
            new Kind("Pickup", 1600f, .43f, 2, "red", "green"),
            new Kind("Truck", 5000f, .50f, 1, "purple", "lime"),
            new Kind("Bus", 7000f, .50f, 1, "pink"),
        };

        public static TrafficManager Build(TrackPath track, GameObject car)
        {
            Wiring.Layer(TrafficVehicle.CruisingLayer, "Traffic");
            Wiring.Layer(TrafficVehicle.WreckLayer, "Wreck");
            Directory.CreateDirectory("Assets/Prefabs/Traffic");
            var draw = new List<Object>();
            foreach (Kind kind in Kinds)
                foreach (string paint in kind.Paints)
                {
                    TrafficVehicle prefab = Made(kind, paint);
                    for (int i = 0; i < kind.Share; i++) draw.Add(prefab);
                }

            var manager = new GameObject("Traffic").AddComponent<TrafficManager>();
            Wiring.Set(manager, "tuning", Wiring.TuningAsset<TrafficTuning>("Assets/Tuning/TrafficTuning.asset"));
            Wiring.Set(manager, "track", track);
            Wiring.Set(manager, "player", car.GetComponent<CarController>());
            Wiring.Set(manager, "respawner", car.GetComponent<TrackRespawner>());
            Wiring.Set(manager, "prefabs", draw.ToArray());

            var detector = car.AddComponent<NearMissDetector>();
            Wiring.Set(detector, "traffic", manager);
            Wiring.Set(detector, "player", car.GetComponent<CarController>());
            var boost = car.GetComponent<BoostSystem>();
            Wiring.Set(boost, "nearMisses", detector);
            Wiring.Set(boost, "traffic", manager);
            return manager;
        }

        static readonly Dictionary<string, TrafficVehicle> made = new Dictionary<string, TrafficVehicle>();
        public static void Forget() => made.Clear();
        static TrafficVehicle Made(Kind kind, string paint)
        {
            string key = kind.Name + paint;
            if (!made.TryGetValue(key, out TrafficVehicle v) || !v) made[key] = v = Vehicle(kind, paint);
            return v;
        }

        static TrafficVehicle Vehicle(Kind kind, string paint)
        {
            string name = "Traffic" + kind.Name + "_" + paint;
            string path = "Assets/Art/Models/" + name + ".fbx";
            CarModelImporter.Configure(path);
            GameObject source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            var root = new GameObject(name) { layer = TrafficVehicle.CruisingLayer };
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);

            var wheels = new List<Object>();
            var bounds = new Bounds();
            int triangles = 0;
            var pieces = new List<Transform>();
            foreach (Transform t in source.transform) pieces.Add(t);
            foreach (Transform t in pieces)
            {
                if ((t.lossyScale - Vector3.one).magnitude > .001f || Quaternion.Angle(t.rotation, Quaternion.identity) > .1f)
                    throw new System.Exception(name + ": " + t.name + " has scale " + t.lossyScale + ", rotation " + t.eulerAngles);
                t.SetParent(model, true);
                var renderer = t.GetComponent<MeshRenderer>();
                CarModelImporter.Check(t);
                triangles += CarModelImporter.Triangles(t);
                if (t.name.StartsWith("Wheel")) wheels.Add(t);
                if (t.name == "Body" || t.name.StartsWith("Bumper")) bounds.Encapsulate(renderer.bounds);
            }
            Object.DestroyImmediate(source);
            if (wheels.Count != 4 || model.Find("WheelFL").position.z < 1f || model.Find("WheelFL").position.x > 0f)
                throw new System.Exception(name + " needs four wheels and must face +Z");

            var body = root.AddComponent<Rigidbody>();
            body.mass = kind.Mass;
            body.useGravity = false;
            body.linearDamping = .25f;
            body.angularDamping = .6f;
            body.maxAngularVelocity = 9f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.Continuous;
            // Mirrors stick out past the box, so clipping one is a near miss and not a crash.
            var box = root.AddComponent<BoxCollider>();
            float top = bounds.max.y - .05f, width = bounds.size.x - (kind.Name == "Truck" ? .1f : .32f);
            box.size = new Vector3(width, top - .04f, bounds.size.z - .1f);
            box.center = new Vector3(0f, (top + .04f) / 2f, bounds.center.z);
            box.sharedMaterial = WreckMaterial();

            var vehicle = root.AddComponent<TrafficVehicle>();
            Wiring.Set(vehicle, "wheels", wheels.ToArray());
            var serialized = new SerializedObject(vehicle);
            serialized.FindProperty("wheelRadius").floatValue = kind.WheelRadius;
            serialized.FindProperty("engineTone").floatValue = 1f + .09f * (System.Array.IndexOf(kind.Paints, paint) - (kind.Paints.Length - 1) / 2f);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Wiring.Set(vehicle, "engine", PlayerCarBuilder.Clip("Engine" + kind.Name));
            Debug.Log($"[Slamway] {name}: scale 1, faces +Z, {triangles} triangles, collider {box.size}");

            float nose = bounds.max.z, tail = bounds.min.z, half = bounds.size.x * .5f - .3f, eye = kind.Name == "Sedan" ? .66f : kind.Name == "Truck" || kind.Name == "Bus" ? .8f : .85f;
            CarLights.AddGroundShadow(root, bounds.size.x - .15f, bounds.size.z);
            CarLights.Add(root, null, new Vector3(half, eye, nose), new Vector3(half, eye + .1f, tail), 1, 110f, 34f);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/Traffic/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<TrafficVehicle>();
        }

        public static PhysicsMaterial WreckMaterial()
        {
            const string path = "Assets/Tuning/Wreck.physicMaterial";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material) return material;
            material = new PhysicsMaterial { dynamicFriction = .45f, staticFriction = .5f, bounciness = .15f };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
