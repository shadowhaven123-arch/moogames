using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Slamway.EditorTools
{
    /// <summary>Creates or updates the flat-colour materials used by placeholder art.</summary>
    public static class Palette
    {
        const string Folder = "Assets/Art/Materials/";
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();

        public static Material Lit(string name, string hex, float smoothness = 0.1f, float glow = 0f)
        {
            Material material = Load(name, "Universal Render Pipeline/Lit");
            ColorUtility.TryParseHtmlString(hex, out Color colour);
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            if (glow > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", colour * glow);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        public static Material Transparent(string name, Color colour, Texture2D texture)
        {
            Material material = Load(name, "Universal Render Pipeline/Particles/Unlit");
            material.SetColor("_BaseColor", colour);
            if (texture) material.SetTexture("_BaseMap", texture);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            if (texture)
            {
                // Fade where puffs touch the road.
                material.SetFloat("_SoftParticlesEnabled", 1f);
                material.SetFloat("_SoftParticlesNearFadeDistance", 0f);
                material.SetFloat("_SoftParticlesFarFadeDistance", 0.8f);
                material.SetVector("_SoftParticleFadeParams", new Vector4(0f, 1f / 0.8f, 0f, 0f));
                material.EnableKeyword("_SOFTPARTICLES_ON");
            }
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Glowing particles, brighter than white so bloom picks them up.</summary>
        public static Material Additive(string name, Color colour, Texture2D texture)
        {
            Material material = Transparent(name, colour, texture);
            material.SetFloat("_Blend", 2f);
            material.SetFloat("_DstBlend", (float)BlendMode.One);
            material.SetFloat("_SoftParticlesEnabled", 0f);
            material.DisableKeyword("_SOFTPARTICLES_ON");
            return material;
        }

        public static Material Load(string name, string shaderName)
        {
            if (cache.TryGetValue(name, out Material cached) && cached) return cached;
            Shader shader = Shader.Find(shaderName);
            if (!shader) throw new System.Exception("Missing shader " + shaderName);
            Directory.CreateDirectory(Folder);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(Folder + name + ".mat");
            if (!material)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, Folder + name + ".mat");
            }
            material.shader = shader;
            cache[name] = material;
            return material;
        }

        public static Texture2D SoftPuff()
        {
            const string path = "Assets/Art/Textures/SoftPuff.png";
            if (!File.Exists(path))
            {
                Directory.CreateDirectory("Assets/Art/Textures");
                const int size = 64;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float r = new Vector2(x - 31.5f, y - 31.5f).magnitude / 31.5f;
                        texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.SmoothStep(1f, 0f, r)));
                    }
                File.WriteAllBytes(path, texture.EncodeToPNG());
                AssetDatabase.ImportAsset(path);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
