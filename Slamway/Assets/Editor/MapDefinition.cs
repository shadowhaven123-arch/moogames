using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Everything that makes one map different. Distances are metres round the lap, sides are -1 left and 1 right.
    /// Run Tools/Routes/check_routes.py after changing corners: it finds overlaps.
    /// </summary>
    public class MapDefinition
    {
        public struct Corner
        {
            public Vector2 Point; public float Radius;
            public Corner(float x, float z, float radius) { Point = new Vector2(x, z); Radius = radius; }
        }
        public struct Row { public float Start; public int Count; public float Spacing; public bool Deck; public Row(float start, int count, float spacing, bool deck) { Start = start; Count = count; Spacing = spacing; Deck = deck; } }
        public struct Ledge { public float From, To; public int Side; public float Floor; public Ledge(float from, float to, int side, float floor) { From = from; To = to; Side = side; Floor = floor; } }
        public enum Plant { Leafy, Palm }

        public string Scene, Title, Blurb;
        public Corner[] Corners;
        /// <summary>Distance, road height. Eased between.</summary>
        public Vector2[] Heights;
        public bool HeightsAreShares;
        public Vector3 Hump;                        // centre, length, height
        public float Bank;                          // degrees
        /// <summary>Distance, height of the land. Only where it differs from the road: bridges, cuttings and tunnels.</summary>
        public Vector2[] Land = new Vector2[0];
        public Row[] Pillars = new Row[0];
        public Ledge[] Ledges = new Ledge[0];
        /// <summary>From, to: places with concrete barriers instead of a pavement.</summary>
        public Vector2[] Barriers = new Vector2[0];
        /// <summary>From, to: places with one lane each way. The road eases in and out of them over World.TaperLength.</summary>
        public Vector2[] Squeezes = new Vector2[0];
        /// <summary>From, to, for a railway above the middle of the road.</summary>
        public Vector2 Railway;
        /// <summary>City streets have pavements, side streets and shops. Otherwise it is a highway through open ground.</summary>
        public bool City = true;
        public float SideStreets = 150f;
        public bool Sea;
        public float SeaLevel;
        public Plant Trees;
        /// <summary>Floors in a street-side building, lowest and highest.</summary>
        public Vector2Int Floors = new Vector2Int(4, 9), TallFloors = new Vector2Int(12, 34);
        /// <summary>How common each kind of building is: glass, office, brick, homes.</summary>
        public float[] Mix = { 1, 1, 1, 1 };
        public bool Pastel;
        public int Seed = 1;
        public LightLook Day, Night;

        /// <summary>Metres of land below normal, as a target height, or null for normal land.</summary>
        public System.Func<float, float, float, float> Shape = (x, z, land) => land;
        public System.Func<float, float, bool> IsBeach = (x, z) => false;
        /// <summary>Places to keep clear of buildings, for the view.</summary>
        public System.Func<float, float, bool> Open = (x, z) => false;

        // ------------------------------------------------ light
        static Color C(string hex, float power = 1f) { ColorUtility.TryParseHtmlString("#" + hex, out Color c); c = c.linear * power; c.a = 1f; return c.gamma; }

        static LightLook ClearDay(float height, float turn, string sun, float power, string zenith, string horizon, float clouds) => new LightLook
        {
            sunColour = C(sun), sunPower = power, sunAngles = new Vector2(height, turn), shadowStrength = 1f,
            zenith = C(zenith), horizon = C(horizon), cloudLight = C("FFFFFF"), cloudShade = C("8E99A8"), clouds = clouds, stars = 0f,
            // Kept well below the sun, or shade and shadows wash out.
            ambientSky = C(horizon, 1.65f), ambientSide = C(horizon, 1.05f), ambientGround = C("8A8070", .95f),
            fogDensity = .00075f, exposure = .78f, lit = false, wet = false
        };

        static LightLook CityNight(string zenith, string horizon, string moon, bool wet, float fog) => new LightLook
        {
            sunColour = C(moon), sunPower = .22f, sunAngles = new Vector2(48f, 215f), shadowStrength = .8f,
            zenith = C(zenith), horizon = C(horizon), cloudLight = C(horizon, .9f), cloudShade = C(zenith, 1.2f), clouds = .45f, stars = .8f,
            ambientSky = C("3B4766", 1.35f), ambientSide = C("4A4348", 1.35f), ambientGround = C("332C28", 1.35f),
            fogDensity = fog, exposure = .75f, lit = true, wet = wet
        };

        // ------------------------------------------------ the maps
        public static MapDefinition[] All() => new[] { Meridian(), Saltwind(), Cinder(), Homestretch() };

        static MapDefinition Meridian() => new MapDefinition
        {
            Scene = "MeridianCity", Title = "MERIDIAN CITY", Blurb = "Skyscraper canyons, a flyover and a tunnel",
            Corners = new[] { new Corner(0, -380, 110), new Corner(0, 100, 400), new Corner(70, 480, 400), new Corner(70, 850, 110), new Corner(480, 850, 110), new Corner(480, 230, 115),
                new Corner(120, 230, 350), new Corner(-180, 300, 350), new Corner(-450, 300, 115), new Corner(-450, -380, 110) },
            Heights = new[] { V(0, 0), V(1556, 0), V(1668, -8), V(1786, -8), V(1898, 0), V(2136, 0), V(2300, 9.5f), V(2560, 9.5f), V(2726, 0), V(3040, 0), V(3220, 5), V(3450, 0) },
            Land = new[] { V(1550, 0), V(1904, 0), V(2130, 0), V(2732, 0) },
            // The first pair holds up the flyover where the route crosses itself.
            Pillars = new[] { new Row(511, 2, 24, false), new Row(3270, 4, 16, true) },
            Barriers = new[] { new Vector2(600, 690), new Vector2(3680, 3860) },
            // A tight street between the towers, and the flyover.
            Squeezes = new[] { new Vector2(640, 900), new Vector2(2215, 2555) },
            Floors = new Vector2Int(7, 22), TallFloors = new Vector2Int(24, 62), Mix = new[] { 3f, 3f, 1f, .4f }, Seed = 5, SideStreets = 135f,
            Day = ClearDay(52, 152, "FFF1DC", 2.6f, "2F62A8", "B4C6D4", .42f), Night = CityNight("05070F", "3A2A2C", "9DB4E8", true, .0011f)
        };

        static MapDefinition Saltwind() => new MapDefinition
        {
            Scene = "SaltwindBay", Title = "SALTWIND BAY", Blurb = "Beachfront hotels, a harbour bridge and no guard rails",
            Corners = new[] { new Corner(0, -450, 120), new Corner(20, 0, 500), new Corner(90, 420, 300), new Corner(40, 800, 250), new Corner(-60, 1050, 110), new Corner(-480, 1050, 110),
                new Corner(-480, 600, 115), new Corner(-900, 600, 110), new Corner(-900, -50, 120), new Corner(-480, -50, 110), new Corner(-480, -450, 110) },
            Heights = new[] { V(0, 3.5f), V(520, 3.5f), V(780, 11), V(1090, 11), V(1330, 4), V(1500, 4), V(1690, 15), V(1860, 15), V(2085, 5), V(2660, 5), V(2795, 15), V(2955, 15), V(3068, 5), V(4414, 3.5f) },
            Land = new[] { V(2655, 5), V(2700, 5), V(3030, 5), V(3070, 5) },
            Pillars = new[] { new Row(1590, 4, 16, true), new Row(2330, 4, 16, true), new Row(4060, 4, 16, true) },
            Ledges = new[] { new Ledge(830, 1070, 1, -5), new Ledge(3300, 3425, 1, -5) },
            Barriers = new[] { new Vector2(2300, 2460) },
            Squeezes = new[] { new Vector2(420, 640) },
            Sea = true, SeaLevel = 0f, Trees = Plant.Palm, Pastel = true, Floors = new Vector2Int(3, 9), TallFloors = new Vector2Int(9, 24), Mix = new[] { .6f, 1f, .3f, 4f }, Seed = 9, SideStreets = 145f,
            Shape = (x, z, land) =>
            {
                float coast = Coast(z), y = land;
                if (x > coast) y = Mathf.Lerp(land - .25f, -5f, Mathf.SmoothStep(0f, 1f, (x - coast) / 95f));
                if (x < -700f && z > 185f && z < 345f) y = -6f;
                if (x < -1130f) y = -6f;
                return y;
            },
            IsBeach = (x, z) => x > Coast(z) + 1f,
            Open = (x, z) => x > Coast(z) - 26f && z > -330f && z < 960f,
            Day = ClearDay(17, 238, "FFC98E", 2.9f, "3A6BAA", "E6C3A0", .5f), Night = CityNight("060A18", "22304A", "B4C8F5", false, .0009f)
        };

        static float Coast(float z)
        {
            // Follows the boulevard, a promenade's width away.
            float[] at = { -900, -450, 0, 420, 800, 1050, 1300 }, x = { 30, 24, 46, 114, 66, 40, 60 };
            for (int i = 0; i < at.Length - 1; i++) if (z < at[i + 1]) return Mathf.Lerp(x[i], x[i + 1], (z - at[i]) / (at[i + 1] - at[i]));
            return x[x.Length - 1];
        }

        static MapDefinition Cinder() => new MapDefinition
        {
            Scene = "CinderHeights", Title = "CINDER HEIGHTS", Blurb = "Steep brick streets that throw you in the air",
            Corners = new[] { new Corner(0, -480, 110), new Corner(0, 500, 110), new Corner(300, 500, 115), new Corner(300, 900, 110), new Corner(760, 900, 110), new Corner(760, 420, 105),
                new Corner(1120, 420, 110), new Corner(1120, -60, 120), new Corner(620, -60, 115), new Corner(620, -480, 110) },
            Heights = new[] { V(0, 0), V(130, 0), V(250, 10), V(330, 10), V(450, 20), V(540, 20), V(660, 30), V(1200, 30), V(1330, 39), V(1550, 39), V(1965, 39), V(2085, 28), V(2110, 28), V(2205, 23),
                V(2720, 23), V(2850, 12), V(3600, 12), V(3730, 4), V(3965, 4), V(4060, 0), V(4521, 0) },
            Land = new[] { V(3138, 12), V(3215, 27), V(3330, 27), V(3398, 12) },
            Pillars = new[] { new Row(1640, 4, 16, true), new Row(2420, 4, 16, true), new Row(4085, 10, 24, false) },
            Railway = new Vector2(4020, 4350),
            Ledges = new[] { new Ledge(1560, 1730, -1, 18) },
            Squeezes = new[] { new Vector2(340, 610) },
            Floors = new Vector2Int(3, 7), TallFloors = new Vector2Int(8, 20), Mix = new[] { .3f, .8f, 5f, .6f }, Seed = 21, SideStreets = 120f,
            Day = Overcast(), Night = CityNight("070A12", "33302F", "A8B8D8", true, .0016f)
        };

        static LightLook Overcast()
        {
            LightLook look = ClearDay(50, 118, "F3ECE2", 1.7f, "7F8D9C", "BFC6CA", .95f);
            look.cloudShade = C("7C8791"); look.cloudLight = C("D5DADC"); look.fogDensity = .0013f; look.wet = true; look.shadowStrength = .85f; look.exposure = .8f;
            return look;
        }

        /// <summary>The first track. Tests rely on its exact layout, so only its looks have changed.</summary>
        static MapDefinition Homestretch() => new MapDefinition
        {
            Scene = "DrivingTest", Title = "HOMESTRETCH", Blurb = "The original highway, fast and open",
            Corners = new[] { new Corner(0, 0, 160), new Corner(0, 900, 190), new Corner(350, 1150, 150), new Corner(700, 900, 105),
                new Corner(520, 560, 135), new Corner(800, 250, 115), new Corner(620, -150, 130), new Corner(200, -250, 180) },
            HeightsAreShares = true,
            Heights = new[] { V(0, 0), V(.21f, 0), V(.34f, 18), V(.42f, 18), V(.56f, 3), V(.69f, 12), V(.90f, 0), V(1, 0) },
            Hump = new Vector3(460f, 130f, 4f), Bank = 5f, City = false,
            Pillars = new[] { new Row(620, 4, 16, true), new Row(1015, 4, 16, true), new Row(2200, 4, 16, true), new Row(2975, 4, 16, true) },
            Ledges = new[] { new Ledge(1410, 1515, 1, -7), new Ledge(1410, 1515, -1, -7), new Ledge(2530, 2680, 1, -7) },
            Sea = true, SeaLevel = -3.2f, Floors = new Vector2Int(5, 12), TallFloors = new Vector2Int(10, 38), Mix = new[] { 2f, 2f, 1f, 2f }, Seed = 7,
            Day = ClearDay(36, 130, "FFF3E0", 2.7f, "2E63AE", "BDD0DC", .35f), Night = CityNight("060914", "2C2B38", "A6BCEB", false, .0010f)
        };

        static Vector2 V(float a, float b) => new Vector2(a, b);
    }
}
