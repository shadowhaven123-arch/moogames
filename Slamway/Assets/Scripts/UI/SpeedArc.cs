using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Fills the speedometer. The end of the dial and its blue part match the SpeedDial picture.</summary>
    [RequireComponent(typeof(Image))]
    public class SpeedArc : MonoBehaviour
    {
        const float From = .125f, Range = .75f;

        [SerializeField] CarController car;
        [SerializeField] float dialEnd = 220f;
        [SerializeField] Color normal = new Color(1f, .55f, .08f), boosted = new Color(.3f, .88f, 1f);

        Image image;

        void Awake() => image = GetComponent<Image>();

        void Update()
        {
            float speed = car.Speed * Units.MilesPerHour;
            image.fillAmount = speed < 1f ? 0f : From + Range * Mathf.Clamp01(speed / dialEnd);
            image.color = car.Speed > car.Tuning.topSpeed ? boosted : normal;
        }
    }
}
