using UnityEngine;
using UnityEngine.UI;

namespace Slamway.EditorTools
{
    /// <summary>The options screen shared by the main menu and the pause screen.</summary>
    public static class OptionsBuilder
    {
        static readonly string[] Rows = { "MUSIC", "EFFECTS" };

        public static OptionsPanel Build(GameObject canvas, Vector2 anchor, Vector2 place)
        {
            Image Box(string name, Transform parent, Color colour, Vector2 min, Vector2 max)
            {
                var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
                image.transform.SetParent(parent, false);
                image.color = colour;
                image.raycastTarget = false;
                image.rectTransform.anchorMin = min;
                image.rectTransform.anchorMax = max;
                image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
                return image;
            }
            var yellow = new Color(1f, .82f, .12f);
            Image veil = UiArt.Picture("Options", canvas.transform, "Panel", anchor, place, new Vector2(640, 380));
            var middle = new Vector2(.5f, .5f);
            Text Line(string name, string text, int size, Color colour, TextAnchor align, Vector2 at, Vector2 box) =>
                DrivingSceneBuilder.Label(name, veil.transform, text, size, colour, align, middle, at, box);
            Line("Title", "OPTIONS", 56, yellow, TextAnchor.MiddleLeft, new Vector2(-10, 130), new Vector2(500, 70));
            var bars = new RectTransform[Rows.Length];
            var fills = new RectTransform[Rows.Length];
            var names = new Text[Rows.Length];
            var values = new Text[Rows.Length];
            for (int i = 0; i < Rows.Length; i++)
            {
                float y = 40 - i * 90;
                names[i] = Line(Rows[i], Rows[i], 38, Color.white, TextAnchor.MiddleLeft, new Vector2(-173, y), new Vector2(190, 60));
                values[i] = Line(Rows[i] + "Value", "", 38, Color.white, TextAnchor.MiddleLeft, new Vector2(250, y), new Vector2(80, 60));
                Image bar = UiArt.Picture(Rows[i] + "Bar", veil.transform, "BoostTrack", middle, new Vector2(65, y), new Vector2(270, 28), new Color(1f, 1f, 1f, .2f));
                Image fill = Box("Fill", bar.transform, yellow, Vector2.zero, Vector2.one);
                UiArt.Dress(fill, "BoostFill");
                fill.rectTransform.offsetMin = new Vector2(0f, -12f);
                fill.rectTransform.offsetMax = new Vector2(0f, 12f);
                bars[i] = bar.rectTransform;
                fills[i] = fill.rectTransform;
            }
            Line("Help", "UP / DOWN  LEFT / RIGHT     ESC / B  DONE", 22, Color.white, TextAnchor.MiddleLeft, new Vector2(2, -140), new Vector2(560, 40));

            var options = canvas.AddComponent<OptionsPanel>();
            Wiring.Set(options, "panel", veil.gameObject);
            Wiring.Set(options, "bars", bars);
            Wiring.Set(options, "fills", fills);
            Wiring.Set(options, "names", names);
            Wiring.Set(options, "values", values);
            return options;
        }
    }
}
