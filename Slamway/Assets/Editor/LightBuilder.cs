using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Slamway.EditorTools
{
    /// <summary>Sun, sky, reflections, lamps and the picture grade.</summary>
    public static class LightBuilder
    {
        // ------------------------------------------------ settings
        const float ShadowDistance = 210f;
        const int ReflectionSize = 256;
        // ------------------------------------------------

        /// <summary>Quality settings shared by every map.</summary>
        public static void SetUpPipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            pipeline.shadowDistance = ShadowDistance;
            pipeline.shadowCascadeCount = 4;
            pipeline.msaaSampleCount = 4;
            pipeline.supportsCameraOpaqueTexture = true; // screen-space reflections read it
            var p = new SerializedObject(pipeline);
            void Set(string name, int value) { SerializedProperty f = p.FindProperty(name); if (f != null) f.intValue = value; else Debug.LogWarning("[Slamway] no pipeline setting " + name); }
            Set("m_MainLightShadowmapResolution", 4096);
            Set("m_AdditionalLightShadowsSupported", 1);
            Set("m_AdditionalLightsShadowmapResolution", 4096); // room for eight lamps and two headlights
            Set("m_SoftShadowsSupported", 1);
            Set("m_ReflectionProbeBlending", 1);
            p.FindProperty("m_Cascade4Split").vector3Value = new Vector3(.06f, .17f, .42f);
            p.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);

            const string path = "Assets/Settings/PC_Renderer.asset";
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
            ScreenSpaceReflectionRendererFeature mirror = null;
            foreach (ScriptableRendererFeature f in renderer.rendererFeatures)
            {
                if (f is ScreenSpaceReflectionRendererFeature found) mirror = found;
                if (f && f.name == "ScreenSpaceAmbientOcclusion")
                {
                    var s = new SerializedObject(f);
                    s.FindProperty("m_Settings.Intensity").floatValue = 1.1f;
                    s.FindProperty("m_Settings.Radius").floatValue = .55f;
                    s.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            if (!mirror)
            {
                mirror = ScriptableObject.CreateInstance<ScreenSpaceReflectionRendererFeature>();
                mirror.name = "ScreenSpaceReflection";
                AssetDatabase.AddObjectToAsset(mirror, renderer);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(mirror, out string _, out long id);
                var r = new SerializedObject(renderer);
                SerializedProperty list = r.FindProperty("m_RendererFeatures"), map = r.FindProperty("m_RendererFeatureMap");
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = mirror;
                map.arraySize++;
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
                r.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(renderer);
            AssetDatabase.SaveAssets();
        }

        static VolumeProfile Grade(bool gritty)
        {
            const string path = "Assets/Settings/RealisticPost.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile) { Corners(profile); return gritty ? Gritty(profile) : profile; } // hand tuning is kept; delete the file to get these defaults back
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
            T Effect<T>() where T : VolumeComponent
            {
                T effect = profile.Add<T>();
                effect.name = typeof(T).Name;
                AssetDatabase.AddObjectToAsset(effect, profile);
                return effect;
            }
            Effect<Tonemapping>().mode.Override(TonemappingMode.ACES);
            var bloom = Effect<Bloom>();
            bloom.threshold.Override(1f);
            bloom.intensity.Override(.28f);
            bloom.scatter.Override(.68f);
            var colour = Effect<ColorAdjustments>();
            colour.saturation.Override(2f);
            colour.contrast.Override(6f);
            colour.postExposure.Override(0f);
            var edge = Effect<Vignette>();
            edge.intensity.Override(.2f);
            edge.smoothness.Override(.5f);
            var mirror = Effect<ScreenSpaceReflectionVolumeSettings>();
            mirror.mode.Override(ScreenSpaceReflectionVolumeSettings.ReflectionMode.OpaquesOnly);
            mirror.minimumSmoothness.Override(.42f);
            mirror.smoothnessFadeStart.Override(.55f);
            mirror.maxRayLength.Override(70f);
            mirror.maxRaySteps.Override(72);
            mirror.reflectSky.Override(false);
            mirror.normalFade.Override(0f);
            Corners(profile);
            EditorUtility.SetDirty(profile);
            return gritty ? Gritty(profile) : profile;
        }

        /// <summary>A copy of the shared grade with harder contrast and less colour.</summary>
        static VolumeProfile Gritty(VolumeProfile shared)
        {
            const string path = "Assets/Settings/GrittyPost.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile) return profile;
            AssetDatabase.SaveAssets();
            AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(shared), path);
            profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile.TryGet(out ColorAdjustments colour)) { colour.contrast.Override(11f); colour.saturation.Override(-12f); }
            if (profile.TryGet(out Vignette edge)) edge.intensity.Override(.23f);
            if (profile.TryGet(out Bloom bloom)) bloom.intensity.Override(.22f);
            var tint = profile.Add<SplitToning>();
            tint.name = "SplitToning";
            tint.shadows.Override(new Color(.44f, .5f, .53f));
            tint.highlights.Override(new Color(.55f, .5f, .43f));
            tint.balance.Override(-10f);
            AssetDatabase.AddObjectToAsset(tint, profile);
            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>Soft dark contact shadows. URP reads these from here, not from the renderer.</summary>
        static void Corners(VolumeProfile profile)
        {
            if (!profile.TryGet(out ScreenSpaceAmbientOcclusionVolumeOverride corners))
            {
                corners = profile.Add<ScreenSpaceAmbientOcclusionVolumeOverride>();
                corners.name = "ScreenSpaceAmbientOcclusion";
                AssetDatabase.AddObjectToAsset(corners, profile);
            }
            corners.quality = ScreenSpaceAmbientOcclusionQuality.Custom;
            corners.intensity = .8f;
            corners.radius = .55f;
            corners.downsample = true;
            var s = new SerializedObject(corners);
            foreach (string field in new[] { "m_Quality", "m_Intensity", "m_Radius", "m_Downsample" }) s.FindProperty(field + ".m_OverrideState").boolValue = true;
            s.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);
        }

        public static TimeOfDay Build(World w, Transform car)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.shadowBias = .05f;
            sun.shadowNormalBias = .4f;

            Material sky = Palette.Load("Sky_" + w.Map.Scene, "Slamway/Sky");
            sky.SetTexture("_Noise", Surfaces.Texture("SkyNoise"));

            var volume = new GameObject("PostProcessing").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Grade(w.Map.Kit);

            var mirror = new GameObject("LiveReflections").AddComponent<ReflectionProbe>();
            mirror.mode = ReflectionProbeMode.Realtime;
            mirror.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            mirror.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            mirror.resolution = ReflectionSize;
            mirror.hdr = true;
            mirror.size = Vector3.one * 9000f;
            mirror.nearClipPlane = .5f;
            mirror.farClipPlane = 400f;
            mirror.shadowDistance = 0f;
            mirror.cullingMask = ~(1 << LiveReflections.HiddenLayer | 1 << PlayerCarBuilder.CarLayer | 1 << PlayerCarBuilder.DebrisLayer | 1 << TrafficVehicle.CruisingLayer | 1 << TrafficVehicle.WreckLayer);
            Wiring.Set(mirror.gameObject.AddComponent<LiveReflections>(), "target", car);

            var street = new GameObject("StreetLamps").AddComponent<StreetLamps>();
            street.SetLamps(w.Lamps.ToArray(), w.LampColours.ToArray());
            var spans = new List<Vector2>();
            for (int i = 0; i < w.Count; i++)
            {
                if (!w.Tunnel(i) || w.Tunnel(i - 1)) continue;
                int end = i;
                while (w.Tunnel(end + 1)) end++;
                spans.Add(new Vector2(w.At(i), w.At(end)));
            }
            if (w.TunnelLamps.Count > 0)
            {
                var tunnel = new GameObject("TunnelLamps").AddComponent<StreetLamps>();
                var tint = new Color[w.TunnelLamps.Count];
                for (int i = 0; i < tint.Length; i++) tint[i] = new Color(1f, .86f, .68f);
                tunnel.SetLamps(w.TunnelLamps.ToArray(), tint);
                Wiring.Set(tunnel, "lights", 32);
                Wiring.Set(tunnel, "power", 26f);
                Wiring.Set(tunnel, "range", 18f);
                Wiring.Set(tunnel, "point", true);
            }

            var time = new GameObject("TimeOfDay").AddComponent<TimeOfDay>();
            Wiring.Set(time, "sun", sun);
            Wiring.Set(time, "sky", sky);
            Wiring.Set(time, "road", Surfaces.Road);
            Wiring.Set(time, "roadPlain", Surfaces.RoadPlain);
            Wiring.Set(time, "dryPlain", Surfaces.Texture("RoadPlain"));
            Wiring.Set(time, "wetPlain", Surfaces.Texture("RoadPlainWet"));
            Wiring.Set(time, "street", Surfaces.Street);
            if (w.Map.Sea) Wiring.Set(time, "water", Surfaces.Water());
            Wiring.Set(time, "dryRoad", Surfaces.Texture("Road"));
            Wiring.Set(time, "dryRoadBumps", Surfaces.Texture("Road_N"));
            Wiring.Set(time, "wetRoad", Surfaces.Texture("RoadWet"));
            Wiring.Set(time, "wetRoadBumps", Surfaces.Texture("RoadWet_N"));
            Wiring.Set(time, "grade", volume);
            Wiring.Set(time, "track", w.Path);
            Wiring.Set(time, "nightOnly", new Object[] { street.gameObject });

            var glows = new List<(Material, Color, Color)>();
            void Glow(Material m, float day, float night, Color? tint = null) => glows.Add((m, (tint ?? Color.white) * day, (tint ?? Color.white) * night));
            for (int i = 0; i < 4; i++) Glow(Surfaces.Facade(i), .02f, 2.1f);
            if (w.Map.Kit) foreach (Material m in KitAssets.Lit()) Glow(m, .02f, 2.1f);
            for (int i = 0; i < 5; i++) Glow(Surfaces.Pastel(i), .02f, 2.1f);
            if (w.Map.Landmarks.Length > 0) Glow(LandmarkBuilder.Trim, .02f, 2.1f);
            Glow(Surfaces.Shops, .55f, 2.6f);
            Glow(Surfaces.Signs, .5f, 2.4f);
            Glow(Surfaces.PropScreen, .1f, .55f);
            Glow(Surfaces.TurnArrow, .8f, 3.2f, new Color(1f, .5f, .005f));
            Glow(Surfaces.TurnArrowEdge, .3f, .9f, new Color(1f, .4f, .01f));
            Glow(Surfaces.Finish, .3f, .95f, new Color(1f, .55f, .01f));
            Glow(Surfaces.FinishEdge, .1f, .5f, new Color(1f, .4f, .01f));
            Glow(Surfaces.Lamp, .05f, 13f, new Color(1f, .78f, .52f));
            Glow(Surfaces.Car("lamp", ""), 1.1f, 9f, new Color(.93f, .97f, 1f));
            Glow(Surfaces.Car("tail", ""), .5f, 3.2f, new Color(1f, .04f, .02f));
            Glow(FxArt.TyreSmoke(), 1f, 0f, FxArt.SmokeDay);
            Glow(FxArt.WreckDust(), 1f, 0f, FxArt.DustDay);

            var s = new SerializedObject(time);
            SerializedProperty list = s.FindProperty("glows");
            list.arraySize = glows.Count;
            for (int i = 0; i < glows.Count; i++)
            {
                SerializedProperty item = list.GetArrayElementAtIndex(i);
                item.FindPropertyRelative("material").objectReferenceValue = glows[i].Item1;
                item.FindPropertyRelative("day").colorValue = glows[i].Item2;
                item.FindPropertyRelative("night").colorValue = glows[i].Item3;
            }
            SerializedProperty covers = s.FindProperty("tunnels");
            covers.arraySize = spans.Count;
            for (int i = 0; i < spans.Count; i++) covers.GetArrayElementAtIndex(i).vector2Value = spans[i];
            s.FindProperty("day").boxedValue = w.Map.Day;
            s.FindProperty("night").boxedValue = w.Map.Night;
            s.ApplyModifiedPropertiesWithoutUndo();
            time.Apply(false);
            return time;
        }
    }
}
