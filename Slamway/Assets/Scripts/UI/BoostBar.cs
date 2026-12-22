using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>The boost meter at the bottom of the screen, and what is filling it.</summary>
    public class BoostBar : MonoBehaviour
    {
        [SerializeField] BoostSystem boost;
        [SerializeField] RectTransform frame, fill;
        [SerializeField] Image fillImage;
        [SerializeField] Text label;
        [SerializeField] Color low = new Color(0.62f, 0.42f, 0.3f), ready = new Color(1f, 0.55f, 0.08f), burning = new Color(0.3f, 0.88f, 1f);

        float shown, flash, labelTimer, baseWidth, width;

        void OnEnable()
        {
            boost.Awarded += ShowAward;
            shown = boost.Fill;
            baseWidth = width = frame.sizeDelta.x;
            label.text = "BOOST";
        }

        void OnDisable() { if (boost) boost.Awarded -= ShowAward; }

        void ShowAward(BoostSource source, float amount)
        {
            label.text = (source == BoostSource.Slam ? "SLAM +" : "BOOST +") + Mathf.RoundToInt(amount);
            labelTimer = 1f;
            flash = 1f;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            shown = Mathf.Lerp(shown, boost.Fill, 1f - Mathf.Exp(-14f * dt));
            width = Mathf.Lerp(width, baseWidth * boost.Capacity / boost.Tuning.capacity, 1f - Mathf.Exp(-6f * dt));
            frame.sizeDelta = new Vector2(width, frame.sizeDelta.y);
            fill.anchorMax = new Vector2(shown, 1f);
            flash = Mathf.MoveTowards(flash, 0f, dt * 3f);
            float pulse = boost.IsBoosting ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 30f) : 0f;
            Color colour = boost.IsBoosting ? Color.Lerp(burning, Color.white, pulse * 0.5f) : boost.Ready ? ready : low;
            fillImage.color = Color.Lerp(colour, Color.white, flash * 0.8f);
            frame.localScale = Vector3.one * (1f + flash * 0.07f + pulse * 0.015f);

            labelTimer -= dt;
            if (labelTimer > 0f) return;
            // Only set when it changes: assigning text rebuilds it.
            string text = boost.Filling switch
            {
                BoostSource.Oncoming => "ONCOMING!",
                BoostSource.Drift => "DRIFTING!",
                BoostSource.Airtime => "BIG AIR!",
                _ => "BOOST"
            };
            if (label.text != text) label.text = text;
        }
    }
}
