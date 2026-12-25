using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>
    /// Things to smash on the pavements and along the shortcuts, roadworks where the road narrows, and the boards that
    /// give takedown zones away early. Run before PlantBuilder, which leaves room for the boards.
    /// </summary>
    public class BreakableBuilder
    {
        // ------------------------------------------------ settings
        const string Model = "Assets/Art/Models/Props/Breakables.fbx";
        const float NearestGroup = 45f, FurthestGroup = 95f, HideBelow = .0085f, HideBoardBelow = .006f;
        const float BoardAhead = 175f, ChevronAhead = 65f, RoadworksAhead = 170f;
        /// <summary>Name, how far it flies, what it sounds like.</summary>
        static readonly (string Name, float Toss, BreakSound Sound)[] Kinds =
        {
            ("Cone", 1.1f, BreakSound.Plastic), ("DrumBlue", .7f, BreakSound.Metal), ("DrumRed", .7f, BreakSound.Metal), ("WheelieBin", .75f, BreakSound.Plastic),
            ("Crate", .9f, BreakSound.Wood), ("Pallets", .6f, BreakSound.Wood), ("Hoarding", .8f, BreakSound.Wood), ("Board", .85f, BreakSound.Metal),
            ("CafeTable", .85f, BreakSound.Metal), ("CafeChair", 1f, BreakSound.Metal), ("NewsBox", .7f, BreakSound.Metal), ("Bags", .7f, BreakSound.Soft),
            ("Carton", 1.1f, BreakSound.Soft), ("StallRed", .8f, BreakSound.Wood), ("StallGreen", .8f, BreakSound.Wood)
        };
        enum Group { Bins, Cafe, News, Yard, Stall, Works }
        // ------------------------------------------------

        readonly World w;
        readonly MapDefinition map;
        // Its own dice, so adding a cone never moves a building.
        readonly System.Random dice;
        readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        readonly Dictionary<string, int> kinds = new Dictionary<string, int>();
        Material body, beacon;
        Transform holder;
        BreakableField field;
        public int Made { get; private set; }
        public int Boards { get; private set; }

        public BreakableBuilder(World world) { w = world; map = w.Map; dice = new System.Random(map.Seed + 77); }

        float Range(float a, float b) => Mathf.Lerp(a, b, (float)dice.NextDouble());
        bool Chance(float share) => dice.NextDouble() < share;

        public void Build()
        {
            if (!map.Kit) return;
            Load();
            holder = new GameObject("Breakables").transform;
            holder.SetParent(w.Root, false);
            field = holder.gameObject.AddComponent<BreakableField>();
            Fill();
            foreach (Vector2 s in map.Squeezes) Roadworks(s);
            foreach (int side in new[] { -1, 1 }) Pavement(side);
            foreach (BranchLayout b in w.Branches) if (!b.Map.Detour) Shortcut(b);
            foreach (MapDefinition.Zone z in map.Zones) Mark(z);
            Wiring.Set(holder.gameObject.AddComponent<WarningBeacons>(), "beacon", beacon);
            Debug.Log($"[Slamway] {map.Scene}: {Made} breakable things, {Boards} zone boards");
        }

        /// <summary>The race only exists once the rest of the scene is built.</summary>
        public void Connect()
        {
            if (!field) return;
            var race = Object.FindAnyObjectByType<RaceManager>();
            Wiring.Set(field, "race", race);
            Wiring.Set(field, "pool", race.GetComponent<SoundPool>());
        }

        // ------------------------------------------------ models
        void Load()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            if (!importer) throw new FileNotFoundException("Run Tools/Blender/make_breakables.py first", Model);
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None || !importer.generateMeshLods)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.importNormals = ModelImporterNormals.Import;
                importer.animationType = ModelImporterAnimationType.None;
                importer.importCameras = importer.importLights = false;
                importer.generateMeshLods = true;
                importer.SaveAndReimport();
            }
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(Model)) if (o is Mesh mesh) meshes[mesh.name] = mesh;
            body = Surfaces.Make("Breakables", "Breakables", 0f, "#FFFFFF", 1f, 1f, true);
            beacon = Surfaces.Plain("WarningBeacon", "#B8540A", 0f, .75f, new Color(3.2f, 1.1f, .05f));
        }

        Mesh Shape(string name)
        {
            if (!meshes.TryGetValue(name, out Mesh mesh)) throw new System.Exception(Model + " has no mesh called " + name);
            return mesh;
        }

        void Fill()
        {
            var made = new SerializedObject(field);
            SerializedProperty list = made.FindProperty("kinds");
            list.arraySize = Kinds.Length;
            for (int i = 0; i < Kinds.Length; i++)
            {
                kinds[Kinds[i].Name] = i;
                var pieces = new List<Mesh>();
                while (meshes.TryGetValue(Kinds[i].Name + "_p" + pieces.Count, out Mesh piece)) pieces.Add(piece);
                if (pieces.Count == 0) pieces.Add(Shape(Kinds[i].Name));
                SerializedProperty kind = list.GetArrayElementAtIndex(i), shapes = kind.FindPropertyRelative("pieces");
                kind.FindPropertyRelative("name").stringValue = Kinds[i].Name;
                kind.FindPropertyRelative("toss").floatValue = Kinds[i].Toss;
                kind.FindPropertyRelative("sound").enumValueIndex = (int)Kinds[i].Sound;
                shapes.arraySize = pieces.Count;
                for (int k = 0; k < pieces.Count; k++) shapes.GetArrayElementAtIndex(k).objectReferenceValue = pieces[k];
            }
            made.ApplyModifiedPropertiesWithoutUndo();
            Wiring.Set(field, "body", body);
            Wiring.Set(field, "beacon", beacon);
            Wiring.Set(field, "thumps", Clips("Thump", 5));
            Wiring.Set(field, "cracks", Clips("Crack", 6));
            Wiring.Set(field, "crumples", Clips("Crumple", 10));
            Wiring.Set(field, "debris", Clips("Debris", 4));
        }

        static Object[] Clips(string name, int count)
        {
            var clips = new Object[count];
            for (int i = 0; i < count; i++) clips[i] = PlayerCarBuilder.Clip(name + (i + 1));
            return clips;
        }

        GameObject Show(string name, Vector3 at, Quaternion turn, float hide)
        {
            Mesh mesh = Shape(name);
            var go = new GameObject(name) { layer = LiveReflections.HiddenLayer };
            go.transform.SetParent(holder, false);
            go.transform.SetPositionAndRotation(at, turn);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var look = go.AddComponent<MeshRenderer>();
            look.sharedMaterials = mesh.subMeshCount > 1 ? new[] { body, beacon } : new[] { body };
            if (mesh.bounds.size.y < 1.25f) look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var far = go.AddComponent<LODGroup>();
            far.SetLODs(new[] { new LOD(hide, new Renderer[] { look }) });
            far.RecalculateBounds();
            return go;
        }

        /// <summary>One thing to break: a picture with a trigger box, which cars pass through without feeling.</summary>
        void Put(string name, Vector3 at, Quaternion turn)
        {
            if (UnderTheStack(at)) return;
            GameObject go = Show(name, at, turn, HideBelow);
            var box = go.AddComponent<BoxCollider>();
            Bounds shape = go.GetComponent<MeshFilter>().sharedMesh.bounds;
            box.center = shape.center;
            box.size = shape.size;
            box.isTrigger = true;
            var thing = go.AddComponent<Breakable>();
            Wiring.Set(thing, "field", field);
            Wiring.Set(thing, "kind", kinds[name]);
            Made++;
        }

        /// <summary>Where the chimney comes down has rubble of its own.</summary>
        bool UnderTheStack(Vector3 p)
        {
            if (map.Stack.w <= 0f) return false;
            float turn = map.Stack.z * Mathf.Deg2Rad;
            Vector2 way = new Vector2(Mathf.Sin(turn), Mathf.Cos(turn)), d = new Vector2(p.x - map.Stack.x, p.z - map.Stack.y);
            float along = Vector2.Dot(d, way);
            return along > -12f && along < map.Stack.w + 12f && Mathf.Abs(d.x * way.y - d.y * way.x) < 14f;
        }

        // ------------------------------------------------ pavements
        /// <summary>Level pavement with nothing opening off it.</summary>
        bool Clear(int i, int side, float extra = 2f) =>
            w.WalkAt(i, side) > 3.1f && Mathf.Abs(w.Rise(i)) < .25f && !w.Mouth(i, side, extra) && !w.Opens(i, side, extra + 1f) && !w.Ledge(i, side, 8f);

        bool Clear(float from, float to, int side)
        {
            for (float at = from; at <= to + .1f; at += w.Step) if (!Clear(w.Index(at), side)) return false;
            return true;
        }

        /// <summary>A place on the pavement: metres along the lap, and in from the railings. Turned to face the road.</summary>
        void OnWalk(string name, float at, int side, float inward, float yaw = 0f)
        {
            int i = w.Index(at);
            if (!Clear(i, side, 1f)) return;
            // Between samples, so a run of cones is evenly spaced.
            Vector3 p = w.Point(i) + w.Right(i) * (side * (w.WallAt(i, side) - inward)) + w.Forward(i) * Mathf.Clamp(at - i * w.Step, -w.Step, w.Step) + Vector3.up * World.Kerb;
            Put(name, p, Quaternion.LookRotation(-w.FlatRight(i) * side) * Quaternion.Euler(0f, yaw, 0f));
        }
        /// <summary>Yaw that turns something from facing the road to facing the cars coming up it.</summary>
        static float ToDrivers(int side) => side > 0 ? -90f : 90f;

        void Pavement(int side)
        {
            for (float at = RaceBuilder.StartLine + 35f; at < w.Road.Length - 25f; at += Range(NearestGroup, FurthestGroup))
            {
                bool works = false;
                foreach (Vector2 s in map.Squeezes) works |= at > s.x - RoadworksAhead - 15f && at < s.x + 10f;
                if (works) continue;
                Group group = Pick(w.DistrictAt(at).Name);
                float length = group == Group.Works ? 15f : group == Group.Cafe ? 8f : 6f;
                // Slide along a little to find room.
                float start = at;
                while (start < at + 24f && !Clear(start - 2f, start + length + 2f, side)) start += 4f;
                if (start >= at + 24f) continue;
                // Tall things would hide a bus shelter or a zone board behind them.
                if ((group == Group.Stall || group == Group.Works) && Taken(start, start + length, side)) group = Group.News;
                Lay(group, start, side);
                at = start + length;
            }
        }

        bool Taken(float from, float to, int side)
        {
            for (float at = from; at <= to; at += w.Step) if (w.Busy.Contains((w.Index(at), side))) return true;
            return false;
        }

        Group Pick(string district)
        {
            Group One(params (Group Group, float Share)[] shares)
            {
                float roll = Range(0f, 1f);
                foreach (var s in shares) if ((roll -= s.Share) <= 0f) return s.Group;
                return shares[0].Group;
            }
            switch (district)
            {
                case "Finance Avenue": return One((Group.News, .4f), (Group.Cafe, .3f), (Group.Works, .3f));
                case "Rail Yards": return One((Group.Yard, .65f), (Group.Works, .35f));
                case "The Stacks": return One((Group.Yard, .7f), (Group.Works, .15f), (Group.Bins, .15f));
                case "Old Town": return One((Group.Bins, .6f), (Group.Stall, .3f), (Group.News, .1f));
                case "Exchange Square": return One((Group.Cafe, .6f), (Group.News, .25f), (Group.Stall, .15f));
                default: return One((Group.Bins, .45f), (Group.News, .25f), (Group.Works, .3f));
            }
        }

        void Lay(Group group, float at, int side)
        {
            float Off() => Range(-9f, 9f);
            switch (group)
            {
                case Group.Bins:
                    int bins = dice.Next(2, 4);
                    for (int k = 0; k < bins; k++) OnWalk("WheelieBin", at + k * .78f, side, .62f, Off());
                    OnWalk("Bags", at + bins * .78f + .55f, side, .75f, Range(0f, 360f));
                    if (Chance(.6f)) OnWalk("Carton", at + bins * .78f + 1.7f, side, .6f, Range(0f, 360f));
                    if (Chance(.35f)) OnWalk("Bags", at - 1.3f, side, .8f, Range(0f, 360f));
                    break;
                case Group.Cafe:
                    int tables = dice.Next(2, 5);
                    for (int k = 0; k < tables; k++)
                    {
                        float x = at + k * 2.2f, inward = 1.25f + (k % 2) * .5f;
                        OnWalk("CafeTable", x, side, inward);
                        // Chairs face the table: one from each side along the pavement.
                        OnWalk("CafeChair", x + .72f, side, inward + Range(-.1f, .1f), ToDrivers(side) + Off());
                        OnWalk("CafeChair", x - .72f, side, inward + Range(-.1f, .1f), -ToDrivers(side) + Off());
                    }
                    break;
                case Group.News:
                    OnWalk("NewsBox", at, side, .5f, Off() * .4f);
                    if (Chance(.6f)) OnWalk("NewsBox", at + .62f, side, .5f, Off() * .4f);
                    if (Chance(.5f)) OnWalk("Bags", at + 2.1f, side, .75f, Range(0f, 360f));
                    break;
                case Group.Yard:
                    OnWalk("Pallets", at, side, .85f, Off());
                    OnWalk("Crate", at + 1.7f, side, .9f, Off());
                    if (Chance(.6f)) OnWalk("Crate", at + 3f, side, 1.05f, Off() * 2f);
                    int drums = dice.Next(2, 5);
                    for (int k = 0; k < drums; k++) OnWalk(Chance(.6f) ? "DrumRed" : "DrumBlue", at + 4.2f + k * .64f, side, .6f + (k % 2) * .5f, Range(0f, 360f));
                    break;
                case Group.Stall:
                    OnWalk(Chance(.5f) ? "StallRed" : "StallGreen", at + 1f, side, .85f);
                    OnWalk("Carton", at + 2.7f, side, .7f, Range(0f, 360f));
                    OnWalk("Carton", at + 3.3f, side, .95f, Range(0f, 360f));
                    break;
                default:
                    OnWalk("Board", at, side, 1.6f, ToDrivers(side) + Off() * .5f);
                    for (int k = 0; k < 4; k++) OnWalk("Hoarding", at + 2.4f + k * 2.44f, side, 1.05f);
                    for (int k = 0; k < 5; k++) OnWalk("Cone", at + 1.4f + k * 2.6f, side, 2.55f, Range(0f, 90f));
                    break;
            }
        }

        // ------------------------------------------------ where the road narrows
        void Roadworks(Vector2 squeeze)
        {
            float from = squeeze.x - RoadworksAhead, to = squeeze.x;
            foreach (int side in new[] { -1, 1 })
            {
                int boards = 0;
                for (float at = from; at < to; at += 5f)
                {
                    int i = w.Index(at);
                    if (!Clear(i, side)) continue;
                    // The line of cones closes in with the kerb, just off the road.
                    OnWalk("Cone", at, side, w.WalkAt(i, side) - .5f, Range(0f, 90f));
                    if (boards++ % 7 == 0) OnWalk("Board", at + 1.5f, side, 1.75f, ToDrivers(side));
                    else if (boards % 7 == 4 && Clear(at, at + 5f, side) && !Taken(at, at + 5f, side))
                        for (int k = 0; k < 2; k++) OnWalk("Hoarding", at + k * 2.44f, side, 1f);
                    else if (boards % 7 == 6) OnWalk(Chance(.5f) ? "Pallets" : "DrumRed", at, side, .9f, Range(-10f, 10f));
                }
            }
        }

        // ------------------------------------------------ shortcuts
        void Shortcut(BranchLayout b)
        {
            int side = 1, last = b.Points.Length - 1;
            float next = 0f, step = b.Length / last;
            bool Inside(int i, int s) => !w.OnMain(b.Points[b.Clamp(i)] + b.Rights[b.Clamp(i)] * (s * (b.Widths[b.Clamp(i)] + .6f)), 1f);
            void At(string name, int i, float along, float width, float yaw)
            {
                // Hard against the wall. The middle stays open.
                Vector3 p = b.Points[i] + b.Rights[i] * (side * (b.Widths[i] - width)) + b.Forward(i) * along;
                Put(name, p, Quaternion.LookRotation(-b.Rights[i] * side) * Quaternion.Euler(0f, yaw, 0f));
            }
            for (int i = 10; i < last - 10; i++)
            {
                if ((next -= step) > 0f) continue;
                if (!Inside(i - 2, 1) || !Inside(i + 2, 1) || !Inside(i - 2, -1) || !Inside(i + 2, -1)) continue;
                next = Range(12f, 22f);
                side = -side;
                float roll = Range(0f, 1f);
                if (b.Map.Look == MapDefinition.Way.Arcade)
                {
                    if (roll < .45f) { At(Chance(.5f) ? "StallRed" : "StallGreen", i, 0f, .72f, 0f); At("Carton", i, 1.7f, .4f, Range(0f, 360f)); }
                    else if (roll < .75f) { At("Carton", i, 0f, .4f, Range(0f, 360f)); At("Carton", i, .7f, .42f, Range(0f, 360f)); At("Bags", i, 1.8f, .6f, Range(-20f, 20f)); }
                    else { At("WheelieBin", i, 0f, .5f, Range(-8f, 8f)); At("WheelieBin", i, .75f, .5f, Range(-8f, 8f)); }
                }
                else if (roll < .4f) { At("Crate", i, 0f, .66f, Range(-6f, 6f)); At("DrumBlue", i, 1.1f, .4f, 0f); At("DrumRed", i, 1.75f, .42f, 90f); }
                else if (roll < .7f) { At("Pallets", i, 0f, .6f, Range(-4f, 4f)); At("Pallets", i, 1.5f, .6f, Range(-4f, 4f)); }
                else for (int k = 0; k < 4; k++) At(Chance(.5f) ? "DrumBlue" : "DrumRed", i, k * .66f, .4f, Range(0f, 360f));
            }
        }

        // ------------------------------------------------ takedown zones
        void Mark(MapDefinition.Zone zone)
        {
            foreach (int side in new[] { -1, 1 })
            {
                Board("ZoneMarker", zone.From - BoardAhead, side, .62f, 24f);
                Board("ZoneChevron", zone.From - ChevronAhead, side, 1.05f, 9f);
            }
        }

        /// <summary>Stands a board behind the railings near a place, facing the cars coming up to it, and keeps trees out of its way.</summary>
        void Board(string name, float want, int side, float behind, float view)
        {
            for (int k = 0; k < 40; k++)
            {
                // Tries the exact place first, then further each way.
                int i = w.Index(want + (k % 2 == 0 ? -1 : 1) * ((k + 1) / 2) * w.Step);
                int lamp = ((i - 4) % 10 + 10) % 10;
                if (lamp < 2 || lamp > 8 || Mathf.Abs(w.Rise(i)) > .3f || w.Mouth(i, side, 2f) || w.Opens(i, side, 2f) || w.Ledge(i, side, 8f) || w.Busy.Contains((i, side))) continue;
                Vector3 p = w.Point(i) + w.FlatRight(i) * (side * (w.WallAt(i, side) + behind));
                Quaternion turn = Quaternion.LookRotation(-w.Forward(i));
                // The arm has to reach over the road, whichever side this is.
                if (name == "ZoneMarker" && Vector3.Dot(turn * Shape(name).bounds.center, w.FlatRight(i)) * side > 0f) name = "ZoneMarkerOther";
                Show(name, p, turn, HideBoardBelow);
                for (int n = -Mathf.CeilToInt(view / w.Step); n <= 1; n++) w.Busy.Add((w.Wrap(i + n), side));
                Boards++;
                return;
            }
            Debug.LogWarning($"[Slamway] No room for a {name} at {want:F0} m, side {side}");
        }
    }
}
