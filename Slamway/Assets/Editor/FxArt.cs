using System.IO;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Textures, materials and flipbook settings shared by the particle effects.</summary>
    public static class FxArt
    {
        const string Folder = "Assets/Art/Textures/Fx/";

        /// <summary>A sprite or flipbook made by Tools/Textures/fx_textures.py.</summary>
        public static Texture2D Texture(string name)
        {
            string path = Folder + name + ".png";
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (!importer) throw new FileNotFoundException("Run Tools/Textures/fx_textures.py and copy its files here first", path);
            if (importer.wrapMode != TextureWrapMode.Clamp || importer.maxTextureSize != 2048 || importer.alphaIsTransparency
                || importer.textureCompression != TextureImporterCompression.CompressedHQ || !importer.mipmapEnabled)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false; // the script already carries colour past the edges
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.anisoLevel = 1;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>
        /// An ordinary see-through particle material. touch is how far, in metres, it fades before meeting a
        /// surface. Between near and far metres from the camera it fades in, so driving through it never fills the screen.
        /// </summary>
        public static Material Blend(string name, Color colour, string texture, float touch = 0f, float near = 0f, float far = 0f)
        {
            Material material = Palette.Transparent(name, colour, Texture(texture));
            Fade(material, touch, near, far);
            return material;
        }

        /// <summary>
        /// Smoke that is bright by day and dim by night. The unlit particle shader ignores the sun, so daylight is
        /// added as emission, which TimeOfDay already switches for its list of glowing materials.
        /// </summary>
        public static Material DayLit(string name, Color night, Color day, string texture, float touch, float near, float far)
        {
            Material material = Blend(name, night, texture, touch, near, far);
            material.SetTexture("_EmissionMap", Texture(texture));
            material.SetColor("_EmissionColor", day);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission; // without this URP switches the glow off
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material TyreSmoke() => DayLit("TyreSmoke", new Color(.44f, .45f, .47f, .72f), SmokeDay, "FxTyreSmoke", .6f, .6f, 2.4f);
        public static Material WreckDust() => DayLit("WreckDust", new Color(.36f, .35f, .34f, .45f), DustDay, "FxDust", .6f, .6f, 2.4f);
        public static readonly Color SmokeDay = new Color(.66f, .67f, .68f), DustDay = new Color(.55f, .54f, .52f);

        static void Fade(Material material, float touch, float near, float far)
        {
            bool soft = touch > 0f, fading = far > near;
            material.SetFloat("_SoftParticlesEnabled", soft ? 1f : 0f);
            material.SetFloat("_SoftParticlesNearFadeDistance", 0f);
            material.SetFloat("_SoftParticlesFarFadeDistance", soft ? touch : 1f);
            material.SetVector("_SoftParticleFadeParams", soft ? new Vector4(0f, 1f / touch, 0f, 0f) : Vector4.zero);
            if (soft) material.EnableKeyword("_SOFTPARTICLES_ON"); else material.DisableKeyword("_SOFTPARTICLES_ON");
            material.SetFloat("_CameraFadingEnabled", fading ? 1f : 0f);
            if (fading)
            {
                material.SetFloat("_CameraNearFadeDistance", near);
                material.SetFloat("_CameraFarFadeDistance", far);
                material.SetVector("_CameraFadeParams", new Vector4(near, 1f / (far - near), 0f, 0f));
                material.EnableKeyword("_FADING_ON");
            }
            else material.DisableKeyword("_FADING_ON");
            material.SetFloat("_Cull", 0f); // mirrored particles would face away otherwise
            EditorUtility.SetDirty(material);
        }

        /// <summary>Plays a flipbook over each particle's life. frame runs from 0 to just under 1.</summary>
        public static void Flipbook(ParticleSystem system, int columns, int rows, ParticleSystem.MinMaxCurve frame)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
            sheet.enabled = true;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = columns;
            sheet.numTilesY = rows;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            sheet.cycleCount = 1;
            sheet.frameOverTime = frame;
        }

        /// <summary>One random frame per particle, held for its whole life.</summary>
        public static ParticleSystem.MinMaxCurve AnyFrame => new ParticleSystem.MinMaxCurve(0f, .999f);

        /// <summary>Straight lines between points of (time, value).</summary>
        public static AnimationCurve Line(params Vector2[] points)
        {
            var keys = new Keyframe[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                float before = i > 0 ? Slope(points[i - 1], points[i]) : 0f, after = i < points.Length - 1 ? Slope(points[i], points[i + 1]) : 0f;
                keys[i] = new Keyframe(points[i].x, points[i].y, before, after);
            }
            return new AnimationCurve(keys);
        }

        static float Slope(Vector2 a, Vector2 b) => (b.y - a.y) / (b.x - a.x);

        /// <summary>White throughout, with alpha given as (time, alpha). Eight points at most.</summary>
        public static Gradient Alpha(params Vector2[] points)
        {
            var alphas = new GradientAlphaKey[points.Length];
            for (int i = 0; i < points.Length; i++) alphas[i] = new GradientAlphaKey(points[i].y, points[i].x);
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alphas);
            return gradient;
        }

        /// <summary>
        /// Particles start with a share of the emitter's speed, then the air slows them down. World space only.
        /// </summary>
        public static void Carry(ParticleSystem system, float share, float slowdown, float drift)
        {
            // These holders have no rigidbody of their own, so their speed has to come from the transform.
            ParticleSystem.MainModule main = system.main;
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
            ParticleSystem.InheritVelocityModule carry = system.inheritVelocity;
            carry.enabled = true;
            carry.mode = ParticleSystemInheritVelocityMode.Initial;
            carry.curve = share;
            ParticleSystem.LimitVelocityOverLifetimeModule air = system.limitVelocityOverLifetime;
            air.enabled = true;
            air.separateAxes = false;
            air.limit = drift;
            air.dampen = slowdown;
        }
    }
}
