using System.Collections.Generic;
using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Slamway.EditorTools
{
    /// <summary>Slamway > Build All Maps. Makes every scene and prefab from code.</summary>
    public static class DrivingSceneBuilder
    {
        // ------------------------------------------------ settings
        const float LaneWidth = 3.75f, Spacing = 3f, StartDistance = 40f;
        /// <summary>Files in Assets/Audio.</summary>
        static readonly string[] RaceSongs = { "GuardrailKiss", "HubcapHalo", "BlackoutOverpass", "PassengerSideSummer" };
        public const string MenuSong = "NeonIdle";
        const float MusicVolume = .5f;
        // ------------------------------------------------

        public static string ScenePath(MapDefinition map) => "Assets/Scenes/" + map.Scene + ".unity";

        /// <summary>Rebuilds every map and the menu. From the command line, -maps Meridian,Saltwind does just those.</summary>
        [MenuItem("Slamway/Build All Maps")]
        public static void Build()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-maps");
            string[] only = at >= 0 ? args[at + 1].Split(',') : null;
            ProjectSetup();
            PlayerCarBuilder.Forget();
            TrafficBuilder.Forget();
            foreach (string folder in new[] { "Assets/Scenes", "Assets/Art/Generated" }) Directory.CreateDirectory(folder);
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(MenuBuilder.ScenePath, true) };
            foreach (MapDefinition map in MapDefinition.All())
            {
                if (only == null || System.Array.Exists(only, n => map.Scene.StartsWith(n))) BuildMap(map);
                scenes.Add(new EditorBuildSettingsScene(ScenePath(map), true));
            }
            MenuBuilder.Build(MapDefinition.All());
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        static void BuildMap(MapDefinition map)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RoadLayout road = RoadLayout.Build(map, Spacing);
            var holder = new GameObject("Track");
            var path = holder.AddComponent<TrackPath>();
            path.SetData(road.Points, road.Rights, road.Length, World.HalfWidth);
            path.Widths = World.Widths(map, road);
            var pillars = new List<float>();
            foreach (MapDefinition.Row row in map.Pillars) for (int i = 0; i < row.Count; i++) pillars.Add(row.Start + i * row.Spacing);
            path.Pillars = pillars.ToArray();
            var branches = new BranchLayout[map.Branches.Length];
            for (int i = 0; i < branches.Length; i++) branches[i] = new BranchLayout(map.Branches[i], road, path.Widths);
            path.Branches = System.Array.ConvertAll(branches, b => b.ForPath());

            string meshPath = "Assets/Art/Generated/" + map.Scene + ".asset";
            AssetDatabase.DeleteAsset(meshPath);
            var store = ScriptableObject.CreateInstance<MeshStore>();
            AssetDatabase.CreateAsset(store, meshPath);
            long triangles = 0;
            var w = new World(map, road, path, holder.transform, branches) { Store = m => { triangles += m.GetIndexCount(0) / 3; AssetDatabase.AddObjectToAsset(m, store); } };
            w.BuildGround();
            var streets = new StreetBuilder(w);
            streets.Build();
            streets.StartLine(RaceBuilder.StartLine);
            var ways = new BranchBuilder(w);
            ways.Build();
            new LandmarkBuilder(w).Build();
            var buildings = new BuildingBuilder(w);
            buildings.Build();
            var props = new PropBuilder(w);
            props.Build();
            Debug.Log($"[Slamway] {map.Scene}: {props.Made} street props");
            var breakables = new BreakableBuilder(w);
            breakables.Build();
            new PlantBuilder(w).Build();
            if (map.Kit) new GrimeBuilder(w).Build();
            w.Batch.Finish("City", holder.transform, w.Store);
            w.Small.Finish("Detail", holder.transform, w.Store, true, LiveReflections.HiddenLayer);
            void Invisible(MeshBatch batch, string name, int layer)
            {
                foreach (GameObject go in batch.Finish(name, holder.transform, w.Store, false, layer, true))
                {
                    Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
                    Object.DestroyImmediate(go.GetComponent<MeshFilter>());
                }
            }
            Invisible(w.Solid, "RoadCollider", PlayerCarBuilder.RoadLayer);
            Invisible(w.Walls, "WallCollider", PlayerCarBuilder.WallLayer);

            GameObject prefab = PlayerCarBuilder.Build();
            var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            path.Sample(StartDistance, LaneWidth * 1.5f, out Vector3 position, out Quaternion rotation);
            car.transform.SetPositionAndRotation(position + Vector3.up * 0.05f, rotation);
            Wiring.Set(car.GetComponent<TrackRespawner>(), "track", path);

            TrafficBuilder.Build(path, car);
            BuildCamera(car);
            BuildHud(car.GetComponent<CarController>(), map.Title);
            BuildMusic(RaceSongs);
            BuildBoostBlur(car.GetComponent<BoostEffects>());
            RaceBuilder.Build(path, car, StartDistance);
            breakables.Connect();
            StackBuilder.Build(w, car);
            LightBuilder.Build(w, car.transform);

            EditorSceneManager.SaveScene(scene, ScenePath(map));
            AssetDatabase.SaveAssets();
            Debug.Log($"[Slamway] Built {map.Title}: lap {road.Length:F0} m, {buildings.Made} buildings, {w.Streets.Count} side streets, {w.Lamps.Count} lamps, {triangles / 1000}k triangles, {clock.Elapsed.TotalSeconds:F0} s");
        }

        static void ProjectSetup()
        {
            Wiring.Layer(PlayerCarBuilder.RoadLayer, "Road");
            Wiring.Layer(PlayerCarBuilder.WallLayer, "Wall");
            Wiring.Layer(PlayerCarBuilder.CarLayer, "Car");
            Wiring.Layer(PlayerCarBuilder.DebrisLayer, "Debris");
            // Loose parts bounce on the road and walls, but never get in a car's way.
            for (int layer = 0; layer < 32; layer++)
                Physics.IgnoreLayerCollision(PlayerCarBuilder.DebrisLayer, layer, layer != PlayerCarBuilder.RoadLayer && layer != PlayerCarBuilder.WallLayer);
            var time = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TimeManager.asset")[0]);
            SerializedProperty step = time.FindProperty("Fixed Timestep");
            if (step.propertyType == SerializedPropertyType.Float) step.floatValue = .01f;
            else
            {
                SerializedProperty count = step.FindPropertyRelative("m_Count"), rate = step.FindPropertyRelative("m_Rate");
                count.longValue = (long)System.Math.Round(.01 * rate.FindPropertyRelative("m_Numerator").longValue / rate.FindPropertyRelative("m_Denominator").longValue);
            }
            time.FindProperty("Maximum Allowed Timestep").floatValue = .1f;
            time.ApplyModifiedPropertiesWithoutUndo();
            Time.fixedDeltaTime = 0.01f;
            Time.maximumDeltaTime = 0.1f;
            var audio = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset")[0]);
            audio.FindProperty("m_RealVoiceCount").intValue = 64; // layered hits plus everyone's engine
            audio.ApplyModifiedPropertiesWithoutUndo();
            PlayerSettings.productName = "Slamway";
            PlayerSettings.companyName = "Slamway";
            PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            LightBuilder.SetUpPipeline();
        }

        static void BuildCamera(GameObject car)
        {
            var main = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = main.AddComponent<Camera>();
            camera.nearClipPlane = .2f;
            camera.farClipPlane = 3600f;
            main.AddComponent<AudioListener>();
            UniversalAdditionalCameraData data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            var brain = main.AddComponent<CinemachineBrain>();
            brain.UpdateMethod = CinemachineBrain.UpdateMethods.LateUpdate;
            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);

            var chase = new GameObject("ChaseCamera");
            var view = chase.AddComponent<CinemachineCamera>();
            LensSettings lens = LensSettings.Default;
            lens.NearClipPlane = .2f;
            lens.FarClipPlane = 3600f;
            view.Lens = lens;
            view.Priority = 10;
            var rig = chase.AddComponent<ChaseCamera>();
            Wiring.Set(rig, "tuning", Wiring.TuningAsset<CameraTuning>("Assets/Tuning/ChaseCameraTuning.asset"));
            Wiring.Set(rig, "car", car.GetComponent<CarController>());
            Wiring.Set(rig, "respawner", car.GetComponent<TrackRespawner>());
            Wiring.Set(rig, "streaks", WindStreaks(chase.transform));
            Wiring.Set(rig, "looker", car.GetComponent<PlayerCarInput>());
            Wiring.Set(rig, "walls", (LayerMask)(1 << 7));
        }

        // Thin lines that rush past the edges of the screen, never across the middle.
        static ParticleSystem WindStreaks(Transform camera)
        {
            var holder = new GameObject("WindStreaks");
            holder.transform.SetParent(camera, false);
            holder.transform.localPosition = new Vector3(0f, 0f, 34f);
            holder.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var system = holder.AddComponent<ParticleSystem>();
            holder.layer = LiveReflections.HiddenLayer;
            ParticleSystem.MainModule main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = .42f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(75f, 95f);
            main.startSize = new ParticleSystem.MinMaxCurve(.05f, .11f);
            main.startColor = new Color(.75f, .8f, .9f, .13f);
            main.maxParticles = 120;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.ConeVolume;
            shape.angle = 0f;
            shape.length = .1f;
            shape.radius = 8f;
            shape.radiusThickness = .45f;
            var look = holder.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.lengthScale = 1f;
            look.velocityScale = .05f;
            look.sharedMaterial = FxArt.Blend("WindStreak", Color.white, "FxGlow");
            return system;
        }

        static void BuildBoostBlur(BoostEffects effects)
        {
            const string path = "Assets/Settings/BoostPost.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            var blur = profile.Add<MotionBlur>();
            blur.name = "MotionBlur";
            blur.mode.Override(MotionBlurMode.CameraAndObjects);
            blur.quality.Override(MotionBlurQuality.Medium);
            blur.intensity.Override(.45f);
            blur.clamp.Override(.05f);
            AssetDatabase.AddObjectToAsset(blur, profile);
            var aberration = profile.Add<ChromaticAberration>();
            aberration.name = "ChromaticAberration";
            aberration.intensity.Override(.35f);
            AssetDatabase.AddObjectToAsset(aberration, profile);
            var volume = new GameObject("BoostPostProcessing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 5f;
            volume.weight = 0f;
            volume.sharedProfile = profile;
            Wiring.Set(effects, "blur", volume);
        }

        public static void BuildMusic(params string[] names)
        {
            var songs = new AudioClip[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string path = "Assets/Audio/" + names[i] + ".wav";
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) throw new FileNotFoundException("Render the songs in Tools/Music first", path);
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                if (settings.loadType != AudioClipLoadType.Streaming || settings.compressionFormat != AudioCompressionFormat.Vorbis)
                {
                    settings.loadType = AudioClipLoadType.Streaming;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = .7f;
                    importer.defaultSampleSettings = settings;
                    importer.SaveAndReimport();
                }
                songs[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }

            var source = new GameObject("Music").AddComponent<AudioSource>();
            source.clip = songs[0];
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            var player = source.gameObject.AddComponent<MusicPlayer>();
            Wiring.Set(player, "songs", songs);
            Wiring.Set(player, "loudest", MusicVolume);
            BuildSongPopup(player, names.Length == 1 ? 430f : 40f);
        }

        /// <summary>On a canvas of its own, so it also shows over the race opening and the pause screen.</summary>
        static void BuildSongPopup(MusicPlayer player, float height)
        {
            var root = new GameObject("SongPopup");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;
            Image panel = UiArt.Picture("SongBack", root.transform, "Panel", Vector2.zero, new Vector2(40, height), new Vector2(600, 122));
            Text song = Label("Song", panel.transform, "", 38, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, .5f), new Vector2(62, 22), new Vector2(860, 50));
            Text artist = Label("Artist", panel.transform, "", 28, new Color(1f, .82f, .12f), TextAnchor.MiddleLeft, new Vector2(0f, .5f), new Vector2(56, -24), new Vector2(860, 40));
            var popup = root.AddComponent<SongPopup>();
            Wiring.Set(popup, "music", player);
            Wiring.Set(popup, "panel", panel.rectTransform);
            Wiring.Set(popup, "look", panel.gameObject.AddComponent<CanvasGroup>());
            Wiring.Set(popup, "song", song);
            Wiring.Set(popup, "artist", artist);
            GameObject help = GameObject.Find("Help");
            if (help && help.TryGetComponent(out CanvasGroup controls)) Wiring.Set(popup, "controls", controls);
        }

        public static Text Label(string name, Transform parent, string text, int size, Color colour, TextAnchor align,
            Vector2 anchor, Vector2 position, Vector2 box)
        {
            var label = new GameObject(name, typeof(RectTransform)).AddComponent<Text>();
            label.transform.SetParent(parent, false);
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.text = text;
            label.fontSize = size;
            label.fontStyle = FontStyle.BoldAndItalic;
            label.color = colour;
            label.alignment = align;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            var outline = label.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(.07f, .07f, .15f, .9f);
            outline.effectDistance = new Vector2(3f, -3f);
            RectTransform rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = box;
            return label;
        }

        static void BuildHud(CarController car, string title)
        {
            var root = new GameObject("HUD");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            var lowRight = new Vector2(1, 0);
            UiArt.Picture("SpeedDial", root.transform, "SpeedDial", lowRight, new Vector2(-40, 32), new Vector2(280, 280));
            Image arc = UiArt.Picture("SpeedArc", root.transform, "SpeedArc", lowRight, new Vector2(-40, 32), new Vector2(280, 280));
            arc.type = Image.Type.Filled;
            arc.fillMethod = Image.FillMethod.Radial360;
            arc.fillOrigin = (int)Image.Origin360.Bottom;
            arc.fillClockwise = true;
            arc.fillAmount = 0f;
            Wiring.Set(arc.gameObject.AddComponent<SpeedArc>(), "car", car);
            Text speed = Label("Speed", root.transform, "0", 92, Color.white, TextAnchor.MiddleCenter,
                lowRight, new Vector2(-40, 118), new Vector2(280, 120));
            Label("Unit", root.transform, "MPH", 32, new Color(1f, .82f, .12f), TextAnchor.MiddleCenter,
                lowRight, new Vector2(-40, 84), new Vector2(280, 44));
            TextBacking driftBack = UiArt.Backing("DriftBack", root.transform, "Strip", 80, 1f, 110f, 0f, false);
            Text driftText = Label("Drift", root.transform, "", 64, new Color(1f, .82f, .12f), TextAnchor.MiddleCenter,
                new Vector2(.5f, .71f), Vector2.zero, new Vector2(900, 100));
            Wiring.Set(driftBack, "target", driftText);

            TextBacking wrongBack = UiArt.Backing("OncomingBack", root.transform, "Strip", 80, 1f, 90f, 0f, false);
            Text wrongText = Label("Oncoming", root.transform, "", 54, Color.white, TextAnchor.MiddleCenter,
                new Vector2(.5f, .8f), Vector2.zero, new Vector2(900, 90));
            Wiring.Set(wrongBack, "target", wrongText);
            var wrongWay = root.AddComponent<OncomingPopup>();
            Wiring.Set(wrongWay, "boost", car.GetComponent<BoostSystem>());
            Wiring.Set(wrongWay, "text", wrongText);

            TextBacking missBack = UiArt.Backing("NearMissBack", root.transform, "Burst", 140, 1.08f, 100f, 300f, true);
            Text missText = Label("NearMiss", root.transform, "", 72, Color.white, TextAnchor.MiddleCenter,
                new Vector2(.5f, .92f), Vector2.zero, new Vector2(1200, 130));
            Wiring.Set(missBack, "target", missText);
            var popup = root.AddComponent<NearMissPopup>();
            Wiring.Set(popup, "detector", car.GetComponent<NearMissDetector>());
            Wiring.Set(popup, "text", missText);

            var helpHolder = new GameObject("Help", typeof(RectTransform));
            helpHolder.transform.SetParent(root.transform, false);
            var helpRect = (RectTransform)helpHolder.transform;
            helpRect.anchorMin = Vector2.zero;
            helpRect.anchorMax = Vector2.one;
            helpRect.offsetMin = helpRect.offsetMax = Vector2.zero;
            var group = helpHolder.AddComponent<CanvasGroup>();
            UiArt.Picture("HelpBack", helpHolder.transform, "Panel", Vector2.zero, new Vector2(40, 36), new Vector2(600, 430));
            Label("HelpText", helpHolder.transform, "SHOVE RIVALS INTO THINGS", 32, new Color(1f, .82f, .12f), TextAnchor.MiddleLeft, Vector2.zero, new Vector2(104, 404), new Vector2(520, 48));
            string[] helpKeys = { "KeyCap:WASD PadStick PadTrigger:RT", "KeyCap:SPACE PadTrigger:LT", "KeyCap:SHIFT PadButton:A", "KeyCap:IJKL PadStick PadDpad", "KeyCap:N PadPill:LB", "KeyCap:R PadButton:Y", "KeyCap:ESC PadPill:START" };
            string[] helpWords = { "DRIVE", "TAP IN A TURN TO DRIFT", "HOLD TO BOOST", "HOLD TO LOOK AROUND", "SKIP SONG", "RESET", "PAUSE" };
            for (int i = 0; i < helpKeys.Length; i++)
                UiArt.Hint(helpHolder.transform, Vector2.zero, new Vector2(96 - i * 7, 378 - i * 50), helpKeys[i], helpWords[i], 28, 6, 40, 12);

            Image Panel(string name, Transform parent, Color colour, Vector2 min, Vector2 max, float inset)
            {
                var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(parent, false);
                image.color = colour;
                image.raycastTarget = false;
                image.rectTransform.anchorMin = min;
                image.rectTransform.anchorMax = max;
                image.rectTransform.offsetMin = Vector2.one * inset;
                image.rectTransform.offsetMax = Vector2.one * -inset;
                return image;
            }
            Image frame = UiArt.Picture("BoostFrame", root.transform, "BoostFrame", lowRight, new Vector2(-40, 336), new Vector2(360, 44));
            Image track = Panel("BoostInside", frame.transform, new Color(1f, 1f, 1f, .13f), Vector2.zero, Vector2.one, 8f);
            UiArt.Dress(track, "BoostTrack");
            Image fill = Panel("BoostFill", track.transform, Color.white, Vector2.zero, Vector2.one, 0f);
            UiArt.Dress(fill, "BoostFill");
            fill.rectTransform.offsetMin = new Vector2(0f, -12f);   // room for the glow, above and below only
            fill.rectTransform.offsetMax = new Vector2(0f, 12f);
            Image boostBack = UiArt.Picture("BoostLabelBack", frame.transform, "Strip", Vector2.one, new Vector2(0, 6), new Vector2(300, 50));
            boostBack.rectTransform.pivot = lowRight;
            Text boostLabel = Label("BoostLabel", frame.transform, "BOOST", 34, Color.white, TextAnchor.MiddleRight,
                new Vector2(1, 1), new Vector2(-26, 6), new Vector2(250, 50));
            boostLabel.rectTransform.pivot = lowRight;
            var bar = root.AddComponent<BoostBar>();
            Wiring.Set(bar, "boost", car.GetComponent<BoostSystem>());
            Wiring.Set(bar, "frame", frame.rectTransform);
            Wiring.Set(bar, "fill", fill.rectTransform);
            Wiring.Set(bar, "fillImage", fill);
            Wiring.Set(bar, "label", boostLabel);

            Image veil = Panel("Pause", root.transform, new Color(.02f, .02f, .04f, .9f), Vector2.zero, Vector2.one, 0f);
            var left = new Vector2(0f, .5f);
            Label("PauseTitle", veil.transform, "PAUSED", 150, new Color(1f, .82f, .12f), TextAnchor.MiddleLeft, left, new Vector2(110, 300), new Vector2(900, 170));
            UiArt.Picture("PauseLine", veil.transform, null, left, new Vector2(114, 208), new Vector2(640, 8), new Color(1f, .82f, .12f));
            Label("PauseMap", veil.transform, title, 54, Color.white, TextAnchor.MiddleLeft, left, new Vector2(114, 160), new Vector2(900, 70));
            UiArt.Picture("PauseBack", veil.transform, "Panel", left, new Vector2(90, -80), new Vector2(720, 330));
            string[] pauseKeys = { "KeyCap:ESC PadPill:START", "KeyCap:R PadButton:Y", "KeyCap:O PadButton:X", "KeyCap:ENTER PadButton:A" };
            string[] pauseWords = { "CARRY ON", "RACE AGAIN", "OPTIONS", "CHANGE MAP" };
            for (int i = 0; i < pauseKeys.Length; i++)
                UiArt.Hint(veil.transform, left, new Vector2(170 - i * 7, 32 - i * 74), pauseKeys[i], pauseWords[i], 44, 8, 52, 22);
            var pause = root.AddComponent<PauseMenu>();
            Wiring.Set(pause, "panel", veil.gameObject);
            Wiring.Set(pause, "playerInput", car.GetComponent<PlayerCarInput>());
            Wiring.Set(pause, "options", OptionsBuilder.Build(root, new Vector2(1f, .5f), new Vector2(-100, -54)));

            var hud = root.AddComponent<DrivingHud>();
            Wiring.Set(hud, "car", car);
            Wiring.Set(hud, "speedText", speed);
            Wiring.Set(hud, "driftText", driftText);
            Wiring.Set(hud, "help", group);
        }
    }
}
