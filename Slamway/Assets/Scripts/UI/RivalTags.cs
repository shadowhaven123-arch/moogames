using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>A small triangle above each nearby rival: blue, amber while it holds a grudge against the player, flashing red as it attacks. It fades out up close, where it would only be in the way.</summary>
    public class RivalTags : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] TakedownSystem takedowns;
        [SerializeField] Canvas canvas;
        [SerializeField] Image[] marks = new Image[0];
        [SerializeField] float range = 140f;
        [Tooltip("Metres from the camera: gone at the first, fully shown from the second.")]
        [SerializeField] Vector2 fadeIn = new Vector2(7f, 15f);
        [SerializeField, Range(0f, 1f)] float strength = 0.85f;
        [Tooltip("The picture is white, so these are the colours seen.")]
        [SerializeField] Color calm = new Color(0.16f, 0.52f, 1f), angry = new Color(1f, 0.6f, 0.08f), attacking = new Color(1f, 0.12f, 0.08f);

        Racer[] rivals;
        RivalDriver[] minds;
        Camera view;

        void Start()
        {
            rivals = new Racer[marks.Length];
            minds = new RivalDriver[marks.Length];
            int n = 0;
            foreach (Racer racer in race.Racers)
                if (!racer.IsPlayer && n < marks.Length) { minds[n] = racer.GetComponent<RivalDriver>(); rivals[n++] = racer; }
            view = Camera.main;
        }

        void LateUpdate()
        {
            for (int i = 0; i < marks.Length; i++)
            {
                Racer rival = rivals[i];
                bool show = rival && rival.isActiveAndEnabled && !rival.IsWrecked && !takedowns.InShot && !race.Opening;
                Vector3 screen = default;
                bool behind = false;
                if (show)
                {
                    screen = view.WorldToScreenPoint(rival.transform.position + Vector3.up * 1.75f);
                    // Someone lining up behind the camera shows at the bottom edge instead, on the side they are coming from.
                    behind = minds[i].ThreatensPlayer && screen.z < 2f;
                    show = behind || screen.z > (minds[i].ThreatensPlayer ? 2f : fadeIn.x) && screen.z < range;
                }
                marks[i].enabled = show;
                if (!show) continue;
                Camera through = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen, through, out Vector2 point);
                if (behind)
                {
                    float across = view.transform.InverseTransformPoint(rival.transform.position).x;
                    point = new Vector2(Mathf.Clamp(across * 90f, -420f, 420f), -((RectTransform)canvas.transform).rect.height * 0.5f + 60f);
                }
                marks[i].rectTransform.anchoredPosition = point;
                marks[i].transform.localScale = Vector3.one * (behind ? 1.7f : Mathf.Lerp(1f, 0.6f, screen.z / range));
                bool threat = minds[i].ThreatensPlayer;
                Color tint = threat ? attacking : minds[i].HuntsPlayer ? angry : calm;
                // A warning stays visible right up close, and pulses.
                tint.a = threat ? 0.8f + 0.2f * Mathf.Sin(Time.time * 24f) : strength * Mathf.InverseLerp(fadeIn.x, fadeIn.y, screen.z);
                marks[i].color = tint;
            }
        }
    }
}
