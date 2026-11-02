using System.Collections.Generic;
using BoxCo.Data;
using UnityEngine;

namespace BoxCo.Gameplay
{
    // Geometry is planned before any network object or customer is created.
    internal static class PalletPacking
    {
        internal sealed class Slot
        {
            public int Spec;
            public int Root;
            public int Support = -1;
            public Vector2Int Origin;
            public byte Turn;
            public Vector3Int Size;
            public int Height;
            public bool HasChild;
        }

        internal static List<Slot> Plan(List<ParcelSpec> specs, BalanceConfig balance, Vector2Int cells)
        {
            List<Slot> floorFirst = Build(specs, balance, cells, true);
            List<Slot> legacy = Build(specs, balance, cells, false);
            // Preserve the old capacity even for unusual authored dimensions. Move any tower that
            // can stand on unused floor down intact, without changing the identity/order of its boxes.
            List<Slot> chosen = floorFirst.Count >= legacy.Count ? floorFirst : legacy;
            var used = new bool[cells.x, cells.y];
            foreach (Slot slot in chosen)
                if (slot.Support < 0) Occupy(used, slot.Origin, ParcelOrientation.Turn(PlanOf(slot.Size), slot.Turn));
            foreach (Slot slot in chosen)
            {
                if (slot.Support >= 0 && FindFloor(used, PlanOf(slot.Size), out Vector2Int origin, out byte turn, true))
                {
                    slot.Support = -1;
                    slot.Origin = origin;
                    slot.Turn = turn;
                    Occupy(used, origin, ParcelOrientation.Turn(PlanOf(slot.Size), turn));
                }
            }
            return chosen;
        }

        private static List<Slot> Build(List<ParcelSpec> specs, BalanceConfig balance, Vector2Int cells, bool floorFirst)
        {
            var used = new bool[cells.x, cells.y];
            var slots = new List<Slot>();
            for (int spec = 0; spec < specs.Count; spec++)
            {
                Vector3Int size = balance.GetParcelFootprint(specs[spec].Shape);
                if (size.y > balance.palletHeightCells) continue;
                Vector2Int plan = PlanOf(size);
                Vector2Int? next = spec + 1 < specs.Count
                    ? PlanOf(balance.GetParcelFootprint(specs[spec + 1].Shape)) : (Vector2Int?)null;
                bool floor = FindFloor(used, plan, out Vector2Int origin, out byte turn, floorFirst, next);
                int support = -1;
                if (!floorFirst || !floor)
                {
                    int area = int.MaxValue;
                    for (int i = 0; i < slots.Count; i++)
                    {
                        Slot top = slots[i];
                        if (top.HasChild || top.Height + size.y > balance.palletHeightCells) continue;
                        Vector2Int face = PlanOf(top.Size);
                        byte candidate = plan.x <= face.x && plan.y <= face.y ? (byte)0 : (byte)1;
                        Vector2Int rotated = ParcelOrientation.Turn(plan, candidate);
                        if (rotated.x > face.x || rotated.y > face.y || face.x * face.y > area
                            || (face.x * face.y == area && support >= 0 && slots[support].Root <= top.Root)) continue;
                        area = face.x * face.y;
                        support = i;
                        turn = candidate;
                    }
                }
                if (support >= 0)
                {
                    Slot top = slots[support];
                    Vector2Int rotated = ParcelOrientation.Turn(plan, turn);
                    origin = new Vector2Int((top.Size.x - rotated.x) / 2, (top.Size.z - rotated.y) / 2);
                    top.HasChild = true;
                }
                else
                {
                    if (!floor) continue;
                    Occupy(used, origin, ParcelOrientation.Turn(plan, turn));
                }
                slots.Add(new Slot { Spec = spec, Support = support, Origin = origin, Turn = turn, Size = size,
                    Height = size.y + (support >= 0 ? slots[support].Height : 0),
                    Root = support >= 0 ? slots[support].Root : slots.Count });
            }
            return slots;
        }

        private static Vector2Int PlanOf(Vector3Int size) => new Vector2Int(size.x, size.z);

        private static bool FindFloor(bool[,] used, Vector2Int plan, out Vector2Int origin, out byte turn, bool tight = false, Vector2Int? next = null)
        {
            origin = default;
            int best = int.MaxValue;
            turn = 0;
            for (byte candidateTurn = 0; candidateTurn < 2; candidateTurn++)
            {
                Vector2Int size = ParcelOrientation.Turn(plan, candidateTurn);
                for (int y = 0; y + size.y <= used.GetLength(1); y++)
                    for (int x = 0; x + size.x <= used.GetLength(0); x++)
                    {
                        bool free = true;
                        for (int v = y; v < y + size.y; v++)
                            for (int u = x; u < x + size.x; u++) free &= !used[u, v];
                        if (!free) continue;
                        if (tight)
                        {
                            bool left = x == 0;
                            bool below = y == 0;
                            if (x > 0)
                                for (int v = y; v < y + size.y; v++) left |= used[x - 1, v];
                            if (y > 0)
                                for (int u = x; u < x + size.x; u++) below |= used[u, y - 1];
                            if (!left || !below) continue;
                        }
                        int width = 0;
                        while (x + width < used.GetLength(0) && !used[x + width, y]) width++;
                        int depth = 0;
                        bool rowFree = true;
                        while (y + depth < used.GetLength(1) && rowFree)
                        {
                            for (int u = x; u < x + size.x; u++) rowFree &= !used[u, y + depth];
                            if (rowFree) depth++;
                        }
                        int waste = Mathf.Min(width - size.x, depth - size.y);
                        if (tight && next.HasValue)
                        {
                            Occupy(used, new Vector2Int(x, y), size);
                            bool leavesRoom = FindFloor(used, next.Value, out _, out _);
                            Occupy(used, new Vector2Int(x, y), size, false);
                            if (!leavesRoom) waste += used.Length;
                        }
                        if (tight && waste >= best) continue;
                        best = waste;
                        origin = new Vector2Int(x, y);
                        turn = candidateTurn;
                        if (!tight) return true;
                    }
            }
            return best < int.MaxValue;
        }

        private static void Occupy(bool[,] used, Vector2Int at, Vector2Int size, bool occupied = true)
        {
            for (int y = at.y; y < at.y + size.y; y++)
                for (int x = at.x; x < at.x + size.x; x++) used[x, y] = occupied;
        }
    }
}
