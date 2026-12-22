using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Slams a near miss message onto the screen.</summary>
    public class NearMissPopup : MonoBehaviour
    {
        [SerializeField] NearMissDetector detector;
        [SerializeField] Text text;
        [SerializeField] float showSeconds = 1.1f;
        [SerializeField] Color sameWay = new Color(0.36f, 0.92f, 1f), oncoming = new Color(1f, 0.31f, 0.58f);

        float age = 10f, tilt;
        Color colour;

        void OnEnable() { detector.Missed += Show; text.enabled = false; }
        void OnDisable() { if (detector) detector.Missed -= Show; }

        void Show(NearMiss miss)
        {
            string title = miss.Gap < 0.35f ? "PAINT SWAP!" : miss.Oncoming ? "HEAD-ON MISS!" : "NEAR MISS!";
            text.text = miss.Chain > 1 ? title + "  x" + miss.Chain : title;
            colour = miss.Oncoming ? oncoming : sameWay;
            tilt = miss.Chain % 2 == 0 ? -4f : 4f;
            age = 0f;
            text.enabled = true;
        }

        void Update()
        {
            if (!text.enabled) return;
            age += Time.unscaledDeltaTime;
            if (age > showSeconds) { text.enabled = false; return; }
            float slam = Mathf.Exp(-age * 16f);
            text.transform.localScale = Vector3.one * (1f + slam * 1.1f);
            text.transform.localRotation = Quaternion.Euler(0f, 0f, tilt * (1f + slam));
            colour.a = Mathf.Clamp01((showSeconds - age) * 4f);
            text.color = colour;
        }
    }
}
