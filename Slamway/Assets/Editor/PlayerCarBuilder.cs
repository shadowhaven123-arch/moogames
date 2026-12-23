using System.IO;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Builds the player and rival car prefabs: physics on the outside, a swappable model prefab inside.</summary>
    public static class PlayerCarBuilder
    {
        public const int RoadLayer = 6, WallLayer = 7, CarLayer = 8, DebrisLayer = 11;
        static readonly string[] LooseParts = { "Hood", "DoorL", "DoorR", "BumperF", "BumperR", "WheelFL", "WheelRR" };

        public static GameObject Build() => BuildCar("PlayerCar", true);

        static readonly System.Collections.Generic.Dictionary<string, GameObject> made = new System.Collections.Generic.Dictionary<string, GameObject>();
        public static void Forget() => made.Clear();

        /// <summary>Builds a prefab the first time it is asked for, then hands out the same one.</summary>
        public static GameObject BuildCar(string name, bool player)
        {
            if (!made.TryGetValue(name, out GameObject prefab) || !prefab) made[name] = prefab = MakeCar(name, player);
            return prefab;
        }

        static GameObject MakeCar(string name, bool player)
        {
            Directory.CreateDirectory("Assets/Prefabs");
            Directory.CreateDirectory("Assets/Tuning");
            CarTuning tuning = Wiring.TuningAsset<CarTuning>("Assets/Tuning/PlayerCarTuning.asset");

            var root = new GameObject(name) { layer = CarLayer };
            var body = root.AddComponent<Rigidbody>();
            body.mass = 1200f;
            body.linearDamping = 0f;
            body.angularDamping = 0.05f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.72f, 0f);
            box.size = new Vector3(1.95f, 0.84f, 4.4f);
            box.sharedMaterial = SlipperyMaterial();

            var suspension = root.AddComponent<RaycastSuspension>();
            var drift = root.AddComponent<DriftController>();
            var input = player ? root.AddComponent<PlayerCarInput>() : null;
            var car = root.AddComponent<CarController>();
            var glance = root.AddComponent<WallGlance>();
            var visuals = root.AddComponent<CarVisuals>();
            var effects = root.AddComponent<DriftEffects>();
            var respawner = root.AddComponent<TrackRespawner>();

            var model = (GameObject)PrefabUtility.InstantiatePrefab(CarModelImporter.Import(name), root.transform);

            var anchors = new Transform[4];
            string[] names = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? -.86f : .86f, z = i < 2 ? 1.38f : -1.38f;
                anchors[i] = new GameObject("Spring" + names[i]).transform;
                anchors[i].SetParent(root.transform, false);
                anchors[i].localPosition = new Vector3(x, .69f, z);
            }

            var smoke = new ParticleSystem[2]; var skids = new TrailRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                smoke[i] = Smoke(root.transform, i);
                skids[i] = Skid(root.transform, i);
            }

            var sparks = root.AddComponent<ImpactSparks>();
            Wiring.Set(sparks, "sparks", Sparks(root.transform));
            Wiring.Set(sparks, "ignore", (LayerMask)(1 << RoadLayer));

            var flames = new ParticleSystem[4];
            for (int i = 0; i < 4; i++)
                flames[i] = Flame(root.transform, new Vector3((i < 2 ? -1f : 1f) * (i % 2 == 0 ? .36f : .49f), .30f, -2.24f));
            var boostEffects = root.AddComponent<BoostEffects>();
            Wiring.Set(boostEffects, "car", car);
            Wiring.Set(boostEffects, "flames", flames);
            if (player)
            {
                var boost = root.AddComponent<BoostSystem>();
                Wiring.Set(boost, "tuning", Wiring.TuningAsset<BoostTuning>("Assets/Tuning/BoostTuning.asset"));
                AddSounds(root, car, boost);
            }

            // The crumpled twin sits inside, switched off, with a spare physics body for each loose part.
            var crash = Wiring.TuningAsset<CrashTuning>("Assets/Tuning/CrashTuning.asset");
            var wrecked = (GameObject)PrefabUtility.InstantiatePrefab(CarModelImporter.Import(name + "_Wreck"), root.transform);
            var loose = new Transform[LooseParts.Length];
            var shells = new Rigidbody[LooseParts.Length];
            PhysicsMaterial rough = TrafficBuilder.WreckMaterial();
            for (int i = 0; i < loose.Length; i++)
            {
                loose[i] = wrecked.transform.Find(LooseParts[i]);
                if (!loose[i]) loose[i] = wrecked.transform.Find("LeaningBody/" + LooseParts[i]);
                var shell = new GameObject("Loose" + LooseParts[i]) { layer = DebrisLayer };
                shell.transform.SetParent(root.transform, false);
                Bounds shape = loose[i].GetComponent<MeshFilter>().sharedMesh.bounds;
                var hull = shell.AddComponent<BoxCollider>();
                hull.center = shape.center;
                hull.size = Vector3.Max(shape.size * .9f, Vector3.one * .12f);
                hull.sharedMaterial = rough;
                shells[i] = shell.AddComponent<Rigidbody>();
                shells[i].mass = 25f;
                shells[i].angularDamping = .3f;
                shells[i].interpolation = RigidbodyInterpolation.Interpolate;
                shell.SetActive(false);
            }
            wrecked.SetActive(false);
            var wreck = root.AddComponent<CarWreck>();
            Wiring.Set(wreck, "tuning", crash);
            Wiring.Set(wreck, "cleanModel", model);
            Wiring.Set(wreck, "wreckedModel", wrecked);
            Wiring.Set(wreck, "parts", loose);
            Wiring.Set(wreck, "shells", shells);
            Wiring.Set(wreck, "glass", Glass(root.transform));

            CarLights.AddGroundShadow(root, 1.95f, 4.5f);
            CarLights.Add(root, car, new Vector3(.66f, .62f, 2.12f), new Vector3(.66f, .74f, -2.16f), player ? 2 : 1, player ? 620f : 300f, player ? 95f : 60f);

            LayerMask road = 1 << RoadLayer, wall = 1 << WallLayer;
            Wiring.Set(suspension, "anchors", anchors);
            Wiring.Set(suspension, "groundMask", road);
            if (player) Wiring.Set(input, "actions", AssetDatabase.LoadAssetAtPath<Object>("Assets/Input/Driving.inputactions"));
            Wiring.Set(car, "tuning", tuning);
            if (player) Wiring.Set(car, "input", input);
            Wiring.Set(glance, "wallMask", wall);
            Wiring.Set(visuals, "car", car);
            Wiring.Set(visuals, "model", model.GetComponent<CarModel>());
            Wiring.Set(effects, "car", car);
            Wiring.Set(effects, "smoke", smoke);
            if (player) Wiring.Set(effects, "smokePerMetre", 3.6f);
            Wiring.Set(effects, "skids", skids);
            if (player) Wiring.Set(respawner, "playerInput", input);
            Wiring.Set(respawner, "effects", effects);

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, "Assets/Prefabs/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        public static PhysicsMaterial SlipperyMaterial()
        {
            const string path = "Assets/Tuning/CarBody.physicMaterial";
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material) return material;
            material = new PhysicsMaterial
            {
                dynamicFriction = 0f, staticFriction = 0f, bounciness = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum
            };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>Dark smoke that pours from a wreck. Playing it also sets off the fireball and dust inside it.</summary>
        public static ParticleSystem WreckSmoke(Transform parent)
        {
            ParticleSystem system = Smoke(parent, 9);
            system.gameObject.name = "WreckSmoke";
            system.transform.localPosition = new Vector3(0f, 0.9f, 1.2f);
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.9f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.1f, 2f);
            main.gravityModifier = -0.25f;
            main.maxParticles = 150;
            main.playOnAwake = false;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 45f;
            // The wreck tumbles, so pour from a ball rather than from a strip behind a wheel.
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f;
            shape.position = shape.rotation = Vector3.zero;
            shape.scale = Vector3.one;
            shape.randomDirectionAmount = 0f;
            FxArt.Carry(system, 0.45f, 0.07f, 2.5f);
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                FxArt.Blend("WreckSmoke", new Color(0.13f, 0.13f, 0.145f, 0.7f), "FxTyreSmoke", 0.6f, 0.6f, 2.4f);
            Fireball(system.transform);
            CrashFlash(system.transform);
            CrashDust(system.transform);
            return system;
        }

        // The three below are children of WreckSmoke, so Racer's existing Play() and Stop() reach them too.

        static ParticleSystem Burst(Transform parent, string name, Vector3 position, int most, float life0, float life1, float size0, float size1)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = position;
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1);
            main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            main.maxParticles = most;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            var look = holder.GetComponent<ParticleSystemRenderer>();
            look.maxParticleSize = 0.7f;
            look.flip = new Vector3(0.5f, 0f, 0f);
            look.sortMode = ParticleSystemSortMode.Distance;
            return system;
        }

        static void Fireball(Transform parent)
        {
            ParticleSystem system = Burst(parent, "Fireball", Vector3.zero, 16, 0.7f, 1.15f, 2f, 3.4f);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3f);
            main.gravityModifier = -0.2f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 5), new ParticleSystem.Burst(0.09f, 3) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.radius = 0.6f;
            FxArt.Carry(system, 0.7f, 0.07f, 3f);
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, 0.7f), new Vector2(0.2f, 1.05f), new Vector2(1f, 1.5f)));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            fade.color = FxArt.Alpha(new Vector2(0f, 1f), new Vector2(0.55f, 0.9f), new Vector2(1f, 0f));
            FxArt.Flipbook(system, 8, 8, new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, 0f), new Vector2(1f, 0.9f)),
                FxArt.Line(new Vector2(0f, 0.04f), new Vector2(1f, 0.999f))));
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                FxArt.Blend("CrashFire", new Color(1.4f, 1.4f, 1.4f, 0.95f), "FxExplosion", 0.5f, 0.6f, 2.4f);
        }

        static void CrashFlash(Transform parent)
        {
            ParticleSystem system = Burst(parent, "CrashFlash", Vector3.zero, 2, 0.1f, 0.14f, 5f, 6f);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = 0f;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            FxArt.Carry(system, 1f, 0f, 1000f);
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            fade.color = FxArt.Alpha(new Vector2(0f, 1f), new Vector2(1f, 0f));
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial =
                Palette.Additive("CrashFlash", new Color(1.7f, 1.25f, 0.8f, 0.8f), FxArt.Texture("FxGlow"));
        }

        static void CrashDust(Transform parent)
        {
            ParticleSystem system = Burst(parent, "CrashDust", new Vector3(0f, -0.7f, 0f), 20, 0.8f, 1.6f, 1.4f, 2.6f);
            ParticleSystem.MainModule main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 5f);
            ParticleSystem.EmissionModule emission = system.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 12) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.radius = 0.9f;
            FxArt.Carry(system, 0.4f, 0.09f, 1f);
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, 0.6f), new Vector2(0.2f, 1.2f), new Vector2(1f, 2f)));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            fade.color = FxArt.Alpha(new Vector2(0f, 0f), new Vector2(0.05f, 0.8f), new Vector2(0.4f, 0.5f), new Vector2(1f, 0f));
            FxArt.Flipbook(system, 4, 4, new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, 0f), new Vector2(1f, 0.85f)),
                FxArt.Line(new Vector2(0f, 0.2f), new Vector2(1f, 0.999f))));
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = FxArt.WreckDust();
        }

        // The chase camera reaches a puff within about a fifth of a second at full speed. So puffs swell at once,
        // keep some of the car's speed, and overlap from the very start.
        static ParticleSystem Smoke(Transform parent, int index)
        {
            var holder = new GameObject("Smoke" + index);
            holder.transform.SetParent(parent, false);
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(1f, 1.7f);
            // Only a slight tilt: the light is painted in from above.
            main.startRotation = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
            main.startColor = Color.white;
            main.gravityModifier = -0.07f;
            main.maxParticles = 480;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            // A low strip behind the wheel, as long as the road covered in a frame at full speed. Without it every
            // frame's puffs share one spot and read as separate dots.
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.position = new Vector3(0f, 0f, -0.45f);
            shape.rotation = new Vector3(-90f, 0f, 0f); // boxes emit along z, this points it up
            shape.scale = new Vector3(0.28f, 1.2f, 0.1f);
            shape.randomDirectionAmount = 0.5f;
            FxArt.Carry(system, 0.65f, 0.09f, 1.5f);
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, 0.55f), new Vector2(0.06f, 1.1f), new Vector2(0.25f, 1.75f), new Vector2(1f, 2.6f)));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            fade.color = FxArt.Alpha(new Vector2(0f, 0f), new Vector2(0.025f, 0.8f), new Vector2(0.15f, 0.7f), new Vector2(0.5f, 0.35f), new Vector2(1f, 0f));
            ParticleSystem.RotationOverLifetimeModule turn = system.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            // Each puff picks its own pace between these two, so neighbours never show the same frame.
            FxArt.Flipbook(system, 8, 8, new ParticleSystem.MinMaxCurve(1f,
                FxArt.Line(new Vector2(0f, 0f), new Vector2(0.25f, 0.28f), new Vector2(1f, 0.85f)),
                FxArt.Line(new Vector2(0f, 0.16f), new Vector2(0.25f, 0.48f), new Vector2(1f, 0.999f))));
            var look = holder.GetComponent<ParticleSystemRenderer>();
            look.flip = new Vector3(0.5f, 0f, 0f);
            look.maxParticleSize = 0.7f;
            look.sortMode = ParticleSystemSortMode.Distance;
            look.sharedMaterial = FxArt.TyreSmoke();
            return system;
        }

        static void AddSounds(GameObject root, CarController car, BoostSystem boost)
        {
            var sounds = root.AddComponent<CarAudio>();
            Wiring.Set(sounds, "car", car);
            Wiring.Set(sounds, "boost", boost);
            AudioSource Source(string field, string clip)
            {
                var holder = new GameObject("Sound " + (field ?? clip));
                holder.transform.SetParent(root.transform, false);
                var source = holder.AddComponent<AudioSource>();
                source.spatialBlend = 0f;
                source.dopplerLevel = 0f;
                source.loop = clip != null;
                source.playOnAwake = clip != null;
                source.volume = clip != null ? 0f : 1f;
                if (clip != null) source.clip = Clip(clip);
                source.outputAudioMixerGroup = MixerBuilder.Group("Effects");
                source.priority = 60;
                if (field != null) Wiring.Set(sounds, field, source);
                return source;
            }
            Wiring.Set(sounds, "pulling", new[] { Source(null, "EngineOnLow"), Source(null, "EngineOnMid"), Source(null, "EngineOnHigh") });
            Wiring.Set(sounds, "coasting", new[] { Source(null, "EngineOffLow"), Source(null, "EngineOffMid"), Source(null, "EngineOffHigh") });
            Source("turbo", "TurboLoop");
            Source("wind", "WindLoop");
            Source("boostLoop", "BoostLoop");
            Source("oneShots", null);
            Wiring.Set(sounds, "boostStart", Clip("BoostStart"));
            Wiring.Set(sounds, "blowOff", Clip("BlowOff"));
            Wiring.Set(sounds, "shift", Clip("Shift"));
            Wiring.Set(sounds, "pops", new[] { Clip("Pop1"), Clip("Pop2"), Clip("Pop3"), Clip("Pop4"), Clip("Pop5") });
        }

        public static AudioClip Clip(string name)
        {
            string path = "Assets/Audio/" + name + ".wav";
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!clip) throw new FileNotFoundException("Run Tools/Audio/make_real_sounds.py first", path);
            // Uncompressed, so loops join exactly.
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            settings.loadType = AudioClipLoadType.DecompressOnLoad;
            settings.compressionFormat = AudioCompressionFormat.PCM;
            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        static ParticleSystem Flame(Transform parent, Vector3 position)
        {
            var holder = new GameObject("Flame");
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = position;
            holder.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.06f, 0.13f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.42f);
            main.maxParticles = 60;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 4f;
            shape.radius = 0.03f;
            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.45f));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(0.45f, 0.75f, 1f), 0f), new GradientColorKey(new Color(0.35f, 0.5f, 1f), 0.35f), new GradientColorKey(new Color(1f, 0.45f, 0.1f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var look = holder.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.lengthScale = 2f;
            look.velocityScale = 0.03f;
            FxArt.Flipbook(system, 4, 4, FxArt.AnyFrame);
            look.sharedMaterial = Palette.Additive("BoostFlame", new Color(2.2f, 2.2f, 2.2f, 1f), FxArt.Texture("FxBoostFlame"));
            return system;
        }

        static ParticleSystem Sparks(Transform parent)
        {
            var holder = new GameObject("Sparks");
            holder.transform.SetParent(parent, false);
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.12f));
            main.gravityModifier = 1.6f;
            main.maxParticles = 900;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(1f, 0.45f, 0.15f), 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            ParticleSystem.CollisionModule bounce = system.collision;
            bounce.enabled = true;
            bounce.type = ParticleSystemCollisionType.World;
            bounce.collidesWith = 1 << RoadLayer;
            bounce.quality = ParticleSystemCollisionQuality.Medium;
            bounce.bounce = 0.45f;
            bounce.dampen = 0.2f;
            var look = holder.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.lengthScale = 4.5f;
            look.velocityScale = 0.009f;
            look.cameraVelocityScale = 0f;
            look.sharedMaterial = Palette.Additive("Sparks", new Color(3f, 2f, 1.1f, 1f), FxArt.Texture("FxSpark"));
            return system;
        }

        static ParticleSystem Glass(Transform parent)
        {
            var holder = new GameObject("Glass");
            holder.transform.SetParent(parent, false);
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.21f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.75f, 0.95f, 1f, 0.95f), new Color(1f, 1f, 1f, 0.8f));
            main.gravityModifier = 1.5f;
            main.maxParticles = 300;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = false;
            ParticleSystem.RotationOverLifetimeModule turn = system.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-12f, 12f);
            ParticleSystem.CollisionModule bounce = system.collision;
            bounce.enabled = true;
            bounce.type = ParticleSystemCollisionType.World;
            bounce.collidesWith = 1 << RoadLayer;
            bounce.quality = ParticleSystemCollisionQuality.Medium;
            bounce.bounce = 0.3f;
            bounce.dampen = 0.35f;
            FxArt.Flipbook(system, 2, 2, FxArt.AnyFrame);
            holder.GetComponent<ParticleSystemRenderer>().sharedMaterial = FxArt.Blend("GlassShard", new Color(0.95f, 1f, 1f, 1f), "FxGlassShard");
            return system;
        }

        static TrailRenderer Skid(Transform parent, int index)
        {
            var holder = new GameObject("Skid" + index);
            holder.transform.SetParent(parent, false);
            holder.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // lies flat on the road
            var trail = holder.AddComponent<TrailRenderer>();
            trail.alignment = LineAlignment.TransformZ;
            trail.time = 6f;
            trail.startColor = Color.white;
            trail.endColor = new Color(1f, 1f, 1f, 0f);
            trail.widthMultiplier = 0.26f;
            trail.minVertexDistance = 0.6f;
            trail.emitting = false;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.sharedMaterial = Palette.Transparent("SkidMark", new Color(0.04f, 0.04f, 0.05f, 0.6f), null);
            return trail;
        }
    }
}
