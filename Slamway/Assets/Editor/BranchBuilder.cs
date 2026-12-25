using System;
using System.Collections.Generic;
using UnityEngine;

namespace Slamway.EditorTools
{
    /// <summary>Builds the shortcuts and the detour: tarmac, walls with holes where they meet the main road, and what stands along them.</summary>
    public class BranchBuilder
    {
        const float WallHeight = 6f;
        readonly World w;
        readonly Material concrete = Surfaces.Concrete, dark = Surfaces.DarkConcrete, steel = Surfaces.Steel, black = Surfaces.DarkSteel, hazard = Surfaces.Hazard, ink = Surfaces.Black;

        public BranchBuilder(World world) { w = world; }

        static Vector2 V(float x, float y) => new Vector2(x, y);
        static Vector2[] Face(int side, params Vector2[] shape)
        {
            if (side > 0) return shape;
            Array.Reverse(shape);
            for (int i = 0; i < shape.Length; i++) shape[i].x = -shape[i].x;
            return shape;
        }

        public void Build() { foreach (BranchLayout b in w.Branches) Lay(b); }

        void Lay(BranchLayout b)
        {
            Vector3 P(int i) => b.Points[b.Clamp(i)];
            Vector3 R(int i) => b.Rights[b.Clamp(i)];
            int last = b.Points.Length - 1;
            float step = b.Length / last;
            void Sweep(Material m, Func<int, Vector2[]> shape, MeshBatch batch = null) => (batch ?? w.Batch).Sweep(m, P, R, 0, last, step, shape);

            // Just under the main road's own surface, so the two never fight where they overlap.
            const float sunk = -.012f;
            Material floor = b.Map.Look == MapDefinition.Way.PowerStation ? Surfaces.Yard : Surfaces.Street;
            Sweep(floor, i => new[] { V(-b.Widths[b.Clamp(i)] - .5f, sunk), V(b.Widths[b.Clamp(i)] + .5f, sunk) });
            Sweep(concrete, i => new[] { V(-b.Widths[b.Clamp(i)] - .6f, sunk), V(b.Widths[b.Clamp(i)] + .6f, sunk) }, w.Solid);

            foreach (int side in new[] { -1, 1 })
            {
                bool Walled(int i) => !w.OnMain(P(i) + R(i) * (side * (b.Widths[b.Clamp(i)] + .15f)), .25f);
                bool Near(int i) => Walled(i) || Walled(i - 1) || Walled(i + 1);
                float X(int i) => b.Widths[b.Clamp(i)] + .1f;
                Sweep(concrete, i => Near(i) ? Face(side, V(X(i), -1f), V(X(i), WallHeight)) : null, w.Walls);
                Dress(b, side, Walled, Sweep);
                Nose(b, side, Walled);
            }
            if (!b.Map.Detour) new WayDresser(w, b, (i, side) => !w.OnMain(P(i) + R(i) * (side * (b.Widths[b.Clamp(i)] + .15f)), .25f)).Build();
            for (int i = 6; i < last - 4; i += Mathf.RoundToInt(28f / step))
            {
                int side = i / 9 % 2 == 0 ? 1 : -1;
                Vector3 foot = P(i) + R(i) * (side * (b.Widths[i] + .5f));
                if (w.OnMain(foot, 1f) || b.Map.Look == MapDefinition.Way.Arcade) continue;
                Bulkhead(foot, -R(i) * side, b.Map.Detour ? 6.4f : 4.4f);
            }
        }

        /// <summary>A plain works lamp on a bracket.</summary>
        void Bulkhead(Vector3 foot, Vector3 inward, float high)
        {
            Quaternion turn = Quaternion.LookRotation(inward);
            w.Small.Box(black, foot + Vector3.up * (high / 2f), turn, new Vector3(.12f, high, .12f), "bt");
            w.Small.Box(black, foot + inward * .5f + Vector3.up * high, turn, new Vector3(.14f, .1f, 1.1f), "");
            w.Small.Box(Surfaces.Lamp, foot + inward * .95f + Vector3.up * (high - .1f), turn, new Vector3(.34f, .08f, .5f), "");
            w.Lamps.Add(foot + inward * .95f + Vector3.up * (high - .2f));
            w.LampColours.Add(new Color(1f, .74f, .48f) * .8f);
        }

        void Dress(BranchLayout b, int side, Func<int, bool> walled, Action<Material, Func<int, Vector2[]>, MeshBatch> sweep)
        {
            bool Near(int i) => walled(i) || walled(i - 1) || walled(i + 1);
            float X(int i) => b.Widths[b.Clamp(i)] + .1f;
            // A low concrete kerb wall everywhere, with sheeting above it on the shortcuts.
            sweep(concrete, i => Near(i) ? Face(side, V(X(i), 0f), V(X(i) + .1f, .95f), V(X(i) + .4f, .95f), V(X(i) + .4f, -.6f)) : null, null);
            if (!b.Map.Detour) return;
                foreach (float y in new[] { 1.35f, 1.8f })
                    sweep(steel, i => Near(i) ? Face(side, V(X(i) + .2f, y - .05f), V(X(i) + .16f, y), V(X(i) + .2f, y + .05f)) : null, w.Small);
            for (int i = 1; i < b.Points.Length - 1; i++)
            {
                if (!walled(i)) continue;
                Vector3 foot = b.Points[i] + b.Rights[i] * (side * (X(i) + .28f));
                const float tall = 1.95f;
                w.Small.Box(black, foot + Vector3.up * (tall / 2f), Quaternion.LookRotation(b.Forward(i)), new Vector3(.12f, tall, .12f), "b");
            }
        }

        /// <summary>A striped, sand-filled cushion on the point where the two roads part.</summary>
        void Nose(BranchLayout b, int side, Func<int, bool> walled)
        {
            // The inner wall is the one towards the main road.
            for (int i = 2; i < b.Points.Length - 2; i++)
            {
                bool starts = walled(i) && !walled(i - 1), ends = walled(i) && !walled(i + 1);
                if (!starts && !ends) continue;
                Vector3 at = b.Points[i] + b.Rights[i] * (side * (b.Widths[i] + .5f)), way = b.Forward(i) * (starts ? 1f : -1f);
                // Only the point between the roads needs one. The outer wall just carries on from the main one.
                w.Nearest(at, out float where);
                Vector3 other = b.Points[i] - b.Rights[i] * (side * (b.Widths[i] + .5f));
                w.Nearest(other, out float across);
                if (Mathf.Abs(where) > Mathf.Abs(across)) continue;
                Quaternion turn = Quaternion.LookRotation(way);
                for (int k = 0; k < 4; k++)
                    w.Small.Box(k % 2 == 0 ? hazard : ink, at + way * (.2f + k * .5f) + Vector3.up * .55f, turn, new Vector3(1.1f + k * .1f, 1.1f, .5f), "b");
                w.Small.Box(Surfaces.TurnArrow, at + way * .1f + Vector3.up * 1.75f, turn, new Vector3(1.3f, 1f, .1f), "");
                var solid = new GameObject("Nose") { layer = PlayerCarBuilder.WallLayer };
                solid.transform.SetParent(w.Root, false);
                solid.transform.SetPositionAndRotation(at + way + Vector3.up, turn);
                solid.AddComponent<BoxCollider>().size = new Vector3(1.3f, 4f, 2.2f);
            }
        }
    }
}
