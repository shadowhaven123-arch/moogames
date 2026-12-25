using System;
using System.Collections.Generic;
using UnityEngine;

namespace Slamway
{
    /// <summary>Wrecks whoever is under the chimney as it comes down, and any rival who drives into it just afterwards.</summary>
    public class StackCrusher : MonoBehaviour
    {
        const float CarTall = 1.3f, LateSeconds = 6f;
        /// <summary>The heap on the road: half its width, and where it starts and ends along the fall.</summary>
        public const float Half = 5.5f, From = 12f, To = 82f;

        [SerializeField] StackMotion motion;
        [SerializeField] RaceManager race;
        [SerializeField] TakedownSystem takedowns;
        [SerializeField] TrafficManager traffic;
        [Tooltip("Walls round the heap. Each comes up as soon as nobody is inside it.")]
        [SerializeField] BoxCollider[] walls = new BoxCollider[0];

        readonly List<TrafficVehicle> buried = new List<TrafficVehicle>();
        float sinceDown = -1f;

        public int Rivals { get; private set; }
        public int Vehicles { get; private set; }
        public bool Solid { get; private set; }
        public event Action<Vector3> Crushed;

        void Awake() { foreach (BoxCollider wall in walls) wall.enabled = false; }

        /// <summary>Called each physics step of the fall.</summary>
        public void Sweep()
        {
            foreach (Racer who in race.Racers) if (Fair(who) && motion.Over(Local(who.Car.Body.position), CarTall)) Hit(who);
            foreach (TrafficVehicle v in traffic.Active)
                if (!v.Wrecked && motion.Over(Local(v.transform.position), CarTall)) { v.Crush(); buried.Add(v); Vehicles++; Crushed?.Invoke(v.transform.position); }
        }

        public void Land() => sinceDown = 0f;

        Vector3 Local(Vector3 p) => transform.InverseTransformPoint(p);
        // The player can't steer during a takedown shot, so it can't hurt them then.
        bool Fair(Racer who) => who.isActiveAndEnabled && who.CanWreck && !who.IsWrecked && !who.IsGhost && !(who.IsPlayer && takedowns.CarDrivesItself);

        void Hit(Racer who)
        {
            who.Wreck(who.IsPlayer ? null : race.Player, WreckCause.Rubble);
            if (!who.IsWrecked) return;
            // Pinned, not flung.
            Vector3 v = who.Car.Body.linearVelocity;
            who.Car.Body.linearVelocity = new Vector3(v.x * .4f, -3f, v.z * .4f);
            if (!who.IsPlayer) Rivals++;
            Crushed?.Invoke(who.Car.Body.position);
        }

        void FixedUpdate()
        {
            if (sinceDown < 0f) return;
            sinceDown += Time.fixedDeltaTime;
            if (sinceDown < LateSeconds)
                foreach (Racer who in race.Racers)
                {
                    if (who.IsPlayer || !Fair(who)) continue;
                    Vector3 p = Local(who.Car.Body.position + who.Car.Body.linearVelocity * .05f);
                    if (Mathf.Abs(p.x) < Half + 2.5f && p.z > From && p.z < To && Mathf.Abs(p.y) < 4f) Hit(who);
                }
            if (sinceDown > .4f && buried.Count > 0) { foreach (TrafficVehicle v in buried) if (v.Wrecked) traffic.Remove(v); buried.Clear(); }
            if (Solid || sinceDown < .4f) return;
            Solid = true;
            foreach (BoxCollider wall in walls)
            {
                if (wall.enabled) continue;
                if (RoadBlocker.Clear(wall)) wall.enabled = true; else Solid = false;
            }
        }
    }
}
