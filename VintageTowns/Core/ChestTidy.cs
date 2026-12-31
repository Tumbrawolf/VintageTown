using System;
using System.Collections.Generic;
using System.Linq;

namespace VintageTowns.Core;

/// <summary>One slot of one chest: what is in it ("" for nothing), how many, and the most it takes of that.</summary>
public record ChestSlot(int Chest, int Slot, string Code, int Count, int Max);

/// <summary>Goods to take from one slot into another, both by their place in the list given.</summary>
public record ChestMove(int From, int To, int Count);

/// <summary>
/// Tidying a group of chests that stand together (decision 430): part stacks of the same thing are put together, and each kind is
/// gathered into the chest that holds most of it while that has free slots. Goods only ever go to the bigger holder, so tidying
/// comes to an end and nothing is carried back and forth. Pure rules.
/// </summary>
public static class ChestTidy
{
    /// <summary>
    /// The moves that tidy these slots. <paramref name="chestKind"/> gives the chests of the storage shed their kind (decision 417,
    /// "" for an empty one); goods of another kind then go to a chest of their own kind, or to an empty one.
    /// </summary>
    public static List<ChestMove> Plan(IReadOnlyList<ChestSlot> slots, IReadOnlyDictionary<int, string>? chestKind = null, Func<string, string>? kindOf = null)
    {
        var kinds = chestKind?.ToDictionary(k => k.Key, k => k.Value) ?? new Dictionary<int, string>();
        bool Home(int chest, string what) => kindOf != null && kinds.TryGetValue(chest, out var k) && k == kindOf(what);
        var code = slots.Select(s => s.Code).ToArray();
        var count = slots.Select(s => s.Count).ToArray();
        var max = slots.Select(s => s.Max).ToArray();
        var moves = new List<ChestMove>();
        void Move(int from, int to, int n)
        {
            moves.Add(new ChestMove(from, to, n));
            if (count[to] == 0) { code[to] = code[from]; max[to] = max[from]; }
            count[to] += n;
            count[from] -= n;
            if (count[from] == 0) code[from] = "";
        }

        foreach (var kind in code.Where(c => c != "").Distinct().ToList())
        {
            var held = Enumerable.Range(0, slots.Count).Where(i => code[i] == kind).ToList();
            var totals = held.GroupBy(i => slots[i].Chest).ToDictionary(g => g.Key, g => g.Sum(i => count[i]));
            var order = held.OrderByDescending(i => Home(slots[i].Chest, kind)).ThenByDescending(i => totals[slots[i].Chest]).ThenBy(i => slots[i].Chest).ThenBy(i => slots[i].Slot).ToList();
            int main = slots[order[0]].Chest;

            // Fill the part stacks of the biggest holder first, from the far end of the list
            for (int a = 0, b = order.Count - 1; a < b;)
            {
                int to = order[a], from = order[b];
                if (count[to] >= max[to]) a++;
                else if (count[from] == 0) b--;
                else Move(from, to, Math.Min(max[to] - count[to], count[from]));
            }
            // What is still elsewhere goes into the main chest's free slots
            foreach (int from in order.Where(i => slots[i].Chest != main))
            {
                if (count[from] == 0) continue;
                int free = Enumerable.Range(0, slots.Count).FirstOrDefault(i => slots[i].Chest == main && count[i] == 0, -1);
                if (free < 0) break;
                Move(from, free, count[from]);
            }
        }
        if (kindOf == null) return moves;
        // Then whatever lies in a chest of another kind goes to its own. Only ever towards the right chest, so this ends too
        for (int i = 0; i < slots.Count; i++)
        {
            if (count[i] == 0 || !kinds.ContainsKey(slots[i].Chest) || Home(slots[i].Chest, code[i])) continue;
            string kind = kindOf(code[i]);
            int Free(string want) => Enumerable.Range(0, slots.Count).FirstOrDefault(s => count[s] == 0 && kinds.TryGetValue(slots[s].Chest, out var k) && k == want, -1);
            int to = Free(kind);
            if (to < 0 && (to = Free("")) >= 0) kinds[slots[to].Chest] = kind;
            if (to >= 0) Move(i, to, count[i]);
        }
        return moves;
    }
}
