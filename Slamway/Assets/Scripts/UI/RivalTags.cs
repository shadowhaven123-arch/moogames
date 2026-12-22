using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>A small blue triangle above each nearby rival. It fades out up close, where it would only be in the way.</summary>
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

        Racer[] rivals;
        Camera view;

        void Start()
        {
            rivals = new Racer[marks.Length];
            int n = 0;
            foreach (Racer racer in race.Racers)
                if (!racer.IsPlayer && n < marks.Length) rivals[n++] = racer;
            view = Camera.main;
        }

        void LateUpdate()
        {
            for (int i = 0; i < marks.Length; i++)
            {
                Racer rival = rivals[i];
                bool show = rival && rival.isActiveAndEnabled && !rival.IsWrecked && !takedowns.InShot && !race.Opening;
                Vector3 screen = default;
                if (show)
                {
                    screen = view.WorldToScreenPoint(rival.transform.position + Vector3.up * 1.75f);
                    show = screen.z > fadeIn.x && screen.z < range;
                }
                marks[i].enabled = show;
                if (!show) continue;
                Camera through = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen, through, out Vector2 point);
                marks[i].rectTransform.anchoredPosition = point;
                marks[i].transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, screen.z / range);
                marks[i].color = new Color(1f, 1f, 1f, strength * Mathf.InverseLerp(fadeIn.x, fadeIn.y, screen.z));
            }
        }
    }
}
