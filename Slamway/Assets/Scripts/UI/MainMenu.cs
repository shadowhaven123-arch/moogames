using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Pick a map, pick day or night, race. Two presses from start to driving.</summary>
    public class MainMenu : MonoBehaviour
    {
        [SerializeField] string[] scenes, titles, blurbs;
        [SerializeField] Texture2D[] dayPictures, nightPictures;
        [SerializeField] RawImage picture, oldPicture;
        [SerializeField] Text title, blurb, time, mode, loading;
        [SerializeField] Text[] tabs;
        [SerializeField] OptionsPanel options;
        [SerializeField] Color chosen = new Color(1f, .82f, .12f), other = new Color(1f, 1f, 1f, .55f);
        [SerializeField] float fadeSeconds = .3f, zoomPerSecond = .006f;

        float age, stickRest;
        bool leaving;

        public int Map => GameChoice.Map;

        void Start()
        {
            SlowMotion.Pause(false);
            SlowMotion.Reset();
            GameChoice.Map = Mathf.Clamp(GameChoice.Map, 0, scenes.Length - 1);
            loading.enabled = false;
            Show();
            oldPicture.enabled = false;
        }

        public void Move(int by)
        {
            GameChoice.Map = (GameChoice.Map + by + scenes.Length) % scenes.Length;
            Show();
        }

        public void ToggleNight()
        {
            GameChoice.Night = !GameChoice.Night;
            Show();
        }

        public void ToggleMode()
        {
            GameChoice.RoadRage = !GameChoice.RoadRage;
            Show();
        }

        public void Go()
        {
            if (leaving) return;
            leaving = true;
            loading.enabled = true;
            SceneManager.LoadSceneAsync(scenes[GameChoice.Map]);
        }

        void Show()
        {
            oldPicture.texture = picture.texture;
            oldPicture.uvRect = picture.uvRect;
            oldPicture.enabled = picture.texture;
            age = 0f;
            int map = GameChoice.Map;
            picture.texture = (GameChoice.Night ? nightPictures : dayPictures)[map];
            title.text = titles[map];
            int best = GameChoice.BestRage(scenes[map]);
            blurb.text = !GameChoice.RoadRage ? blurbs[map] : "NO LAPS. TAKE DOWN RIVALS UNTIL YOU CRASH 5 TIMES" + (best > 0 ? "   BEST " + best : "");
            mode.text = GameChoice.RoadRage ? "ROAD RAGE" : "RACE";
            mode.color = GameChoice.RoadRage ? new Color(1f, .3f, .2f) : Color.white;
            time.text = GameChoice.Night ? "NIGHT" : "DAY";
            for (int i = 0; i < tabs.Length; i++) tabs[i].color = i == map ? chosen : other;
        }

        void Update()
        {
            age += Time.unscaledDeltaTime;
            Color fade = Color.white;
            fade.a = Mathf.Clamp01(1f - age / fadeSeconds);
            oldPicture.color = fade;
            float zoom = 1f - Mathf.Min(.12f, age * zoomPerSecond);
            picture.uvRect = new Rect((1f - zoom) / 2f, (1f - zoom) / 2f, zoom, zoom);
            if (leaving || options.Busy) return;

            Keyboard k = Keyboard.current;
            Gamepad p = Gamepad.current;
            if ((k != null && k.oKey.wasPressedThisFrame) || (p != null && p.buttonWest.wasPressedThisFrame)) { options.Open(); return; }
            int step = 0;
            bool flip = false, change = false, go = false;
            if (k != null)
            {
                if (k.leftArrowKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame) step = -1;
                if (k.rightArrowKey.wasPressedThisFrame || k.dKey.wasPressedThisFrame) step = 1;
                flip = k.upArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame || k.wKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame;
                change = k.mKey.wasPressedThisFrame || k.tabKey.wasPressedThisFrame;
                go = k.enterKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame;
                if (k.escapeKey.wasPressedThisFrame) Application.Quit();
            }
            if (p != null)
            {
                stickRest -= Time.unscaledDeltaTime;
                float stick = p.leftStick.x.ReadValue();
                if (Mathf.Abs(stick) < .3f) stickRest = 0f;
                if (p.dpad.left.wasPressedThisFrame || (stick < -.6f && stickRest <= 0f)) { step = -1; stickRest = .35f; }
                if (p.dpad.right.wasPressedThisFrame || (stick > .6f && stickRest <= 0f)) { step = 1; stickRest = .35f; }
                flip |= p.buttonNorth.wasPressedThisFrame || p.dpad.up.wasPressedThisFrame || p.dpad.down.wasPressedThisFrame;
                change |= p.rightShoulder.wasPressedThisFrame;
                go |= p.buttonSouth.wasPressedThisFrame || p.startButton.wasPressedThisFrame;
            }
            if (step != 0) Move(step);
            if (flip) ToggleNight();
            if (change) ToggleMode();
            if (go) Go();
        }
    }
}
