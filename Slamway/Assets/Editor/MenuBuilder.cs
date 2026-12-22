using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace Slamway.EditorTools
{
    /// <summary>The map picker. Its pictures are taken from the real maps by the MapPictures test.</summary>
    public static class MenuBuilder
    {
        public const string ScenePath = "Assets/Scenes/MainMenu.unity";
        const string Pictures = "Assets/Art/MapPictures/";

        public static void Build(MapDefinition[] maps)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.02f, .02f, .03f);
            camera.gameObject.AddComponent<AudioListener>();
            DrivingSceneBuilder.BuildMusic(DrivingSceneBuilder.MenuSong);

            var root = new GameObject("Menu");
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1f;

            RectTransform Fill(Component c, Vector2 min, Vector2 max)
            {
                var r = (RectTransform)c.transform;
                r.SetParent(root.transform, false);
                r.anchorMin = min; r.anchorMax = max;
                r.offsetMin = r.offsetMax = Vector2.zero;
                return r;
            }
            RawImage Picture(string name)
            {
                var image = new GameObject(name, typeof(RectTransform)).AddComponent<RawImage>();
                image.raycastTarget = false;
                Fill(image, Vector2.zero, Vector2.one);
                var fit = image.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 16f / 9f;
                return image;
            }
            RawImage picture = Picture("Picture"), old = Picture("OldPicture");
            Image Shade(string name, Vector2 min, Vector2 max, Color colour)
            {
                var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
                image.color = colour;
                image.raycastTarget = false;
                Fill(image, min, max);
                return image;
            }
            UiArt.Dress(Shade("Bottom", Vector2.zero, new Vector2(1f, .593f), Color.white), "Scrim");
            Image bar = Shade("Bar", Vector2.zero, new Vector2(1f, 0f), new Color(.035f, .035f, .063f, .92f));
            bar.rectTransform.offsetMax = new Vector2(0f, 96f);
            Image rule = Shade("BarLine", Vector2.zero, new Vector2(1f, 0f), new Color(1f, .82f, .12f));
            rule.rectTransform.offsetMin = new Vector2(0f, 96f);
            rule.rectTransform.offsetMax = new Vector2(0f, 100f);

            var yellow = new Color(1f, .82f, .12f);
            Text L(string name, string text, int size, Color colour, TextAnchor align, Vector2 anchor, Vector2 at, Vector2 box) =>
                DrivingSceneBuilder.Label(name, root.transform, text, size, colour, align, anchor, at, box);
            Transform top = root.transform;
            Vector2 lowRight = new Vector2(1, 0);
            UiArt.Picture("Logo", top, "Logo", new Vector2(0, 1), new Vector2(36, -24), new Vector2(760, 170));
            Text title = L("Title", "", 120, Color.white, TextAnchor.LowerLeft, Vector2.zero, new Vector2(60, 200), new Vector2(1500, 130));
            Text blurb = L("Blurb", "", 40, Color.white, TextAnchor.LowerLeft, Vector2.zero, new Vector2(64, 140), new Vector2(1500, 56));
            UiArt.Picture("TimeBack", top, "TabOff", lowRight, new Vector2(-40, 200), new Vector2(480, 124));
            UiArt.Picture("ModeBack", top, "TabOff", lowRight, new Vector2(-40, 336), new Vector2(480, 84));
            Text mode = L("Mode", "RACE", 56, Color.white, TextAnchor.MiddleRight, lowRight, new Vector2(-76, 338), new Vector2(420, 80));
            Image timeIcon = UiArt.Picture("TimeIcon", top, "IconDay", lowRight, new Vector2(-396, 214), new Vector2(96, 96));
            Text time = L("Time", "DAY", 84, yellow, TextAnchor.MiddleRight, lowRight, new Vector2(-76, 207), new Vector2(330, 110));
            UiArt.Hint(top, Vector2.zero, new Vector2(64, 48), "KeyLeft KeyRight", "MAP", 30, 8, 44, 12);
            UiArt.Hint(top, Vector2.zero, new Vector2(300, 48), "KeyUp KeyDown PadButton:Y", "DAY / NIGHT", 30, 8, 44, 12);
            UiArt.Hint(top, Vector2.zero, new Vector2(704, 48), "KeyCap:M PadPill:RB", "MODE", 30, 8, 44, 12);
            UiArt.Hint(top, Vector2.zero, new Vector2(970, 48), "KeyCap:O PadButton:X", "OPTIONS", 30, 8, 44, 12);
            UiArt.Hint(top, Vector2.zero, new Vector2(1262, 48), "KeyCap:ENTER PadButton:A", "RACE", 30, 8, 44, 12);
            Text loading = L("Loading", "LOADING...", 44, yellow, TextAnchor.MiddleRight, lowRight, new Vector2(-60, 18), new Vector2(400, 60));
            var tabs = new Text[maps.Length];
            var tabBacks = new Image[maps.Length];
            for (int i = 0; i < maps.Length; i++)
            {
                Vector2 at = new Vector2(56 + i * 304, 352), size = new Vector2(312, 56);
                tabBacks[i] = UiArt.Picture("TabBack" + i, top, "TabOff", Vector2.zero, at, size);
                tabs[i] = L("Tab" + i, maps[i].Title, 28, Color.white, TextAnchor.MiddleCenter, Vector2.zero, at, size);
            }
            var dressing = root.AddComponent<MenuDressing>();
            Wiring.Set(dressing, "tabs", tabBacks);
            Wiring.Set(dressing, "time", timeIcon);
            Wiring.Set(dressing, "tabOn", UiArt.Sprite("TabOn"));
            Wiring.Set(dressing, "tabOff", UiArt.Sprite("TabOff"));
            Wiring.Set(dressing, "day", UiArt.Sprite("IconDay"));
            Wiring.Set(dressing, "night", UiArt.Sprite("IconNight"));

            var menu = root.AddComponent<MainMenu>();
            var s = new SerializedObject(menu);
            void Fields(string field, System.Action<SerializedProperty, int> set)
            {
                SerializedProperty list = s.FindProperty(field);
                list.arraySize = maps.Length;
                for (int i = 0; i < maps.Length; i++) set(list.GetArrayElementAtIndex(i), i);
            }
            s.FindProperty("other").colorValue = new Color(1f, 1f, 1f, .8f);
            Fields("scenes", (p, i) => p.stringValue = maps[i].Scene);
            Fields("titles", (p, i) => p.stringValue = maps[i].Title);
            Fields("blurbs", (p, i) => p.stringValue = maps[i].Blurb.ToUpperInvariant());
            Fields("dayPictures", (p, i) => p.objectReferenceValue = Load(maps[i].Scene + "_day"));
            Fields("nightPictures", (p, i) => p.objectReferenceValue = Load(maps[i].Scene + "_night"));
            s.ApplyModifiedPropertiesWithoutUndo();
            Wiring.Set(menu, "picture", picture);
            Wiring.Set(menu, "oldPicture", old);
            Wiring.Set(menu, "title", title);
            Wiring.Set(menu, "blurb", blurb);
            Wiring.Set(menu, "time", time);
            Wiring.Set(menu, "mode", mode);
            Wiring.Set(menu, "loading", loading);
            Wiring.Set(menu, "tabs", tabs);
            Wiring.Set(menu, "options", OptionsBuilder.Build(root, Vector2.one, new Vector2(-60, -60)));
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        static Texture2D Load(string name)
        {
            string path = Pictures + name + ".png";
            if (!File.Exists(path)) return null;
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; importer.mipmapEnabled = false; importer.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }
    }
}
