using System.Collections.Generic;

// Where each toy's slot is along a game house's rack (docs/design/game-house.md), from the toys' home cells. The toys
// sharing a home cell are a set, and the sets share the rack from the first home cell to the last evenly, in their
// cells' order, each set's toys sharing its stretch evenly in their rows' order from the rack's +x end (the left as you
// face the rack from its open side, so a set of clubs reads driver, wedge, putter). So the rack fits any number of toys,
// a cell left empty leaves no gap (the valley's aisle cell: its four sets close up along the whole rack), and a toy alone
// in its cell, with its neighbours' cells full, still stands in its cell's middle. Only drawn: nothing here decides
// anything shared (D4).
public static class RackLayout
{
    public static float[] Slots(IReadOnlyList<int> along, float cellSize)
    {
        var sets = Sets(along);
        var count = new Dictionary<int, int>();
        foreach (int cell in along) count[cell] = count.TryGetValue(cell, out int n) ? n + 1 : 1;
        var seen = new Dictionary<int, int>();
        var slots = new float[along.Count];
        if (sets.Count == 0) return slots;
        float left = (sets[0] - 0.5f) * cellSize, stretch = Width(sets, cellSize) / sets.Count;
        for (int i = 0; i < along.Count; i++)
        {
            int cell = along[i];
            int k = seen.TryGetValue(cell, out int s) ? s : 0;
            seen[cell] = k + 1;
            slots[i] = left + (sets.IndexOf(cell) + (count[cell] - k - 0.5f) / count[cell]) * stretch;
        }
        return slots;
    }

    public static float[] SetEdges(IReadOnlyList<int> along, float cellSize)
    {
        var sets = Sets(along);
        if (sets.Count < 2) return System.Array.Empty<float>();
        float left = (sets[0] - 0.5f) * cellSize, stretch = Width(sets, cellSize) / sets.Count;
        var edges = new float[sets.Count - 1];
        for (int n = 1; n < sets.Count; n++) edges[n - 1] = left + n * stretch;
        return edges;
    }

    static List<int> Sets(IReadOnlyList<int> along)
    {
        var sets = new List<int>();
        foreach (int cell in along)
            if (!sets.Contains(cell)) sets.Add(cell);
        sets.Sort();
        return sets;
    }

    static float Width(List<int> sets, float cellSize) => (sets[^1] - sets[0] + 1) * cellSize;
}
