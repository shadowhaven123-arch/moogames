using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Slamway.EditorTools
{
    /// <summary>Builds the five rivals, the race, takedowns and their display.</summary>
    public static class RaceBuilder
    {
        // ------------------------------------------------ settings
        // Model, name, engine, grid place in metres ahead of the player, lane.
        static readonly (string Model, string Name, string Sound, float Ahead, float Lane)[] Rivals =
        {
            // Three start behind, so they fill the opening shot of the player's car.
            ("RivalWedge_teal", "ZIPPER", "Zipper", 26f, 5.625f),
            ("RivalRally_lime", "MUDBUG", "Mudbug", 15f, 1.875f),
            ("RivalMuscle_purple", "BRUISER", "Bruiser", -7f, 9.375f),
            ("RivalWedge_pink", "SUGAR RUSH", "SugarRush", -17f, 5.625f),
            ("RivalMuscle_black", "OLD GRUDGE", "OldGrudge", -9f, 1.875f),
        };
        public const float StartLine = 90f;
        // ------------------------------------------------

        public static RaceManager Build(TrackPath path, GameObject playerCar, float startDistance)
        {
            var tuning = Wiring.TuningAsset<TakedownTuning>("Assets/Tuning/TakedownTuning.asset");
            var crash = Wiring.TuningAsset<CrashTuning>("Assets/Tuning/CrashTuning.asset");
            var mind = Wiring.TuningAsset<RivalTuning>("Assets/Tuning/RivalTuning.asset");
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            var race = new GameObject("Race").AddComponent<RaceManager>();

            var racers = new List<Racer>();
            var cars = new List<CarController>();
            Racer AddRacer(GameObject car, string name, bool isPlayer)
            {
                var racer = car.AddComponent<Racer>();
                Wiring.Set(racer, "driverName", name);
                Wiring.Set(racer, "isPlayer", isPlayer);
                Wiring.Set(racer, "crashTuning", crash);
                Wiring.Set(racer, "wreck", car.GetComponent<CarWreck>());
                Wiring.Set(racer, "tuning", tuning);
                Wiring.Set(racer, "track", path);
                Wiring.Set(racer, "race", race);
                Wiring.Set(racer, "respawner", car.GetComponent<TrackRespawner>());
                Wiring.Set(racer, "wreckSmoke", PlayerCarBuilder.WreckSmoke(car.transform));
                Wiring.Set(racer, "drivingSurface", PlayerCarBuilder.SlipperyMaterial());
                Wiring.Set(racer, "wreckSurface", TrafficBuilder.WreckMaterial());
                racers.Add(racer);
                cars.Add(car.GetComponent<CarController>());
                return racer;
            }
            void WireDriver(RoadDriver driver, GameObject car)
            {
                Wiring.Set(driver, "car", car.GetComponent<CarController>());
                Wiring.Set(driver, "track", path);
                Wiring.Set(driver, "traffic", traffic);
            }

            Racer player = AddRacer(playerCar, "YOU", true);
            var autopilot = playerCar.AddComponent<RoadDriver>();
            WireDriver(autopilot, playerCar);
            autopilot.enabled = false;

            var built = new Dictionary<string, GameObject>();
            for (int i = 0; i < Rivals.Length; i++)
            {
                var rival = Rivals[i];
                if (!built.TryGetValue(rival.Model, out GameObject prefab)) built[rival.Model] = prefab = PlayerCarBuilder.BuildCar(rival.Model, false);
                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                car.name = "Rival " + rival.Name;
                path.Sample(startDistance + rival.Ahead, rival.Lane, out Vector3 position, out Quaternion rotation);
                car.transform.SetPositionAndRotation(position + Vector3.up * .05f, rotation);
                Wiring.Set(car.GetComponent<TrackRespawner>(), "track", path);
                AddRacer(car, rival.Name, false);
                var driver = car.AddComponent<RivalDriver>();
                WireDriver(driver, car);
                Wiring.Set(driver, "tuning", mind);
                Wiring.Set(driver, "spot", i);
                Wiring.Set(driver, "temper", 1f); // how hot-headed each one is lives in RivalTuning now
                CarLights.AddSignals(car, driver);
                Wiring.Set(car.GetComponent<CarController>(), "input", driver);
            }

            Wiring.Set(race, "track", path);
            Wiring.Set(race, "traffic", traffic);
            Wiring.Set(race, "player", player);
            Wiring.Set(race, "racers", racers.ToArray());
            Wiring.Set(race, "playerInput", playerCar.GetComponent<PlayerCarInput>());
            Wiring.Set(race, "autopilot", autopilot);
            Wiring.Set(race, "startLine", StartLine);
            Wiring.Set(traffic, "racers", cars.ToArray());

            var view = new GameObject("TakedownCamera").AddComponent<CinemachineCamera>();
            LensSettings lens = LensSettings.Default;
            lens.NearClipPlane = .2f;
            lens.FarClipPlane = 3600f;
            lens.FieldOfView = 58f;
            view.Lens = lens;
            view.Priority = -1;
            var takedowns = race.gameObject.AddComponent<TakedownSystem>();
            Wiring.Set(takedowns, "tuning", tuning);
            Wiring.Set(takedowns, "race", race);
            Wiring.Set(takedowns, "boost", playerCar.GetComponent<BoostSystem>());
            Wiring.Set(takedowns, "autopilot", autopilot);
            Wiring.Set(takedowns, "shot", view);
            Wiring.Set(takedowns, "chase", Object.FindAnyObjectByType<ChaseCamera>());
            Wiring.Set(takedowns, "track", path);

            var pool = race.gameObject.AddComponent<SoundPool>();
            Wiring.Set(pool, "effects", MixerBuilder.Group("Effects"));
            Wiring.Set(pool, "clean", MixerBuilder.Group("Clean"));
            var impacts = race.gameObject.AddComponent<ImpactSounds>();
            Wiring.Set(impacts, "cracks", Versions("Crack", 6));
            Wiring.Set(impacts, "thumps", Versions("Thump", 5));
            Wiring.Set(impacts, "crumples", Versions("Crumple", 10));
            Wiring.Set(impacts, "bashes", Versions("Bash", 5));
            Wiring.Set(impacts, "glass", Versions("Glass", 4));
            Wiring.Set(impacts, "debris", Versions("Debris", 4));
            Wiring.Set(impacts, "wrecks", Versions("Wreck", 4));
            var engines = race.gameObject.AddComponent<NearbyEngines>();
            Wiring.Set(engines, "race", race);
            Wiring.Set(engines, "traffic", traffic);
            Wiring.Set(engines, "pool", pool);
            Wiring.Set(engines, "group", MixerBuilder.Group("Effects"));
            Wiring.Set(engines, "rivalEngines", System.Array.ConvertAll(Rivals, r => (Object)PlayerCarBuilder.Clip("Engine" + r.Sound)));
            Wiring.Set(engines, "whooshes", Versions("Whoosh", 4));
            GameObject music = GameObject.Find("Music");
            var sounds = race.gameObject.AddComponent<RaceAudio>();
            Wiring.Set(sounds, "race", race);
            Wiring.Set(sounds, "pool", pool);
            Wiring.Set(sounds, "music", music.GetComponent<MusicPlayer>());
            Wiring.Set(sounds, "impacts", impacts);
            Wiring.Set(sounds, "takedown", PlayerCarBuilder.Clip("Takedown"));
            Wiring.Set(sounds, "hardHit", PlayerCarBuilder.Clip("HardHit"));
            Wiring.Set(sounds, "takenDown", PlayerCarBuilder.Clip("TakenDown"));

            var opening = race.gameObject.AddComponent<StartShot>();
            Wiring.Set(opening, "race", race);
            Wiring.Set(opening, "chase", Object.FindAnyObjectByType<ChaseCamera>());

            var voice = new GameObject("DjVoice").AddComponent<AudioSource>();
            voice.transform.SetParent(race.transform, false);
            voice.playOnAwake = false;
            voice.spatialBlend = 0f;
            voice.priority = 0;
            var announcer = race.gameObject.AddComponent<Announcer>();
            Wiring.Set(announcer, "race", race);
            Wiring.Set(announcer, "music", music.GetComponent<MusicPlayer>());
            Wiring.Set(announcer, "voice", voice);

            var crashView = new GameObject("CrashCamera").AddComponent<CinemachineCamera>();
            lens.FieldOfView = 68f;
            crashView.Lens = lens;
            crashView.Priority = -1;
            var crashes = race.gameObject.AddComponent<CrashSystem>();
            Wiring.Set(crashes, "tuning", crash);
            Wiring.Set(crashes, "race", race);
            Wiring.Set(crashes, "boost", playerCar.GetComponent<BoostSystem>());
            Wiring.Set(crashes, "traffic", traffic);
            Wiring.Set(crashes, "track", path);
            Wiring.Set(crashes, "playerInput", playerCar.GetComponent<PlayerCarInput>());
            Wiring.Set(crashes, "shot", crashView);
            Wiring.Set(crashes, "chase", Object.FindAnyObjectByType<ChaseCamera>());

            AudioSource Loop(string name)
            {
                var loop = new GameObject(name).AddComponent<AudioSource>();
                loop.transform.SetParent(race.transform, false);
                loop.clip = PlayerCarBuilder.Clip(name + "Loop");
                loop.loop = loop.playOnAwake = true;
                loop.volume = 0f;
                loop.outputAudioMixerGroup = MixerBuilder.Group("Effects");
                return loop;
            }
            var noise = race.gameObject.AddComponent<CrashAudio>();
            Wiring.Set(noise, "race", race);
            Wiring.Set(noise, "crashes", crashes);
            Wiring.Set(noise, "pool", pool);
            Wiring.Set(noise, "screech", Loop("Screech"));
            Wiring.Set(noise, "scrape", Loop("Scrape"));
            Wiring.Set(noise, "music", music.GetComponent<AudioSource>());
            Wiring.Set(noise, "impacts", impacts);
            // Not through the mixer: there Unity forgets that music has a volume slider of its own.
            var dull = music.AddComponent<AudioLowPassFilter>();
            dull.enabled = false;
            var space = race.gameObject.AddComponent<SpaceAudio>();
            Wiring.Set(space, "mixer", MixerBuilder.Mixer());
            Wiring.Set(space, "crashes", crashes);
            Wiring.Set(space, "music", dull);
            var sign = Object.FindAnyObjectByType<FloatingSign>();
            if (sign) Wiring.Set(sign, "race", race);

            BuildHud(race, takedowns, crashes);
            var pause = Object.FindAnyObjectByType<PauseMenu>();
            Wiring.Set(pause, "race", race);
            // Drawn over everything else on the screen.
            foreach (string name in new[] { "Pause", "Options" }) pause.transform.Find(name).SetAsLastSibling();
            return race;
        }

        /// <summary>Name1, Name2 and so on.</summary>
        static AudioClip[] Versions(string name, int count)
        {
            var clips = new AudioClip[count];
            for (int i = 0; i < count; i++) clips[i] = PlayerCarBuilder.Clip(name + (i + 1));
            return clips;
        }

        static void BuildHud(RaceManager race, TakedownSystem takedowns, CrashSystem crashes)
        {
            var canvas = GameObject.Find("HUD").GetComponent<Canvas>();
            Transform root = canvas.transform;
            var yellow = new Color(1f, .82f, .12f);
            var middle = new Vector2(.5f, .5f);

            var tagHolder = new GameObject("RivalTags", typeof(RectTransform)).transform;
            tagHolder.SetParent(root, false);
            tagHolder.SetAsFirstSibling();
            var marks = new Image[Rivals.Length];
            for (int i = 0; i < marks.Length; i++)
            {
                marks[i] = UiArt.Picture("Mark" + i, tagHolder, "RivalMark", middle, Vector2.zero, new Vector2(36, 30));
                marks[i].rectTransform.pivot = new Vector2(.5f, 0f);
                marks[i].enabled = false;
            }
            var tags = root.gameObject.AddComponent<RivalTags>();
            Wiring.Set(tags, "race", race);
            Wiring.Set(tags, "takedowns", takedowns);
            Wiring.Set(tags, "canvas", canvas);
            Wiring.Set(tags, "marks", marks);

            var topLeft = new Vector2(0, 1);
            UiArt.Picture("PositionBack", root, "PositionBadge", topLeft, new Vector2(40, -28), new Vector2(310, 150));
            Text place = DrivingSceneBuilder.Label("Position", root, "6TH", 104, Color.white, TextAnchor.MiddleCenter, topLeft, new Vector2(54, -31), new Vector2(290, 140));
            UiArt.Picture("LapBack", root, "Strip", topLeft, new Vector2(40, -188), new Vector2(240, 54));
            Text lap = DrivingSceneBuilder.Label("Lap", root, "LAP 1/3", 40, yellow, TextAnchor.MiddleCenter, topLeft, new Vector2(40, -188), new Vector2(240, 54));
            Image tallyBack = UiArt.Picture("TakedownsBack", root, "Strip", Vector2.one, new Vector2(-40, -36), new Vector2(370, 58));
            Text tally = DrivingSceneBuilder.Label("Takedowns", root, "TAKEDOWNS 0", 38, yellow, TextAnchor.MiddleRight, Vector2.one, new Vector2(-62, -36), new Vector2(330, 58));
            TextBacking bigBack = UiArt.Backing("BigBack", root, "Burst", 216, 1.08f, 100f, 300f, true);
            TextBacking smallBack = UiArt.Backing("SmallBack", root, "Strip", 66, 1f, 110f, 0f, false);
            Text big = DrivingSceneBuilder.Label("BigMessage", root, "", 120, yellow, TextAnchor.MiddleCenter, new Vector2(.5f, .98f), Vector2.zero, new Vector2(1700, 220));
            Text small = DrivingSceneBuilder.Label("SmallMessage", root, "", 48, Color.white, TextAnchor.MiddleCenter, new Vector2(.5f, .74f), Vector2.zero, new Vector2(1700, 90));
            Wiring.Set(bigBack, "target", big);
            Wiring.Set(smallBack, "target", small);

            var panel = new GameObject("Results", typeof(RectTransform)).AddComponent<Image>();
            panel.transform.SetParent(root, false);
            panel.color = new Color(.07f, .07f, .15f, .82f);
            panel.raycastTarget = false;
            panel.rectTransform.anchorMin = new Vector2(0f, .3f);
            panel.rectTransform.anchorMax = new Vector2(1f, .74f);
            panel.rectTransform.offsetMin = panel.rectTransform.offsetMax = Vector2.zero;
            Text results = DrivingSceneBuilder.Label("ResultsText", panel.transform, "", 150, yellow, TextAnchor.MiddleCenter, middle, Vector2.zero, new Vector2(1700, 440));
            panel.gameObject.SetActive(false);

            CanvasGroup Group(string name, params string[] children)
            {
                var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
                rect.SetParent(root, false);
                rect.SetAsFirstSibling();
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                foreach (string child in children) root.Find(child).SetParent(rect, false);
                return rect.gameObject.AddComponent<CanvasGroup>();
            }
            CanvasGroup popups = Group("Popups", "DriftBack", "Drift", "OncomingBack", "Oncoming", "NearMissBack", "NearMiss"),
                driving = Group("Driving", "SpeedDial", "SpeedArc", "Speed", "Unit", "BoostFrame", "Help", "PositionBack", "Position", "LapBack", "Lap");

            var hud = root.gameObject.AddComponent<RaceHud>();
            Wiring.Set(hud, "race", race);
            Wiring.Set(hud, "takedowns", takedowns);
            Wiring.Set(hud, "crashes", crashes);
            Wiring.Set(hud, "position", place);
            Wiring.Set(hud, "lap", lap);
            Wiring.Set(hud, "tally", tally);
            Wiring.Set(hud, "tallyBack", tallyBack);
            Wiring.Set(hud, "big", big);
            Wiring.Set(hud, "small", small);
            Wiring.Set(hud, "results", results);
            Wiring.Set(hud, "resultsPanel", panel.gameObject);
            Wiring.Set(hud, "popups", popups);
            Wiring.Set(hud, "driving", driving);
        }
    }
}
