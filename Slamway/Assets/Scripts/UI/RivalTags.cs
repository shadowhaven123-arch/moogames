using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Names above nearby rivals. Red means that one is after you.</summary>
    public class RivalTags : MonoBehaviour
    {
        [SerializeField] RaceManager race;
        [SerializeField] TakedownSystem takedowns;
        [SerializeField] Canvas canvas;
        [SerializeField] Text[] tags = new Text[0];
        [SerializeField] float range = 90f;
        [SerializeField] Color calm = Color.white, angry = new Color(1f, 0.28f, 0.2f);

        RivalDriver[] minds;
        Racer[] rivals;
        Camera view;
        readonly System.Collections.Generic.List<Vector2> placed = new System.Collections.Generic.List<Vector2>();

        void Start()
        {
            rivals = new Racer[tags.Length];
            minds = new RivalDriver[tags.Length];
            int n = 0;
            foreach (Racer racer in race.Racers)
            {
                if (racer.IsPlayer || n >= tags.Length) continue;
                rivals[n] = racer;
                minds[n] = racer.GetComponent<RivalDriver>();
                tags[n++].text = racer.DriverName;
            }
            view = Camera.main;
        }

        void LateUpdate()
        {
            placed.Clear();
            for (int i = 0; i < tags.Length; i++)
            {
                Racer rival = rivals[i];
                bool show = rival && rival.isActiveAndEnabled && !rival.IsWrecked && !takedowns.InShot && !race.Opening;
                Vector3 screen = default;
                if (show)
                {
                    screen = view.WorldToScreenPoint(rival.transform.position + Vector3.up * 2.1f);
                    show = screen.z > 3f && screen.z < range;
                }
                tags[i].enabled = show;
                if (!show) continue;
                Camera through = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen, through, out Vector2 point);
                // Stack names that would land on top of each other.
                for (int k = 0; k < placed.Count; k++)
                    if (Mathf.Abs(placed[k].x - point.x) < 190f && Mathf.Abs(placed[k].y - point.y) < 30f) { point.y = placed[k].y + 31f; k = -1; }
                placed.Add(point);
                tags[i].rectTransform.anchoredPosition = point;
                tags[i].transform.localScale = Vector3.one * Mathf.Lerp(1.1f, 0.55f, screen.z / range);
                bool after = minds[i].GrudgeAgainst(race.Player) > 0.5f || minds[i].Target == race.Player;
                tags[i].color = after ? angry : calm;
            }
        }
    }
}
