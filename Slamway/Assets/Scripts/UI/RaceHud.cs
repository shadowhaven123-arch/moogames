using UnityEngine;
using UnityEngine.UI;

namespace Slamway
{
    /// <summary>Position, lap, countdown, takedown messages and the results.</summary>
    public class RaceHud : MonoBehaviour
    {
        static readonly string[] Places = { "1ST", "2ND", "3RD", "4TH", "5TH", "6TH" };

        [SerializeField] RaceManager race;
        [SerializeField] TakedownSystem takedowns;
        [SerializeField] CrashSystem crashes;
        [SerializeField] Text position, lap, tally, big, small, results;
        [SerializeField] Image tallyBack;
        [SerializeField] GameObject resultsPanel;
        [Tooltip("Hidden while a big message is up.")]
        [SerializeField] CanvasGroup popups;
        [Tooltip("Hidden during the takedown shot and results.")]
        [SerializeField] CanvasGroup driving;
        [SerializeField] Color takedown = new Color(1f, 0.82f, 0.12f), payback = new Color(1f, 0.25f, 0.2f), slam = Color.white;

        float age = 10f, life = 1f;
        int shownPlace, shownLap, shownCrashes = -1, shownTakedowns = -1;
        Color colour;

        void OnEnable()
        {
            race.Counted += OnCount;
            race.LapStarted += OnLap;
            race.Finished += OnFinish;
            takedowns.TakenDown += OnTakedown;
            takedowns.Slammed += OnSlam;
            takedowns.SlammedBy += OnSlammedBy;
            crashes.Crashed += OnCrash;
            crashes.Returned += OnReturn;
            big.enabled = small.enabled = false;
            resultsPanel.SetActive(false);
            tally.text = "TAKEDOWNS 0";
        }

        void OnDisable()
        {
            race.Counted -= OnCount;
            race.LapStarted -= OnLap;
            race.Finished -= OnFinish;
            takedowns.TakenDown -= OnTakedown;
            takedowns.Slammed -= OnSlam;
            takedowns.SlammedBy -= OnSlammedBy;
            crashes.Crashed -= OnCrash;
            crashes.Returned -= OnReturn;
        }

        void OnCount(int count)
        {
            if (race.State == RaceState.FreeDrive) return;
            Show(count > 0 ? count.ToString() : "GO!", count == 0 && race.RoadRage ? race.CrashLimit + " CRASHES AND YOU'RE OUT" : "", count > 0 ? slam : takedown, 0.95f);
        }

        void OnLap(int number) => Show(number == race.Laps ? "FINAL LAP!" : "LAP " + number, "", slam, 1.3f);

        void OnTakedown(Racer victim, WreckCause cause, bool revenge)
        {
            if (!race.RoadRage) tally.text = "TAKEDOWNS " + takedowns.Takedowns;
            string how = cause switch
            {
                WreckCause.Pillar => "INTO A PILLAR",
                WreckCause.Traffic => "INTO TRAFFIC",
                WreckCause.Ledge => "OVER THE EDGE",
                WreckCause.Slam => "FLATTENED",
                WreckCause.Wreckage => "HIT BY YOUR WRECK",
                _ => "INTO THE WALL"
            };
            if (cause == WreckCause.Wreckage) { Show("LAST LAUGH!", victim.DriverName + "  " + how, takedown, 2f); return; }
            Show(revenge ? "PAYBACK!" : "TAKEDOWN!", victim.DriverName + "  " + how, revenge ? payback : takedown, 2f);
        }

        void OnCrash(WreckCause cause) { if (race.State != RaceState.Finished) Show("WRECKED!", !race.RoadRage ? "STEER INTO A RIVAL" : race.CrashesLeft == 0 ? "LAST CHANCE  STEER INTO A RIVAL" : race.CrashesLeft == 1 ? "1 CRASH LEFT" : race.CrashesLeft + " CRASHES LEFT", payback, 1.5f); }
        void OnReturn() { if (big.text == "WRECKED!") age = life; }

        void OnSlam(Racer victim, float speed) { if (age > life * 0.6f) Show("SLAM!", victim.DriverName, slam, 0.7f); }
        void OnSlammedBy(Racer hitter, float speed) { if (age > life * 0.6f) Show("", hitter.DriverName + " HIT YOU!", payback, 1.2f); }

        void OnFinish(int place)
        {
            big.enabled = small.enabled = false;
            age = 10f;
            resultsPanel.SetActive(true);
            if (race.RoadRage)
            {
                int score = takedowns.Takedowns;
                results.text = (takedowns.NewBest ? "NEW BEST!" : "TOTALLED!") + "\n<size=54>" + score + (score == 1 ? " TAKEDOWN" : " TAKEDOWNS")
                    + "     BEST " + Mathf.Max(score, takedowns.Best) + "</size>\n<size=44>R / Y  GO AGAIN     ESC / START  MENU</size>";
                return;
            }
            int time = Mathf.FloorToInt(race.RaceTime);
            results.text = (place == 1 ? "YOU WIN!" : Places[place - 1] + " PLACE") + "\n<size=54>TIME " + time / 60 + ":" + (time % 60).ToString("00")
                + "     TAKEDOWNS " + takedowns.Takedowns + "</size>\n<size=44>R / Y  RACE AGAIN     ESC / START  MENU</size>";
        }

        void Show(string title, string detail, Color tint, float seconds)
        {
            big.text = title;
            small.text = detail;
            colour = tint;
            life = seconds;
            age = 0f;
            big.enabled = small.enabled = true;
        }

        /// <summary>The place badge counts takedowns instead, and the top right counts crashes.</summary>
        void ShowRage()
        {
            if (takedowns.Takedowns != shownTakedowns)
            {
                shownTakedowns = takedowns.Takedowns;
                position.text = shownTakedowns.ToString();
                lap.text = "TAKEDOWNS";
                lap.fontSize = 30;
            }
            if (race.Crashes == shownCrashes) return;
            shownCrashes = race.Crashes;
            tally.text = "CRASHES " + shownCrashes + "/" + race.CrashLimit;
            tally.color = race.CrashesLeft <= 1 ? payback : takedown;
        }

        void Update()
        {
            if (race.RoadRage) ShowRage();
            else if (race.PlayerPosition != shownPlace) { shownPlace = race.PlayerPosition; position.text = Places[Mathf.Clamp(shownPlace - 1, 0, 5)]; }
            if (!race.RoadRage && race.PlayerLap != shownLap) { shownLap = race.PlayerLap; lap.text = "LAP " + shownLap + "/" + race.Laps; }
            popups.alpha = big.enabled || race.State == RaceState.Finished ? 0f : 1f;
            driving.alpha = takedowns.InShot || crashes.Crashing || race.State == RaceState.Finished || race.Opening ? 0f : 1f;
            tally.enabled = tallyBack.enabled = !race.Opening;
            if (!big.enabled) return;
            age += Time.unscaledDeltaTime;
            if (age > life) { big.enabled = small.enabled = false; return; }
            float hit = Mathf.Exp(-age * 14f);
            big.transform.localScale = Vector3.one * (1f + hit * 1.4f);
            small.transform.localScale = Vector3.one * (1f + hit * 0.4f);
            colour.a = Mathf.Clamp01((life - age) * 5f);
            big.color = colour;
            small.color = new Color(1f, 1f, 1f, colour.a);
        }
    }
}
