using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway.EditorTools
{
    /// <summary>Realistic materials, made from the textures in Tools/Textures.</summary>
    public static class Surfaces
    {
        const string Folder = "Assets/Art/Textures/Surfaces/";
        // ------------------------------------------------ settings
        /// <summary>Paint per car model: colour, how metallic, and the smoothness of the base coat under the lacquer.</summary>
        static readonly Dictionary<string, (string Hex, float Metal, float Smooth)> Paints = new Dictionary<string, (string, float, float)>
        {
            ["PlayerCar"] = ("#F0720F", .78f, .8f), ["RivalMuscle_purple"] = ("#2C1245", .75f, .8f), ["RivalMuscle_black"] = ("#0B0B0D", .3f, .8f),
            ["RivalWedge_teal"] = ("#0C4F55", .75f, .8f), ["RivalWedge_pink"] = ("#8E0F45", .7f, .8f), ["RivalRally_lime"] = ("#6F9410", .35f, .8f),
            ["TrafficSedan_blue"] = ("#1B2E4B", .6f, .7f), ["TrafficSedan_teal"] = ("#5C6664", .75f, .7f), ["TrafficSedan_white"] = ("#C9C9C4", .05f, .7f),
            ["TrafficVan_yellow"] = ("#C08A12", 0f, .7f), ["TrafficVan_sky"] = ("#C8CCCF", 0f, .7f),
            ["TrafficPickup_red"] = ("#5E0F0F", .3f, .7f), ["TrafficPickup_green"] = ("#26382B", .5f, .7f),
            ["TrafficTruck_purple"] = ("#33506E", .1f, .7f), ["TrafficTruck_lime"] = ("#7A1F1B", .1f, .7f), ["TrafficBus_pink"] = ("#B8402A", 0f, .7f)
        };
        const float ClearCoatSmoothness = .96f;
        // ------------------------------------------------

        static readonly HashSet<string> imported = new HashSet<string>();

        public static Texture2D Texture(string name, bool cutout = false)
        {
            string path = Folder + name + ".png";
            if (imported.Add(name))
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (!importer) throw new FileNotFoundException("Run the scripts in Tools/Textures first", path);
                bool bumps = name.EndsWith("_N");
                TextureImporterType type = bumps ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool colour = !bumps && !name.EndsWith("_M") && name != "AsphaltDetail" && name != "SkyNoise";
                if (importer.textureType != type || importer.sRGBTexture != colour || importer.anisoLevel != 8 || importer.maxTextureSize != 4096 || importer.mipMapsPreserveCoverage != cutout)
                {
                    importer.textureType = type;
                    importer.sRGBTexture = colour;
                    importer.anisoLevel = 8;
                    importer.maxTextureSize = 4096;
                    importer.mipmapEnabled = true;
                    importer.wrapMode = TextureWrapMode.Repeat;
                    importer.filterMode = FilterMode.Trilinear;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.mipMapsPreserveCoverage = cutout;
                    importer.alphaTestReferenceValue = .45f;
                    importer.alphaIsTransparency = cutout;
                    importer.SaveAndReimport();
                }
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// A material from a named texture set. Mesh UVs are in metres and metres is the size of one repeat, so
        /// anything can use any surface at the right scale.
        /// </summary>
        public static Material Make(string name, string set, float metres, string tint = "#FFFFFF", float smoothness = 1f, float bump = 1f, bool mask = false, Color glow = default)
        {
            Material m = Palette.Load(name, "Universal Render Pipeline/Lit");
            ColorUtility.TryParseHtmlString(tint, out Color colour);
            m.SetColor("_BaseColor", colour);
            m.SetTexture("_BaseMap", Texture(set));
            m.SetTextureScale("_BaseMap", metres > 0f ? Vector2.one / metres : Vector2.one);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", 0f);
            if (File.Exists(Folder + set + "_N.png"))
            {
                m.SetTexture("_BumpMap", Texture(set + "_N"));
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            if (mask)
            {
                m.SetTexture("_MetallicGlossMap", Texture(set + "_M"));
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
            }
            else
            {
                m.SetFloat("_SmoothnessTextureChannel", 1f);
                m.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            }
            if (glow != default)
            {
                string picture = File.Exists(Folder + set + "_E.png") ? set + "_E" : set;
                m.SetTexture("_EmissionMap", Texture(picture));
                Glow(m, glow);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Glow(Material m, Color glow)
        {
            m.SetColor("_EmissionColor", glow);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;
        }

        public static Material Plain(string name, string hex, float metallic, float smoothness, Color glow = default)
        {
            Material m = Palette.Load(name, "Universal Render Pipeline/Lit");
            ColorUtility.TryParseHtmlString(hex, out Color colour);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            if (glow != default) Glow(m, glow);
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Cutout(string name, string set, string tint)
        {
            Material m = Palette.Load(name, "Universal Render Pipeline/Lit");
            ColorUtility.TryParseHtmlString(tint, out Color colour);
            m.SetColor("_BaseColor", colour);
            m.SetTexture("_BaseMap", Texture(set, true));
            m.SetFloat("_Smoothness", .08f);
            // Leaves seen edge-on would pick up a pale shine.
            foreach (string shine in new[] { "EnvironmentReflections", "SpecularHighlights", "ScreenSpaceReflections" })
            {
                m.SetFloat("_" + shine, 0f);
                m.EnableKeyword("_" + shine.ToUpperInvariant() + "_OFF");
            }
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", .45f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.SetFloat("_AlphaToMask", 1f);
            m.doubleSidedGI = true;
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Glass(string name, Color colour, float smoothness, Color glow = default)
        {
            Material m = Palette.Load(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_BlendModePreserveSpecular", 1f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (glow != default) Glow(m, glow);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------ cars
        static Material Paint(string model)
        {
            string key = model.Replace("_Wreck", "");
            var look = Paints[key];
            Material m = Palette.Load("Paint_" + key, "Universal Render Pipeline/Complex Lit");
            ColorUtility.TryParseHtmlString(look.Hex, out Color colour);
            m.SetColor("_BaseColor", colour);
            m.SetFloat("_Metallic", look.Metal);
            m.SetFloat("_Smoothness", look.Smooth);
            m.SetFloat("_ClearCoat", 1f);
            m.SetFloat("_ClearCoatMask", 1f);
            m.SetFloat("_ClearCoatSmoothness", ClearCoatSmoothness);
            m.EnableKeyword("_CLEARCOAT");
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>The material for one named slot of a car model.</summary>
        public static Material Car(string slot, string model)
        {
            Material m = Slot(slot, model);
            // Cars use the live reflection probe. Screen-space reflections speckle on small curved panels.
            m.SetFloat("_ScreenSpaceReflections", 0f);
            m.EnableKeyword("_SCREENSPACEREFLECTIONS_OFF");
            return m;
        }

        /// <summary>Street furniture: the car materials, apart from a few that need their own.</summary>
        public static Material Prop(string slot, string model)
        {
            if (slot == "glass") return Glass("Prop_glass", new Color(.30f, .36f, .37f, .22f), .95f);
            if (slot == "lamp") return PropScreen;
            if (slot == "red" && (model == "TrafficCone" || model == "ConstructionBarrier")) return Plain("Prop_orange", "#D2430A", 0f, .45f);
            if (slot == "red" && model == "Dumpster") return Plain("Prop_green", "#1D4534", .1f, .42f);
            return Car(slot, model);
        }
        public static Material Finish => Plain("FinishSign", "#FFB400", 0f, .6f, Color.white);
        public static Material FinishEdge => Plain("FinishEdge", "#B86A00", 0f, .5f, Color.white);
        public static Material PropScreen => Plain("Prop_screen", "#9AA0A6", 0f, .7f, Color.white);

        static Material Slot(string slot, string model)
        {
            switch (slot)
            {
                case "paint": return Paint(model);
                case "glass": return Glass("Car_glass", new Color(.012f, .016f, .018f, .80f), .97f);
                case "lens": return Glass("Car_lens", new Color(.7f, .75f, .8f, .16f), .97f);
                case "taillens": return Glass("Car_taillens", new Color(.35f, .01f, .01f, .55f), .95f);
                case "tail": return Plain("Car_tail", "#3A0505", 0f, .8f, new Color(1.2f, .04f, .02f));
                case "lamp": return Plain("Car_lamp", "#D8DCE0", .2f, .9f, new Color(1.2f, 1.25f, 1.3f));
                case "indicator": return Plain("Car_indicator", "#A24A08", 0f, .85f);
                case "chrome": return Plain("Car_chrome", "#C9CCD0", 1f, .92f);
                case "rim": return Plain("Car_rim", "#83878C", 1f, .74f);
                case "disc": return Plain("Car_disc", "#6E6E70", 1f, .62f);
                case "caliper": return Plain("Car_caliper", "#9C1410", .1f, .7f);
                case "rubber": return Plain("Car_rubber", "#121212", 0f, .24f);
                case "black": return Plain("Car_black", "#070708", 0f, .45f);
                case "trim": return Plain("Car_trim", "#17181A", 0f, .38f);
                case "plate": return Plain("Car_plate", "#C9C7B8", 0f, .5f);
                case "metal": return Plain("Car_metal", "#77797C", 1f, .55f);
                case "carbon": return Plain("Car_carbon", "#0D0E10", .2f, .82f);
                case "stripe": return Plain("Car_stripe", "#D9D7CF", .1f, .82f);
                case "white": return Plain("Car_white", "#CFCFCA", 0f, .55f);
                case "yellow": return Plain("Car_yellow", "#B98A10", 0f, .5f);
                case "red": return Plain("Car_red", "#7E1210", 0f, .5f);
            }
            throw new System.Exception(model + " has an unknown material slot " + slot);
        }

        // ------------------------------------------------ the world
        public static Material Road => Detail(Make("Road", "Road", 0f, "#FFFFFF", 1f, .45f), 5f);
        /// <summary>The same road without lane markings.</summary>
        public static Material RoadPlain
        {
            get
            {
                Material m = Detail(Make("RoadPlain", "RoadPlain", 0f, "#FFFFFF", 1f, .45f), 5f);
                m.SetTexture("_BumpMap", Texture("Road_N"));
                m.EnableKeyword("_NORMALMAP");
                return m;
            }
        }
        public static Material Street => Make("Street", "Street", 12f);
        public static Material Yard => Make("YardFloor", "Concrete", 5f, "#7F7A72", .7f);
        public static Material Corrugated => Make("Corrugated", "Metal", 2.4f, "#5F6A66", .55f);
        public static Material Paving => Make("Paving", "Paving", 4f);
        public static Material Concrete => Make("ConcreteReal", "Concrete", 4f);
        public static Material DarkConcrete => Make("ConcreteDark", "Concrete", 6f, "#8B8780");
        public static Material Roof => Make("RoofFelt", "Concrete", 7f, "#55534F", .6f);
        public static Material Steel => Make("Steel", "Metal", 2f, "#7C8388", .8f);
        public static Material DarkSteel => Make("DarkSteel", "Metal", 2f, "#2C3134", .8f);
        public static Material Rock => Make("RockReal", "Rock", 14f);
        public static Material Grass => Make("GrassReal", "Grass", 6f);
        public static Material Sand => Make("SandReal", "Sand", 6f);
        public static Material Dirt => Make("DirtReal", "Dirt", 6f);
        public static Material Bark => Make("BarkReal", "Bark", 2f);
        public static Material Shops => Make("Shops", "Shops", 0f, "#FFFFFF", 1f, 1f, true, Color.white);
        public static Material Signs => Sign("Signs", "Signs", Color.white);
        public static Material TurnArrow => Plain("TurnArrow", "#FFB400", 0f, .5f, Color.white);
        public static Material TurnArrowEdge => Plain("TurnArrowEdge", "#B86A00", 0f, .5f, Color.white);
        public static Material Lamp => Plain("StreetLampGlow", "#E8E2D4", 0f, .6f, Color.white);
        public static Material TunnelLamp => Plain("TunnelLampGlow", "#FFE3B8", 0f, .6f, new Color(5f, 4.4f, 3.5f));
        public static Material RedLight => Plain("SignalRed", "#5A0B08", 0f, .7f, new Color(3f, .04f, .02f));
        public static Material GreenLight => Plain("SignalGreen", "#0A4A2A", 0f, .7f, new Color(.15f, 4f, 1.6f));
        public static Material White => Plain("RoadPaintWhite", "#C9C8C2", 0f, .42f);
        public static Material Hazard => Plain("HazardYellow", "#C79208", 0f, .4f);
        public static Material Black => Plain("HazardBlack", "#101113", 0f, .4f);
        public static Material Tiles => Plain("TunnelTiles", "#B9B7AC", 0f, .72f);

        public static Material Facade(int kind)
        {
            string[] sets = { "FacadeGlass", "FacadeOffice", "FacadeBrick", "FacadeHomes" };
            return Make(sets[kind], sets[kind], 0f, "#FFFFFF", 1f, 1f, true, Color.white);
        }
        public static Material Pastel(int i)
        {
            string[] tints = { "#F2C9A8", "#BFD9D6", "#F0E3B2", "#E3B4AE", "#FFFFFF" };
            return Make("FacadeHomes" + i, "FacadeHomes", 0f, tints[i], 1f, 1f, true, Color.white);
        }

        static Material Sign(string name, string set, Color glow)
        {
            Material m = Make(name, set, 0f, "#808080", .4f, 1f, false, glow);
            m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");
            m.SetFloat("_SmoothnessTextureChannel", 0f);
            return m;
        }

        static Material Detail(Material m, float metres)
        {
            // Fine stones that only show up close. The road's own UVs run 0 to 1 across 26 m and 48 m.
            m.SetTexture("_DetailAlbedoMap", Texture("AsphaltDetail"));
            m.SetTexture("_DetailNormalMap", Texture("AsphaltDetail_N"));
            m.SetTextureScale("_DetailAlbedoMap", new Vector2(26f, 48f) / metres);
            m.SetFloat("_DetailAlbedoMapScale", 1f);
            m.SetFloat("_DetailNormalMapScale", .3f);
            m.EnableKeyword("_DETAIL_MULX2");
            return m;
        }

        public static Material Water()
        {
            Material m = Plain("Sea", "#06151B", 0f, .93f);
            m.SetTexture("_BumpMap", Texture("Water_N"));
            m.SetTextureScale("_BaseMap", Vector2.one * (5600f / 28f));
            m.SetFloat("_BumpScale", .55f);
            m.EnableKeyword("_NORMALMAP");
            m.SetFloat("_ScreenSpaceReflections", 0f);
            m.EnableKeyword("_SCREENSPACEREFLECTIONS_OFF");
            return m;
        }
    }
}
