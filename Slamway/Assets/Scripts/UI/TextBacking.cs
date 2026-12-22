using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Keeps a picture behind a message: same place, tilt, size, fade and moment as the text itself.</summary>
    [RequireComponent(typeof(Image))]
    public class TextBacking : MonoBehaviour
    {
        [SerializeField] Text target;
        [SerializeField] float stretch = 1f, padding = 110f, minimum = 0f;
        [Tooltip("The picture takes the text's colour. For the burst, that colours only its rim.")]
        [SerializeField] bool tint;

        Image image;
        RectTransform rect;
        string shown;

        void Awake()
        {
            image = GetComponent<Image>();
            rect = image.rectTransform;
            image.enabled = false;
        }

        // Late, so the HUD scripts have already moved the text this frame.
        void LateUpdate()
        {
            bool show = target.isActiveAndEnabled && target.text.Length > 0;
            if (image.enabled != show) image.enabled = show;
            if (!show) return;
            if (shown != target.text)
            {
                shown = target.text;
                rect.sizeDelta = new Vector2(Mathf.Max(minimum, target.preferredWidth * stretch + padding), rect.sizeDelta.y);
            }
            RectTransform text = target.rectTransform;
            rect.position = text.TransformPoint(text.rect.center);
            rect.localRotation = text.localRotation;
            rect.localScale = text.localScale;
            Color colour = tint ? target.color : Color.white;
            colour.a = target.color.a;
            image.color = colour;
        }
    }
}
