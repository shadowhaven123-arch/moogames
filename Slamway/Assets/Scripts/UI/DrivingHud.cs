using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Speed readout and drift counter for the driving test.</summary>
    public class DrivingHud : MonoBehaviour
    {
        [SerializeField] CarController car;
        [SerializeField] Text speedText;
        [SerializeField] Text driftText;
        [SerializeField] CanvasGroup help;
        [Tooltip("How long the controls stay up, counted from when they can first be seen.")]
        [SerializeField] float helpSeconds = 2.5f;
        [SerializeField] float minimumDrift = 15f;

        float popTimer, helpTimer;
        CanvasGroup around;
        int shownSpeed = -1, shownDrift = -1;

        void OnEnable()
        {
            car.Drift.DriftEnded += ShowResult;
            driftText.text = "";
        }

        void Start() => around = help.transform.parent.GetComponentInParent<CanvasGroup>();

        void OnDisable() { if (car && car.Drift) car.Drift.DriftEnded -= ShowResult; }

        void Update()
        {
            int speed = Mathf.RoundToInt(car.Speed * Units.MilesPerHour);
            if (speed != shownSpeed) { shownSpeed = speed; speedText.text = speed.ToString(); }

            DriftController drift = car.Drift;
            if (drift.IsDrifting && drift.Distance > minimumDrift)
            {
                int feet = Mathf.RoundToInt(drift.Distance * Units.Feet);
                if (feet != shownDrift) { shownDrift = feet; driftText.text = "DRIFT " + feet + " FT"; }
                driftText.transform.localScale = Vector3.one * (1f + Mathf.Min(drift.Distance / 600f, 0.4f));
                SetAlpha(1f);
                popTimer = 0f;
            }
            else if (popTimer > 0f)
            {
                popTimer -= Time.unscaledDeltaTime;
                driftText.transform.localScale = Vector3.one * (1.15f + Mathf.Max(0f, popTimer - 1f) * 1.2f);
                SetAlpha(Mathf.Clamp01(popTimer * 2f));
            }

            if (!around || around.alpha > 0f) helpTimer += Time.unscaledDeltaTime;
            help.alpha = Mathf.Clamp01((helpSeconds - helpTimer) * 3f);
        }

        void ShowResult(float distance, float duration)
        {
            shownDrift = -1;
            if (distance < minimumDrift) { driftText.text = ""; return; }
            driftText.text = Mathf.RoundToInt(distance * Units.Feet) + " FT DRIFT!";
            popTimer = 1.3f;
        }

        void SetAlpha(float alpha)
        {
            Color colour = driftText.color;
            colour.a = alpha;
            driftText.color = colour;
        }
    }
}
