using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Counts up the feet driven on the wrong side, growing as the boost it pays grows.</summary>
    public class OncomingPopup : MonoBehaviour
    {
        [SerializeField] BoostSystem boost;
        [SerializeField] Text text;
        [Tooltip("Metres before it shows, so a quick swerve stays quiet.")]
        [SerializeField] float showAfter = 25f;
        [SerializeField] float holdSeconds = 1.1f;
        [SerializeField] Color start = new Color(1f, 0.62f, 0.2f), full = new Color(1f, 0.31f, 0.4f);

        int shown = -1;
        float hold, best;

        void OnEnable() => text.enabled = false;

        void Update()
        {
            float distance = boost.OncomingDistance;
            if (distance > showAfter)
            {
                best = distance;
                hold = holdSeconds;
                int feet = Mathf.RoundToInt(distance * Units.Feet / 10f) * 10;
                if (feet != shown) { shown = feet; text.text = "ONCOMING " + feet + " FT"; }
                text.enabled = true;
                float heat = boost.OncomingHeat;
                Color colour = Color.Lerp(start, full, heat);
                text.color = colour;
                text.transform.localScale = Vector3.one * (0.85f + 0.3f * heat + 0.03f * heat * Mathf.Sin(Time.time * 22f));
                return;
            }
            if (!text.enabled) return;
            if (hold == holdSeconds) { text.text = Mathf.RoundToInt(best * Units.Feet) + " FT ONCOMING!"; shown = -1; }
            hold -= Time.unscaledDeltaTime;
            Color fading = text.color;
            fading.a = Mathf.Clamp01(hold * 3f);
            text.color = fading;
            if (hold <= 0f) text.enabled = false;
        }
    }
}
