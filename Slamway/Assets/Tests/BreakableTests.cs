using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Slamway.Tests
{
    /// <summary>Roadside things break when hit, never slow or wreck a car, and come back when nobody is looking.</summary>
    public class BreakableTests
    {
        CarController car;
        ScriptedInput input;
        TrackPath track;
        BreakableField field;
        Breakable[] things;

        [TearDown] public void Restore() { Time.captureDeltaTime = 0f; GameChoice.Night = false; }

        static IEnumerator Run(float seconds) { float end = Time.time + seconds; while (Time.time < end) yield return null; }
        static void Report(string text) => Debug.Log("[Measure] " + text);

        IEnumerator Load()
        {
            yield return SceneManager.LoadSceneAsync("MeridianCity");
            Time.captureDeltaTime = 1f / 50f;
            track = Object.FindAnyObjectByType<TrackPath>();
            field = Object.FindAnyObjectByType<BreakableField>();
            things = Object.FindObjectsByType<Breakable>();
            car = FreeRoad.Player();
            car.GetComponent<Racer>().CanWreck = true;
            input = car.gameObject.AddComponent<ScriptedInput>();
            input.car = car;
            input.track = track;
            car.Input = input;
            var traffic = Object.FindAnyObjectByType<TrafficManager>();
            traffic.Clear();
            traffic.enabled = false;
            yield return Run(.3f);
        }

        string Name(Breakable b) => field.Kinds[b.Kind].name;

        /// <summary>Drives down the pavement from a little before a thing to a little after it.</summary>
        IEnumerator Pass(float distance, float offset, float speed)
        {
            track.Sample(distance - 14f, offset, out Vector3 p, out Quaternion r);
            car.Teleport(p + Vector3.up * .14f, r, speed);
            input.throttle = 1f;
            yield return Run(32f / speed);
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator HitBreaksItWithoutSlowingOrWreckingTheCar()
        {
            yield return Load();
            int walls = 0, wrecks = 0;
            car.GetComponent<WallGlance>().WallHit += (speed, point) => walls++;
            var racer = car.GetComponent<Racer>();
            racer.Wrecked += (a, b, c) => wrecks++;
            var tried = new HashSet<string>();
            foreach (Breakable thing in things)
            {
                string name = Name(thing);
                float at = track.Project(thing.transform.position, out float side, out int route);
                // One of each kind, far enough out from the railings to pass without scraping them.
                float edge = track.HalfWidthAt(at) + 3.4f - 1.15f, line = Mathf.Clamp(side, -edge, edge);
                if (!thing.gameObject.activeSelf || route != 0 || tried.Contains(name) || Mathf.Abs(track.HalfWidthAt(at + 25f) - track.HalfWidthAt(at - 15f)) > .2f) continue;
                // The car goes straight, so on a bend it would only slide along the railings.
                track.Sample(at - 14f, 0f, out _, out Quaternion before14);
                track.Sample(at + 18f, 0f, out _, out Quaternion after18);
                if (Quaternion.Angle(before14, after18) > 2f) continue;
                tried.Add(name);

                // Once with everything put away, for comparison.
                field.gameObject.SetActive(false);
                yield return Pass(at, line, 50f);
                float clean = car.Speed;
                int scrapes = walls;
                walls = 0;
                field.gameObject.SetActive(true);
                int before = field.Broken;
                yield return Pass(at, line, 50f);
                float loss = 1f - car.Speed / clean;
                Report($"{name} at {at:F0} m, {side:F1} across: {field.Broken - before} broken, {field.Flying} bits flying, speed {car.Speed:F1} against {clean:F1} m/s, walls {walls} against {scrapes}");
                Assert.IsFalse(thing.gameObject.activeSelf, name + " is still standing");
                Assert.Less(loss, .02f, name + " slowed the car");
                Assert.LessOrEqual(walls, scrapes, name + " counted as a wall hit");
                Assert.AreEqual(0, wrecks, name + " wrecked the car");
                Assert.IsFalse(racer.IsWrecked);
                walls = 0;
            }
            Assert.Greater(tried.Count, 7, "kinds tried");
        }

        [UnityTest, Timeout(200000)]
        public IEnumerator ComesBackOnceEveryoneIsFarAway()
        {
            yield return Load();
            Breakable cone = things.First(t => Name(t) == "Cone" && Mathf.Abs(track.Project(t.transform.position, out _) - 2640f) < 90f);
            float at = track.Project(cone.transform.position, out float side);
            Assert.IsFalse(field.enabled, "awake with nothing broken");
            yield return Pass(at, side, 40f);
            int broken = field.Broken;
            Assert.Greater(broken, 0);
            Assert.IsFalse(cone.gameObject.activeSelf);
            input.throttle = 0f;
            track.Sample(at - 40f, 3f, out Vector3 near, out Quaternion r);
            car.Teleport(near, r, 0f);
            yield return Run(12f);
            Assert.AreEqual(broken, field.Broken, "came back in plain sight");
            track.Sample(at - 900f, 3f, out Vector3 far, out r);
            car.Teleport(far, r, 0f);
            yield return Run(3f);
            Report($"{broken} broken, then {field.Broken} with everyone 900 m away");
            Assert.IsTrue(cone.gameObject.activeSelf);
            Assert.AreEqual(0, field.Broken);
            Assert.AreEqual(0, field.Flying);
            Assert.IsFalse(field.enabled, "still awake after tidying up");
        }

        [UnityTest]
        public IEnumerator StandingThingsCostNothing()
        {
            yield return Load();
            Assert.Greater(things.Length, 150);
            Assert.IsFalse(field.enabled);
            Assert.AreEqual(0, field.Flying);
            Assert.AreEqual(0, field.GetComponentsInChildren<Rigidbody>().Length, "bodies awake");
            foreach (Breakable t in things)
            {
                Assert.IsTrue(t.GetComponent<Collider>().isTrigger, t.name);
                Assert.AreEqual(LiveReflections.HiddenLayer, t.gameObject.layer, t.name);
            }
        }

        [UnityTest]
        public IEnumerator NothingStandsWhereCarsRace()
        {
            yield return Load();
            var bad = new List<string>();
            var counts = new SortedDictionary<string, int>();
            foreach (Breakable t in things)
            {
                string name = Name(t);
                counts[name] = counts.TryGetValue(name, out int n) ? n + 1 : 1;
                float at = track.Project(t.transform.position, out float side, out int route), edge = track.HalfWidthAt(at, route);
                // On the pavement of the main road, or tight against the side of a shortcut.
                bool fine = route == 0 ? Mathf.Abs(side) > edge + .1f : Mathf.Abs(side) > edge - .95f;
                if (!fine) bad.Add($"{name} at {at:F0} m, route {route}, {side:F1} across a half width of {edge:F1}");
                if (!Physics.Raycast(t.transform.position + Vector3.up * .5f, Vector3.down, .75f, 1 << 6)) bad.Add($"{name} at {at:F0} m, route {route} has no floor");
            }
            Report("breakables: " + string.Join(", ", counts.Select(c => c.Key + " " + c.Value)));
            Assert.IsEmpty(bad, string.Join("\n", bad.Take(12)));
        }

        [UnityTest]
        public IEnumerator ZoneBoardsStandWellAhead()
        {
            yield return Load();
            var boards = field.GetComponentsInChildren<MeshRenderer>().Where(r => r.name.StartsWith("ZoneMarker")).ToArray();
            Report("zone boards at " + string.Join(", ", boards.Select(b => { float at = track.Project(b.transform.position, out float side); return $"{at:F0} ({side:F0})"; })));
            Assert.GreaterOrEqual(boards.Length, 8);
            foreach (MeshRenderer b in boards)
            {
                float at = track.Project(b.transform.position, out float side);
                track.Sample(at, 0f, out _, out Quaternion road);
                Assert.Greater(Vector3.Dot(b.transform.forward, road * Vector3.back), .9f, "faces the cars coming");
                Vector3 middle = Quaternion.Inverse(road) * (b.bounds.center - b.transform.position);
                Assert.Less(middle.x * Mathf.Sign(side), 0f, $"the arm of {b.name} at {at:F0} m, side {side:F0}, reaches over the road");
                Assert.Greater(Mathf.Abs(side), track.HalfWidthAt(at) + 2.5f, "the mast is behind the railings");
            }
        }
    }
}
