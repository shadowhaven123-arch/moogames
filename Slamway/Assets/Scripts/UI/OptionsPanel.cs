using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Volume sliders, for the main menu and the pause screen. Keyboard, gamepad or mouse.</summary>
    [DefaultExecutionOrder(50)]
    public class OptionsPanel : MonoBehaviour
    {
        [SerializeField] GameObject panel;
        [SerializeField] RectTransform[] bars;
        [SerializeField] RectTransform[] fills;
        [SerializeField] Text[] names, values;
        [SerializeField] Color chosen = new Color(1f, .82f, .12f), other = Color.white;
        [SerializeField] float step = .05f, firstRepeat = .35f, repeat = .07f;

        int row, dragging = -1, closedFrame = -1;
        float wait;

        public bool IsOpen { get; private set; }
        /// <summary>True while other menus must leave the keys alone, including the frame it closes on.</summary>
        public bool Busy => IsOpen || Time.frameCount == closedFrame;

        void Awake() => panel.SetActive(false);
        void OnDisable() { if (IsOpen) Close(); }

        public void Open()
        {
            IsOpen = true;
            dragging = -1;
            wait = firstRepeat;
            panel.SetActive(true);
            Show();
        }

        public void Close()
        {
            IsOpen = false;
            closedFrame = Time.frameCount;
            panel.SetActive(false);
            AudioLevels.Save();
        }

        static float Get(int which) => which == 0 ? AudioLevels.Music : AudioLevels.Effects;
        public void Set(int which, float level)
        {
            level = Mathf.Round(Mathf.Clamp01(level) * 100f) / 100f;
            if (which == 0) AudioLevels.SetMusic(level); else AudioLevels.SetEffects(level);
            Show();
        }

        void Show()
        {
            for (int i = 0; i < bars.Length; i++)
            {
                fills[i].anchorMax = new Vector2(Get(i), 1f);
                values[i].text = Mathf.RoundToInt(Get(i) * 100f).ToString();
                names[i].color = values[i].color = i == row ? chosen : other;
            }
        }

        void Update()
        {
            Keyboard k = Keyboard.current;
            Gamepad p = Gamepad.current;
            if (!IsOpen) return;
            if ((k != null && (k.escapeKey.wasPressedThisFrame || k.oKey.wasPressedThisFrame || k.enterKey.wasPressedThisFrame)) ||
                (p != null && (p.buttonEast.wasPressedThisFrame || p.buttonWest.wasPressedThisFrame || p.buttonSouth.wasPressedThisFrame))) { Close(); return; }

            Vector2 stick = p != null ? p.leftStick.ReadValue() + p.dpad.ReadValue() : Vector2.zero;
            bool Down(Key a, Key b) => k != null && (k[a].isPressed || k[b].isPressed);
            int across = (Down(Key.RightArrow, Key.D) || stick.x > .6f ? 1 : 0) - (Down(Key.LeftArrow, Key.A) || stick.x < -.6f ? 1 : 0);
            int down = (Down(Key.DownArrow, Key.S) || stick.y < -.6f ? 1 : 0) - (Down(Key.UpArrow, Key.W) || stick.y > .6f ? 1 : 0);
            if (across == 0 && down == 0) wait = 0f;
            else if ((wait -= Time.unscaledDeltaTime) <= 0f)
            {
                wait = held ? repeat : firstRepeat;
                if (down != 0) { row = (row + down + bars.Length) % bars.Length; wait = firstRepeat; Show(); }
                else Set(row, Get(row) + across * step);
            }
            held = across != 0 || down != 0;
            Drag();
        }
        bool held;

        void Drag()
        {
            Mouse m = Mouse.current;
            if (m == null || !m.leftButton.isPressed) { dragging = -1; return; }
            Vector2 at = m.position.ReadValue();
            if (m.leftButton.wasPressedThisFrame)
                for (int i = 0; i < bars.Length; i++)
                    if (RectTransformUtility.RectangleContainsScreenPoint(bars[i], at, null, new Vector4(20f, 24f, 20f, 24f))) dragging = row = i;
            if (dragging < 0) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(bars[dragging], at, null, out Vector2 local);
            Rect r = bars[dragging].rect;
            Set(dragging, Mathf.InverseLerp(r.xMin, r.xMax, local.x));
        }
    }
}
