using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Slamway.EditorTools
{
    /// <summary>Puts up the chimney that can be brought down, shuts the detour behind hoardings, and wires it all to the race. Runs after RaceBuilder.</summary>
    public class StackBuilder
    {
        // ------------------------------------------------ settings
        const string Models = "Assets/Art/Models/Stack/";
        const float HideBelow = .012f, WallHeight = 6f, Plate = 4f;
        const int PlatesTogether = 4, Pieces = 8;
        /// <summary>The turbine hall over the detour: lap distances of its walls, and of the last bare frame.</summary>
        const float HallFrom = 2058f, HallTo = 2132f, FramesTo = 2235f, Bay = 10f, HallHalf = 12.1f;
        /// <summary>Lap distances of the posts with beacons and sirens, inside or just before the zone.</summary>
        static readonly float[] Posts = { 1640f, 1728f, 1812f };
        // ------------------------------------------------
        readonly World w;
        readonly BranchLayout way;
        readonly int route;
        readonly Transform root;
        readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();

        public static void Build(World w, GameObject car)
        {
            if (w.Map.StackZone.y > 0f) new StackBuilder(w).Make(car);
        }

        StackBuilder(World world)
        {
            w = world;
            route = Array.FindIndex(w.Branches, b => b.Map.Detour) + 1;
            if (route == 0) throw new Exception(w.Map.Scene + " has a stack but no detour");
            way = w.Branches[route - 1];
            root = new GameObject("Stack").transform;
        }

        // ------------------------------------------------ looks
        static Material Brick
        {
            get
            {
                Material m = Surfaces.Make("StackBrick", "SootBrick", 4f);
                // One sheet of soot and streaks over the whole shaft. The UVs are metres round and metres up, and the shader has already divided them by the brick's 4.
                m.SetTexture("_DetailAlbedoMap", Surfaces.Texture("StackGrime_M"));
                m.SetTextureScale("_DetailAlbedoMap", new Vector2(4f / 28f, 4f / 96f));
                m.SetFloat("_DetailAlbedoMapScale", 1f);
                m.EnableKeyword("_DETAIL_MULX2");
                EditorUtility.SetDirty(m);
                return m;
            }
        }

        static Material Slot(string slot) => slot switch
        {
            "stack" => Brick,
            "brick" => Surfaces.Make("SootBrick", "SootBrick", 4f),
            "kit" => Surfaces.Make("StackKit", "StackKit", 0f),
            "rubble" => Surfaces.Make("StackRubble", "StackRubble", 0f),
            "arrow" => Surfaces.TurnArrow,
            "red" => Surfaces.RedLight,
            "amber" => Surfaces.Plain("BeaconDark", "#6A3405", 0f, .8f),
            "dark" => Surfaces.Black,
            _ => throw new Exception("Unknown material slot " + slot)
        };
        static Material BeaconLit => Surfaces.Plain("BeaconLit", "#FF8A10", 0f, .8f, new Color(9f, 3.2f, .15f));

        GameObject Model(string name)
        {
            if (models.TryGetValue(name, out GameObject model)) return model;
            string path = Models + name + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            if (!importer) throw new FileNotFoundException("Run Tools/Blender/make_stack.py first", path);
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (string slot in new[] { "stack", "brick", "kit", "rubble", "arrow", "red", "amber", "dark" })
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), Slot(slot));
            importer.importNormals = ModelImporterNormals.Import;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = importer.importLights = false;
            importer.isReadable = true;
            importer.generateMeshLods = true;
            importer.SaveAndReimport();
            return models[name] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        /// <summary>One model in the scene, under a parent and placed relative to it.</summary>
        GameObject Put(string name, Transform parent, Vector3 at, Quaternion turn, bool small = false)
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.localPosition = at;
            holder.transform.localRotation = turn;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Model(name), holder.transform);
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers) CarModelImporter.Check(r.transform);
            if (!small) return holder;
            var far = holder.AddComponent<LODGroup>();
            far.SetLODs(new[] { new LOD(HideBelow, renderers) });
            far.RecalculateBounds();
            foreach (Renderer r in renderers) r.gameObject.layer = LiveReflections.HiddenLayer;
            return holder;
        }

        static Transform Holder(string name, Transform parent)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        static BoxCollider Wall(Transform parent, Vector3 at, Quaternion turn, Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Wall") { layer = PlayerCarBuilder.WallLayer };
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, turn);
            var box = go.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            return box;
        }

        // ------------------------------------------------ all of it
        void Make(GameObject car)
        {
            Vector4 s = w.Map.Stack;
            var foot = new Vector3(s.x, 0f, s.y);
            Quaternion fall = Quaternion.Euler(0f, s.z, 0f);
            // Level with the road it lands on.
            foot.y = w.Point(w.Nearest(foot + fall * Vector3.forward * 46f, out _)).y;
            root.SetPositionAndRotation(foot, fall);

            StackMotion motion = Shaft();
            var walls = new List<Object>();
            const int parts = 6;
            float length = (StackCrusher.To - StackCrusher.From) / parts;
            for (int i = 0; i < parts; i++)
                walls.Add(Wall(root, root.TransformPoint(0f, 0f, StackCrusher.From + length * (i + .5f)), fall, Vector3.up * 3f, new Vector3(StackCrusher.Half * 2f, 8f, length)));

            RaceManager race = Object.FindAnyObjectByType<RaceManager>();
            var takedowns = race.GetComponent<TakedownSystem>();
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            var crusher = root.gameObject.AddComponent<StackCrusher>();
            Wiring.Set(crusher, "motion", motion);
            Wiring.Set(crusher, "race", race);
            Wiring.Set(crusher, "takedowns", takedowns);
            Wiring.Set(crusher, "traffic", traffic);
            Wiring.Set(crusher, "walls", walls.ToArray());

            Hall();
            (RoadBlocker[] entry, RoadBlocker[] exit) = Blockers();
            var stack = root.gameObject.AddComponent<StackFall>();
            Wiring.Set(stack, "gates", Gates());
            Range(stack, "zone", w.Map.StackZone);
            Wiring.Set(stack, "entry", entry);
            Wiring.Set(stack, "exit", exit);
            Wiring.Set(stack, "track", w.Path);
            Wiring.Set(stack, "race", race);
            Wiring.Set(stack, "takedowns", takedowns);
            Wiring.Set(stack, "traffic", traffic);
            Wiring.Set(stack, "chase", Object.FindAnyObjectByType<ChaseCamera>());
            Wiring.Set(stack, "motion", motion);
            Wiring.Set(stack, "crusher", crusher);
            Wiring.Set(stack, "warning", Warning());
            Wiring.Set(stack, "prompt", Prompt());
            Wiring.Set(stack, "route", route);
            Wiring.Set(stack, "crackDust", Cloud("CrackDust", new Vector3(0f, 3f, 1f), new Vector3(7f, 3f, 7f), 14, 0f, new Vector2(3f, 6f), new Vector2(1.2f, 2.6f), 5f, .6f));
            Wiring.Set(stack, "trailDust", Cloud("TrailDust", new Vector3(0f, 3f, 1f), new Vector3(6f, 2f, 6f), 0, 12f, new Vector2(3f, 5f), new Vector2(1f, 2f), 4f, .45f));
            Wiring.Set(stack, "landDust", Cloud("LandDust", new Vector3(0f, 1.5f, 53f), new Vector3(9f, 2f, 88f), 64, 0f, new Vector2(6f, 11f), new Vector2(2f, 4.2f), 11f, .6f));
            var voice = new GameObject("StackSound").AddComponent<AudioSource>();
            voice.transform.SetParent(root, false);
            voice.transform.localPosition = new Vector3(0f, 12f, 40f);
            Sound(voice, .5f, 120f, 900f);
            Wiring.Set(stack, "voice", voice);
            Wiring.Set(stack, "groan", PlayerCarBuilder.Clip("StackGroan"));
            Wiring.Set(stack, "landing", PlayerCarBuilder.Clip("StackLand"));

            w.Path.Branches[route - 1].hidden = true;
            EditorUtility.SetDirty(w.Path);
        }

        static void Range(Object target, string field, Vector2 value)
        {
            var serialized = new SerializedObject(target);
            serialized.FindProperty(field).vector2Value = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Sound(AudioSource source, float space, float near, float far)
        {
            source.playOnAwake = false;
            source.outputAudioMixerGroup = MixerBuilder.Group("Effects");
            source.spatialBlend = space;
            source.minDistance = near;
            source.maxDistance = far;
            source.dopplerLevel = .5f;
        }

        StackMotion Shaft()
        {
            var motion = root.gameObject.AddComponent<StackMotion>();
            Wiring.Set(motion, "standing", Put("StackStanding", root, Vector3.zero, Quaternion.identity));
            Wiring.Set(motion, "stump", Put("StackStump", root, Vector3.zero, Quaternion.identity));
            var sections = new Object[Pieces];
            for (int i = 0; i < Pieces; i++) sections[i] = Put("StackSection" + i, root, Vector3.up * (StackMotion.Foot + i * StackMotion.Piece), Quaternion.identity).transform;
            Wiring.Set(motion, "sections", sections);
            var heaps = new Object[3];
            for (int i = 0; i < 3; i++) heaps[i] = Put("StackRubble" + "ABC"[i], root, Vector3.zero, Quaternion.identity).transform;
            Wiring.Set(motion, "heaps", heaps);
            // Hidden until it falls. StackMotion does the same on waking.
            foreach (Object t in sections) ((Transform)t).gameObject.SetActive(false);
            foreach (Object t in heaps) ((Transform)t).gameObject.SetActive(false);
            root.Find("StackStump").gameObject.SetActive(false);
            Wall(root, root.position, root.rotation, Vector3.up * 2f, new Vector3(9f, 6f, 9f));
            return motion;
        }

        // ------------------------------------------------ the detour's two mouths
        /// <summary>Points a fixed length apart along a line, each with the way it runs there.</summary>
        static List<(Vector3 At, Vector3 Way)> Paces(List<Vector3> line, float each)
        {
            var list = new List<(Vector3, Vector3)>();
            float total = 0f;
            for (int i = 1; i < line.Count; i++) total += Vector3.Distance(line[i - 1], line[i]);
            int count = Mathf.CeilToInt(total / each - .1f), k = 1;
            float gone = 0f;
            for (int n = 0; n < count; n++)
            {
                float want = Mathf.Min(total, (n + .5f) * each);
                while (k < line.Count - 1 && gone + Vector3.Distance(line[k - 1], line[k]) < want) { gone += Vector3.Distance(line[k - 1], line[k]); k++; }
                Vector3 way = (line[k] - line[k - 1]).normalized;
                list.Add((line[k - 1] + way * (want - gone), way));
            }
            return list;
        }

        /// <summary>Hoardings along the edge of the main road wherever the detour passes through it.</summary>
        Object[] Gates()
        {
            int side = way.Map.Side, first = way.First, last = first + way.Points.Length - 1, half = (first + last) / 2;
            var gates = new List<Object>();
            foreach ((int from, int to) in new[] { (first - 2, half), (half, last + 2) })
            {
                var line = new List<Vector3>();
                for (int i = from; i <= to; i++)
                    if (w.Opens(i - 1, side) || w.Opens(i, side) || w.Opens(i + 1, side)) line.Add(w.Beside(i, side * (w.WallAt(i, side) + .1f)));
                if (line.Count < 2) throw new Exception("The detour never leaves the main road");
                gates.Add(Gate(line, side, gates.Count == 1));
            }
            return gates.ToArray();
        }

        StackGate Gate(List<Vector3> line, int side, bool atEnd)
        {
            Transform holder = Holder("StackGate", root);
            Vector3 middle = line[line.Count / 2];
            holder.position = middle;
            holder.rotation = Quaternion.identity;
            var panels = new List<Object>();
            var walls = new List<Object>();
            foreach ((Vector3 at, Vector3 ahead) in Paces(line, Plate))
            {
                Quaternion turn = Quaternion.LookRotation(Vector3.Cross(Vector3.up, ahead) * -side);     // faces the road
                GameObject panel = Put("StackGate", holder, at - middle, turn);
                foreach (Renderer r in panel.GetComponentsInChildren<Renderer>()) r.gameObject.layer = LiveReflections.HiddenLayer;
                panels.Add(panel.transform);
                walls.Add(Wall(holder, at, turn, Vector3.up * (WallHeight / 2f - .5f), new Vector3(Plate + .3f, WallHeight + 1f, .5f)));
            }
            Transform wreckage = Holder("Wreckage", holder);
            Wreckage(wreckage, atEnd);
            ParticleSystem dust = Cloud("GateDust", Vector3.zero, new Vector3(1.5f, 1.5f, Vector3.Distance(line[0], line[line.Count - 1])), 22, 0f, new Vector2(2.5f, 5f), new Vector2(.9f, 1.8f), 5f, .5f);
            dust.transform.SetParent(holder, false);
            dust.transform.SetPositionAndRotation(middle + Vector3.up, Quaternion.LookRotation(line[line.Count - 1] - line[0]));
            var gate = holder.gameObject.AddComponent<StackGate>();
            Wiring.Set(gate, "panels", panels.ToArray());
            Wiring.Set(gate, "walls", walls.ToArray());
            Wiring.Set(gate, "wreckage", wreckage.gameObject);
            Wiring.Set(gate, "dust", dust);
            return gate;
        }

        /// <summary>Smashed panels lying just outside the detour's own walls, clear of its road.</summary>
        void Wreckage(Transform holder, bool atEnd)
        {
            int last = way.Points.Length - 1;
            foreach (int side in new[] { -1, 1 })
                for (int k = 4, found = 0; k < last / 2 && found < 3; k += 2)
                {
                    int j = atEnd ? last - k : k;
                    Vector3 edge = way.Points[j] + way.Rights[j] * (side * (way.Widths[j] + .2f));
                    if (w.OnMain(edge + way.Rights[j] * (side * 2.4f), 3.5f)) continue;
                    Put("StackGateBroken", holder, holder.InverseTransformPoint(edge), Quaternion.Inverse(holder.rotation) * Quaternion.LookRotation(way.Rights[j] * -side), true);
                    found++;
                }
        }

        /// <summary>Road blocks along the detour's inner edge, wherever that crosses the main road.</summary>
        (RoadBlocker[], RoadBlocker[]) Blockers()
        {
            int side = -way.Map.Side, last = way.Points.Length - 1;
            Vector3 Edge(int j) => way.Points[j] + way.Rights[j] * (side * (way.Widths[j] + .1f));
            bool Open(int j) => w.OnMain(way.Points[j] + way.Rights[j] * (side * (way.Widths[j] + .15f)), .25f);
            // From the main road's far wall, so nobody slips by along the pavement.
            Vector3 Far(int i) => w.Beside(i, side * w.WallAt(i, side));
            var into = new List<Vector3> { Far(way.First - 1) };
            var back = new List<Vector3>();
            for (int j = 0; j <= last && (Open(j) || j < 3); j++) into.Add(Edge(j));
            into.Add(Edge(into.Count - 1));
            int k = last;
            while (k > 0 && (Open(k) || k > last - 3)) k--;
            for (int j = k; j <= last; j++) back.Add(Edge(j));
            back.Add(Far(way.First + last + 1));
            return (Block(into, side), Block(back, side));
        }

        RoadBlocker[] Block(List<Vector3> line, int side)
        {
            var list = new List<RoadBlocker>();
            List<(Vector3 At, Vector3 Way)> spots = Paces(line, Plate);
            for (int from = 0; from < spots.Count; from += PlatesTogether)
            {
                int count = Mathf.Min(PlatesTogether, spots.Count - from);
                Vector3 middle = spots[from + count / 2].At;
                Transform holder = Holder("RoadBlock", root);
                holder.SetPositionAndRotation(middle, Quaternion.identity);
                var pieces = new List<(Vector3, Quaternion)>();
                var walls = new List<Object>();
                for (int i = from; i < from + count; i++)
                {
                    // The model's arrows point along +X with the open road in front of it, so it only suits an inner edge on the right.
                    Quaternion turn = Quaternion.LookRotation(Vector3.Cross(Vector3.up, spots[i].Way) * -side);
                    pieces.Add((spots[i].At - middle, turn));
                    walls.Add(Wall(holder, spots[i].At, turn, new Vector3(0f, WallHeight / 2f - .5f, -.2f), new Vector3(Plate + .2f, WallHeight + 1f, .7f)));
                }
                Transform plates = Joined("StackBlocker", holder, pieces);
                var blocker = holder.gameObject.AddComponent<RoadBlocker>();
                Wiring.Set(blocker, "plates", plates);
                Wiring.Set(blocker, "walls", walls.ToArray());
                plates.gameObject.SetActive(false);
                list.Add(blocker);
            }
            return list.ToArray();
        }

        /// <summary>Several copies of one model as a single mesh, so a long row costs one draw for each material.</summary>
        Transform Joined(string name, Transform parent, List<(Vector3 At, Quaternion Turn)> places)
        {
            var filter = Model(name).GetComponentInChildren<MeshFilter>();
            Material[] materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            Matrix4x4 own = filter.transform.localToWorldMatrix;
            var layers = new CombineInstance[materials.Length];
            for (int m = 0; m < materials.Length; m++)
            {
                var copies = new CombineInstance[places.Count];
                for (int i = 0; i < copies.Length; i++) copies[i] = new CombineInstance { mesh = filter.sharedMesh, subMeshIndex = m, transform = Matrix4x4.TRS(places[i].At, places[i].Turn, Vector3.one) * own };
                var part = new Mesh { indexFormat = IndexFormat.UInt32 };
                part.CombineMeshes(copies, true, true);
                layers[m] = new CombineInstance { mesh = part };
            }
            var mesh = new Mesh { name = name + "Row", indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(layers, false, false);
            foreach (CombineInstance layer in layers) Object.DestroyImmediate(layer.mesh);
            mesh.RecalculateBounds();
            w.Store(mesh);
            Transform t = Holder("Plates", parent);
            t.gameObject.layer = LiveReflections.HiddenLayer;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return t;
        }

        // ------------------------------------------------ the turbine hall
        void Hall()
        {
            float last = way.Points.Length - 1, real = way.Length / last;
            void At(float spot, out Vector3 p, out Vector3 right)
            {
                int a = way.Clamp(Mathf.FloorToInt(spot)), b = way.Clamp(a + 1);
                p = Vector3.Lerp(way.Points[a], way.Points[b], spot - a);
                right = Vector3.Slerp(way.Rights[a], way.Rights[b], spot - a);
            }
            float Spot(float lap) => lap / way.Step - way.First;
            void Frame(float spot)
            {
                At(spot, out Vector3 p, out Vector3 right);
                Put("StackHallFrame", root, root.InverseTransformPoint(p), Quaternion.Inverse(root.rotation) * Quaternion.LookRotation(Vector3.Cross(right, Vector3.up)), true);
            }
            float bay = Bay / real, end = Spot(HallTo), at = Spot(HallFrom);
            for (; at + bay <= end; at += bay)
            {
                Frame(at);
                At(at + bay / 2f, out Vector3 p, out Vector3 right);
                foreach (int side in new[] { -1, 1 })
                    Put("StackHallBay", root, root.InverseTransformPoint(p + right * (side * HallHalf)), Quaternion.Inverse(root.rotation) * Quaternion.LookRotation(right * -side), true);
            }
            Frame(at);
            // Round the bend only the bare frames are left, some of them propped in the middle.
            var batch = new MeshBatch();
            var props = new List<float>();
            foreach (MapDefinition.Row row in way.Map.Pillars) for (int i = 0; i < row.Count; i++) props.Add(row.Start + i * row.Spacing);
            foreach (float lap in props)
            {
                if (Spot(lap) > at + bay * .4f) Frame(Spot(lap));
                At(Spot(lap), out Vector3 p, out Vector3 right);
                Prop(batch, p, Quaternion.LookRotation(Vector3.Cross(right, Vector3.up)));
            }
            for (float lap = (props.Count > 0 ? props[props.Count - 1] : HallTo) + 18f; lap < FramesTo; lap += 18f) Frame(Spot(lap));
            batch.Finish("HallProps", root.parent ? root.parent : w.Root, w.Store);
        }

        /// <summary>A riveted column on the centre line. Cars can hit it, like the main road's pillars.</summary>
        void Prop(MeshBatch batch, Vector3 at, Quaternion turn)
        {
            const float tall = 8.6f;
            Material steel = Surfaces.DarkSteel;
            foreach (float x in new[] { -.3f, .3f }) batch.Box(steel, at + turn * new Vector3(x, tall / 2f, 0f), turn, new Vector3(.12f, tall, .7f), "bt");
            batch.Box(steel, at + Vector3.up * (tall / 2f), turn, new Vector3(.5f, tall, .1f), "bt");
            batch.Box(Surfaces.Concrete, at + Vector3.up * .3f, turn, new Vector3(1.1f, 1.4f, 1.5f), "b");
            for (int b = 0; b < 4; b++) batch.Box(b % 2 == 0 ? Surfaces.Hazard : Surfaces.Black, at + Vector3.up * (1.15f + b * .3f), turn, new Vector3(.78f, .3f, .78f), "b");
            var solid = new GameObject("Pillar") { layer = PlayerCarBuilder.WallLayer };
            solid.transform.SetParent(w.Root, false);
            solid.transform.SetPositionAndRotation(at, turn);
            solid.AddComponent<Pillar>();
            var box = solid.AddComponent<BoxCollider>();
            box.center = Vector3.up * (tall / 2f - .5f);
            box.size = new Vector3(.9f, tall + 1f, 1.4f);
        }

        // ------------------------------------------------ warning, words and dust
        StackWarning Warning()
        {
            var sirens = new List<Object>();
            var beacons = new List<Object>();
            var glows = new List<Object>();
            AudioClip wail = PlayerCarBuilder.Clip("StackSiren");
            for (int n = 0; n < Posts.Length; n++)
            {
                int side = n % 2 == 0 ? 1 : -1, i = w.Index(Posts[n]);
                // Along a little if something else has the spot.
                for (int tries = 0; tries < 12 && (w.Mouth(i, side, 1.5f) || w.Opens(i, side, 2f) || w.Ledge(i, side, 4f) || w.Busy.Contains((w.Wrap(i), side))); tries++) i++;
                Vector3 at = w.Beside(i, side * (w.WallAt(i, side) + 1f));
                Quaternion turn = Quaternion.LookRotation(-w.Forward(i)) * Quaternion.Euler(0f, side * 14f, 0f);
                Transform post = Put("StackMast", root, root.InverseTransformPoint(at), Quaternion.Inverse(root.rotation) * turn).transform;
                foreach (float x in new[] { -1f, 1f })
                    beacons.Add(Wiring.Shape(PrimitiveType.Cylinder, "Beacon", post, new Vector3(x, 7.26f, .2f), new Vector3(.31f, .175f, .31f), BeaconLit).GetComponent<Renderer>());
                var glow = new GameObject("BeaconGlow").AddComponent<Light>();
                glow.transform.SetParent(post, false);
                glow.transform.localPosition = new Vector3(0f, 7f, 1.2f);
                glow.type = LightType.Point;
                glow.color = new Color(1f, .5f, .08f);
                glow.range = 22f;
                glow.intensity = 90f;
                glow.shadows = LightShadows.None;
                glow.enabled = false;
                glows.Add(glow);
                var siren = post.gameObject.AddComponent<AudioSource>();
                siren.clip = wail;
                siren.loop = true;
                siren.pitch = 1f + .03f * n;
                Sound(siren, 1f, 22f, 260f);
                sirens.Add(siren);
            }
            var warning = root.gameObject.AddComponent<StackWarning>();
            Wiring.Set(warning, "sirens", sirens.ToArray());
            Wiring.Set(warning, "beacons", beacons.ToArray());
            Wiring.Set(warning, "glows", glows.ToArray());
            return warning;
        }

        static StackPrompt Prompt()
        {
            GameObject hud = GameObject.Find("HUD");
            TextBacking back = UiArt.Backing("StackBack", hud.transform, "Strip", 76, 1f, 100f, 0f, false);
            Text text = DrivingSceneBuilder.Label("StackPrompt", hud.transform, "", 54, Color.white, TextAnchor.MiddleCenter, new Vector2(.5f, .6f), Vector2.zero, new Vector2(1200, 90));
            Wiring.Set(back, "target", text);
            var prompt = hud.AddComponent<StackPrompt>();
            Wiring.Set(prompt, "text", text);
            return prompt;
        }

        /// <summary>Brick dust from a box. The box and place are relative to the stack.</summary>
        ParticleSystem Cloud(string name, Vector3 at, Vector3 box, int burst, float rate, Vector2 size, Vector2 life, float speed, float strength)
        {
            var holder = new GameObject(name) { layer = LiveReflections.HiddenLayer };
            holder.transform.SetParent(root, false);
            holder.transform.localPosition = at;
            var system = holder.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            main.loop = rate > 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * .2f, speed);
            main.startRotation = new ParticleSystem.MinMaxCurve(-.6f, .6f);
            main.gravityModifier = -.02f;
            main.maxParticles = Mathf.Max(burst, 40);
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = rate;
            if (burst > 0) emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(burst * 2 / 3)), new ParticleSystem.Burst(.18f, (short)(burst / 3)) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = box;
            shape.randomDirectionAmount = 1f;
            FxArt.Carry(system, 0f, .05f, .8f);
            ParticleSystem.SizeOverLifetimeModule grow = system.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, .5f), new Vector2(.15f, 1f), new Vector2(1f, 1.9f)));
            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            fade.color = FxArt.Alpha(new Vector2(0f, 0f), new Vector2(.06f, strength), new Vector2(.4f, strength * .6f), new Vector2(1f, 0f));
            FxArt.Flipbook(system, 4, 4, new ParticleSystem.MinMaxCurve(1f, FxArt.Line(new Vector2(0f, 0f), new Vector2(1f, .85f)), FxArt.Line(new Vector2(0f, .2f), new Vector2(1f, .999f))));
            var look = holder.GetComponent<ParticleSystemRenderer>();
            look.maxParticleSize = .8f;
            look.flip = new Vector3(.5f, 0f, 0f);
            look.sortMode = ParticleSystemSortMode.Distance;
            look.sharedMaterial = FxArt.WreckDust();
            return system;
        }
    }
}
