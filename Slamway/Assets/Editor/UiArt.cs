using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Slamway.EditorTools
{
    /// <summary>Imports the pictures from Tools/Textures/ui_textures.py and puts them on a canvas.</summary>
    public static class UiArt
    {
        const string Folder = "Assets/Art/UI/";
        const float PixelsPerUnit = 200f;               // the pictures are drawn at twice their size on the canvas

        // Left and right 9-slice borders in picture pixels. Top and bottom are always 0, so edges keep their slope.
        static readonly Dictionary<string, int> Borders = new Dictionary<string, int>
        {
            ["Panel"] = 100, ["Strip"] = 60, ["StripHot"] = 60, ["TabOn"] = 60, ["TabOff"] = 60,
            ["BoostFrame"] = 48, ["BoostTrack"] = 32, ["BoostFill"] = 32, ["KeyCap"] = 40, ["PadPill"] = 40
        };

        public static Sprite Sprite(string name)
        {
            string path = Folder + name + ".png";
            AssetDatabase.ImportAsset(path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!importer) throw new FileNotFoundException("Copy the pictures from TestOutput/agent-ui first", path);
            Borders.TryGetValue(name, out int side);
            var border = new Vector4(side, 0, side, 0);
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (importer.textureType != TextureImporterType.Sprite || settings.spriteMeshType != SpriteMeshType.FullRect
                || settings.spriteBorder != border || settings.spritePixelsPerUnit != PixelsPerUnit)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.ReadTextureSettings(settings);
                settings.spriteMode = (int)SpriteImportMode.Single;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                settings.spritePixelsPerUnit = PixelsPerUnit;
                settings.spriteBorder = border;
                settings.alphaIsTransparency = true;
                settings.sRGBTexture = true;
                settings.mipmapEnabled = true;
                settings.filterMode = FilterMode.Trilinear;
                settings.wrapMode = TextureWrapMode.Clamp;
                importer.SetTextureSettings(settings);
                importer.maxTextureSize = 2048;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }

        public static void Dress(Image image, string sprite)
        {
            image.sprite = Sprite(sprite);
            image.type = Borders.ContainsKey(sprite) ? Image.Type.Sliced : Image.Type.Simple;
        }

        /// <summary>A picture whose anchor is also its pivot, like DrivingSceneBuilder.Label. No sprite name gives a flat colour.</summary>
        public static Image Picture(string name, Transform parent, string sprite, Vector2 anchor, Vector2 at, Vector2 size, Color? colour = null)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.transform.SetParent(parent, false);
            if (sprite != null) Dress(image, sprite);
            image.color = colour ?? Color.white;
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = at;
            rect.sizeDelta = size;
            return image;
        }

        /// <summary>A burst or strip that follows a message. Make it before the text, or it covers the text.</summary>
        public static TextBacking Backing(string name, Transform parent, string sprite, float height, float stretch, float padding, float minimum, bool tint)
        {
            var middle = new Vector2(.5f, .5f);
            Image image = Picture(name, parent, sprite, middle, Vector2.zero, new Vector2(300, height));
            image.enabled = false;
            var backing = image.gameObject.AddComponent<TextBacking>();
            Wiring.Set(backing, "stretch", stretch);
            Wiring.Set(backing, "padding", padding);
            Wiring.Set(backing, "minimum", minimum);
            Wiring.Set(backing, "tint", tint);
            return backing;
        }

        /// <summary>
        /// A row of keys followed by words. Keys are picture names with an optional label, such as "KeyCap:ESC PadPill:START".
        /// at is the left end and the middle of the row, measured from the anchor.
        /// </summary>
        public static void Hint(Transform parent, Vector2 anchor, Vector2 at, string keys, string words, int size, float gap, float tall, float after)
        {
            float x = at.x;
            foreach (string key in keys.Split(' '))
            {
                string[] part = key.Split(':');
                string label = part.Length > 1 ? part[1] : "";
                float wide = tall / 48f * (part[0] switch
                {
                    "KeyCap" => Mathf.Max(56f, 30f + 17f * label.Length),
                    "PadPill" => 40f + 14.5f * label.Length,
                    "PadTrigger" => 64f,
                    "PadButton" or "PadStick" or "PadDpad" => 48f,
                    _ => 56f
                });
                Image cap = Picture(key, parent, part[0], anchor, Vector2.zero, new Vector2(wide, tall));
                cap.rectTransform.pivot = new Vector2(0f, .5f);
                cap.rectTransform.anchoredPosition = new Vector2(x, at.y);
                if (label != "")
                    DrivingSceneBuilder.Label("Key", cap.transform, label, 22, Color.white, TextAnchor.MiddleCenter, new Vector2(.5f, .5f), new Vector2(0, 2), new Vector2(wide, tall));
                x += wide + gap;
            }
            Text text = DrivingSceneBuilder.Label(words, parent, words, size, Color.white, TextAnchor.MiddleLeft, anchor, Vector2.zero, new Vector2(900, 60));
            text.rectTransform.pivot = new Vector2(0f, .5f);
            text.rectTransform.anchoredPosition = new Vector2(x - gap + after, at.y);
        }
    }
}
