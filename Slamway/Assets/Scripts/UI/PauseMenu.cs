using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Slamway
{
    /// <summary>Esc or Start pauses. From there: carry on, start again, or go back to the menu.</summary>
    [DefaultExecutionOrder(100)]
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] GameObject panel;
        [SerializeField] PlayerCarInput playerInput;
        [SerializeField] OptionsPanel options;
        [SerializeField] RaceManager race;

        public bool Paused { get; private set; }

        void OnEnable() => panel.SetActive(false);
        void OnDestroy() { if (Paused) Release(); }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (options.Busy) return;
            if (Paused && ((keys != null && keys.oKey.wasPressedThisFrame) || (pad != null && pad.buttonWest.wasPressedThisFrame))) { options.Open(); return; }
            bool toggle = (keys != null && keys.escapeKey.wasPressedThisFrame) || (pad != null && pad.startButton.wasPressedThisFrame);
            if (toggle && !Paused && race && race.State == RaceState.Finished) { Leave(GameChoice.MenuScene); return; }
            if (!Paused) { if (toggle) SetPaused(true); return; }
            if (toggle || (pad != null && pad.buttonEast.wasPressedThisFrame)) SetPaused(false);
            else if ((keys != null && keys.rKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame)) Leave(SceneManager.GetActiveScene().name);
            else if ((keys != null && keys.enterKey.wasPressedThisFrame) || (pad != null && pad.buttonSouth.wasPressedThisFrame)) Leave(GameChoice.MenuScene);
        }

        public void SetPaused(bool pause)
        {
            if (pause == Paused) return;
            Paused = pause;
            panel.SetActive(pause);
            if (pause) { SlowMotion.Pause(true); AudioListener.pause = true; playerInput.enabled = false; }
            else { Release(); playerInput.enabled = true; }
        }

        void Release()
        {
            SlowMotion.Pause(false);
            AudioListener.pause = false;
        }

        void Leave(string scene)
        {
            Release();
            Paused = false;
            SlowMotion.Reset();
            SceneManager.LoadScene(scene);
        }
    }
}
