using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Slides in with the song and artist whenever a new song starts, then slides away.</summary>
    public class SongPopup : MonoBehaviour
    {
        [SerializeField] MusicPlayer music;
        [SerializeField] RectTransform panel;
        [SerializeField] CanvasGroup look;
        [SerializeField] Text song, artist;
        [Tooltip("Optional. While this is showing, the popup sits above it.")]
        [SerializeField] CanvasGroup controls;
        [SerializeField] float controlsTop = 480f, seconds = 4.5f, slide = 0.3f, widest = 560f;

        Vector2 rest;
        float age = 100f, wide;
        string shown;

        public bool Showing => age < seconds;
        public string Song => song.text;
        public string Artist => artist.text;

        void Awake() { rest = panel.anchoredPosition; look.alpha = 0f; }

        /// <summary>Files are named "Artist - Song". Without a dash the whole name is the song.</summary>
        public static void Split(string title, out string artist, out string song)
        {
            int dash = title.IndexOf(" - ", System.StringComparison.Ordinal);
            artist = dash < 0 ? "" : title.Substring(0, dash).Trim();
            song = dash < 0 ? title : title.Substring(dash + 3).Trim();
            // The built-in songs have names like GuardrailKiss.
            if (dash < 0 && !title.Contains(" ")) song = Regex.Replace(title, "(?<=[a-z])(?=[A-Z])", " ");
        }

        void Show(string title)
        {
            Split(title, out string by, out string name);
            song.text = name.ToUpperInvariant();
            artist.text = by.ToUpperInvariant();
            Fit(song);
            Fit(artist);
            wide = Mathf.Max(300f, Mathf.Max(song.preferredWidth * song.transform.localScale.x, artist.preferredWidth * artist.transform.localScale.x) + 130f);
            panel.sizeDelta = new Vector2(wide, panel.sizeDelta.y);
            age = 0f;
        }

        void Fit(Text line) => line.transform.localScale = Vector3.one * Mathf.Min(1f, widest / Mathf.Max(1f, line.preferredWidth));

        void Update()
        {
            if (music.Title != null && music.Title != shown) Show(shown = music.Title);
            else age += Time.unscaledDeltaTime;
            float visible = Mathf.Clamp01(Mathf.Min(age, seconds - age) / slide);
            visible = 1f - (1f - visible) * (1f - visible);
            look.alpha = visible;
            bool lifted = controls && controls.alpha * (controls.transform.parent.TryGetComponent(out CanvasGroup above) ? above.alpha : 1f) > 0.01f;
            panel.anchoredPosition = new Vector2(rest.x - (1f - visible) * (wide + rest.x), lifted ? controlsTop : rest.y);
        }
    }
}
