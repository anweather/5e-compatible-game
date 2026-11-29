using System.Collections.Generic;

// Where each toy's slot is along a game house's rack (docs/design/game-house.md), from the toys' home cells: a toy's slot
// is in its home cell's stretch of the rack, and the toys that share a cell share its stretch evenly, in the order given
// (their rows' order). So the rack fits any number of toys, a cell left empty leaves a gap (the valley's aisle between
// the sets), and moving a row moves its slot. Only drawn: nothing here decides anything shared (D4).
public static class RackLayout
{
    public static float[] Slots(IReadOnlyList<int> along, float cellSize)
    {
        var count = new Dictionary<int, int>();
        foreach (int cell in along) count[cell] = count.TryGetValue(cell, out int n) ? n + 1 : 1;
        var seen = new Dictionary<int, int>();
        var slots = new float[along.Count];
        for (int i = 0; i < along.Count; i++)
        {
            int cell = along[i];
            int k = seen.TryGetValue(cell, out int s) ? s : 0;
            seen[cell] = k + 1;
            slots[i] = (cell - 0.5f + (k + 0.5f) / count[cell]) * cellSize;
        }
        return slots;
    }
}
