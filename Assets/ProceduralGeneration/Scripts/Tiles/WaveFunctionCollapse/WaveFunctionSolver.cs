using System;
using System.Collections.Generic;

/// <summary>Solves a rectangular grid with open boundaries. Index = x + y * width.</summary>
public sealed class WaveFunctionSolver
{
    private readonly WaveFunctionRule[] tiles;
    private readonly int width, height;
    private readonly Random random;
    private readonly bool[][] possible;
    private readonly bool[] queued;
    private readonly Queue<int> changes = new Queue<int>();
    // Edge labels interned to ints once (ordinal), indexed [direction][tile].
    private readonly int[][] socketIds = new int[4][];
    // Restrict() marks the source cell's sockets with the current stamp instead of filling a HashSet<string>.
    private readonly int[] socketStamp;
    private int stamp;
    // Per-tile weight and weight * ln(weight), computed once with the same expression UpdateCell used.
    private readonly int[] weights;
    private readonly double[] weightLogs;
    private readonly CellHeap pending;

    // At most one entry per unresolved cell. Propagation can raise or lower weighted entropy.
    private sealed class CellHeap
    {
        private readonly int[] heap, position;
        private readonly (double entropy, int tie)[] keys;
        public int Count { get; private set; }
        public int Min => heap[0];

        public CellHeap(int size)
        {
            heap = new int[size];
            position = new int[size];
            keys = new (double, int)[size];
        }

        public void Reset(Random random)
        {
            Count = 0;
            Array.Fill(position, -1);
            for (int i = 0; i < keys.Length; i++) keys[i].tie = random.Next();
        }

        private bool Earlier(int a, int b)
        {
            int order = keys[a].entropy.CompareTo(keys[b].entropy);
            if (order != 0) return order < 0;
            if (keys[a].tie != keys[b].tie) return keys[a].tie < keys[b].tie;
            return a < b;
        }

        public void Set(int cell, double entropy)
        {
            keys[cell].entropy = entropy;
            int slot = position[cell];
            Place(slot < 0 ? Count++ : slot, cell);
        }

        public void Remove(int cell)
        {
            int slot = position[cell];
            if (slot < 0) return;
            position[cell] = -1;
            Count--;
            if (slot < Count) Place(slot, heap[Count]);
        }

        private void Move(int slot, int cell)
        {
            heap[slot] = cell;
            position[cell] = slot;
        }

        private void Place(int slot, int cell)
        {
            while (slot > 0)
            {
                int parent = (slot - 1) / 2;
                if (!Earlier(cell, heap[parent])) break;
                Move(slot, heap[parent]);
                slot = parent;
            }
            while (2 * slot + 1 < Count)
            {
                int child = 2 * slot + 1;
                if (child + 1 < Count && Earlier(heap[child + 1], heap[child])) child++;
                if (!Earlier(heap[child], cell)) break;
                Move(slot, heap[child]);
                slot = child;
            }
            Move(slot, cell);
        }
    }

    public static bool TrySolve(WaveFunctionRule[] tiles, int width, int height, int seed,
        int maxAttempts, out int[] result, out string error)
    {
        result = null;
        if (width <= 0 || height <= 0 || (long)width * height > 65536)
        {
            error = "Choose positive dimensions with at most 65,536 cells.";
            return false;
        }
        if (maxAttempts < 1 || maxAttempts > 100)
        {
            error = "Choose between 1 and 100 attempts.";
            return false;
        }
        if (tiles == null || tiles.Length == 0)
        {
            error = "Add at least one tile to the rule set.";
            return false;
        }
        for (int i = 0; i < tiles.Length; i++)
        {
            if (tiles[i] == null || tiles[i].weight < 1)
            {
                error = $"Tile {i} must have a positive weight.";
                return false;
            }
        }

        var solver = new WaveFunctionSolver(tiles, width, height, seed);
        for (int i = 0; i < maxAttempts; i++)
        {
            if (!solver.Attempt()) continue;
            result = Array.ConvertAll(solver.possible, options => Array.IndexOf(options, true));
            error = null;
            return true;
        }
        error = $"No layout found in {maxAttempts} attempt(s). Check opposite edge labels or try another seed.";
        return false;
    }

    private WaveFunctionSolver(WaveFunctionRule[] tiles, int width, int height, int seed)
    {
        this.tiles = tiles;
        this.width = width;
        this.height = height;
        random = new Random(seed);
        possible = new bool[width * height][];
        queued = new bool[possible.Length];
        pending = new CellHeap(possible.Length);
        for (int i = 0; i < possible.Length; i++)
            possible[i] = new bool[tiles.Length];

        weights = new int[tiles.Length];
        weightLogs = new double[tiles.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            int weight = tiles[i].weight;
            weights[i] = weight;
            weightLogs[i] = weight * Math.Log(weight);
        }

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int d = 0; d < 4; d++)
        {
            socketIds[d] = new int[tiles.Length];
            for (int i = 0; i < tiles.Length; i++)
            {
                string socket = tiles[i].Socket(d);
                if (!ids.TryGetValue(socket, out int id))
                {
                    id = ids.Count;
                    ids.Add(socket, id);
                }
                socketIds[d][i] = id;
            }
        }
        socketStamp = new int[ids.Count];
    }

    private bool Attempt()
    {
        pending.Reset(random);
        changes.Clear();
        Array.Clear(queued, 0, queued.Length);
        for (int i = 0; i < possible.Length; i++)
        {
            Array.Fill(possible[i], true);
            UpdateCell(i);
        }

        // Propagate even before the first choice, including grids with only one tile type.
        while (Propagate())
        {
            if (pending.Count == 0) return true;
            int index = pending.Min;
            double totalWeight = 0;
            for (int i = 0; i < tiles.Length; i++)
                if (possible[index][i]) totalWeight += weights[i];

            double roll = random.NextDouble() * totalWeight;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (!possible[index][i]) continue;
                roll -= weights[i];
                if (roll >= 0) continue;
                Array.Clear(possible[index], 0, tiles.Length);
                possible[index][i] = true;
                break;
            }
            UpdateCell(index);
        }
        return false;
    }

    private bool UpdateCell(int index)
    {
        double total = 0, weightedLog = 0;
        int count = 0;
        bool[] options = possible[index];
        for (int i = 0; i < options.Length; i++)
        {
            if (!options[i]) continue;
            total += weights[i];
            weightedLog += weightLogs[i];
            count++;
        }
        if (count == 0) return false;
        if (count > 1)
        {
            pending.Set(index, Math.Log(total) - weightedLog / total);
        }
        else pending.Remove(index);
        if (!queued[index])
        {
            queued[index] = true;
            changes.Enqueue(index);
        }
        return true;
    }

    private bool Propagate()
    {
        while (changes.Count > 0)
        {
            int index = changes.Dequeue();
            queued[index] = false;
            int x = index % width, y = index / width;
            if (y + 1 < height && !Restrict(index, index + width, 0)) return false;
            if (x + 1 < width && !Restrict(index, index + 1, 1)) return false;
            if (y > 0 && !Restrict(index, index - width, 2)) return false;
            if (x > 0 && !Restrict(index, index - 1, 3)) return false;
        }
        return true;
    }

    private bool Restrict(int source, int target, int direction)
    {
        if (++stamp == int.MaxValue)
        {
            Array.Clear(socketStamp, 0, socketStamp.Length);
            stamp = 1;
        }

        bool[] from = possible[source], to = possible[target];
        int[] outgoing = socketIds[direction];
        for (int i = 0; i < from.Length; i++)
            if (from[i]) socketStamp[outgoing[i]] = stamp;

        bool changed = false;
        int[] incoming = socketIds[(direction + 2) % 4];
        for (int i = 0; i < to.Length; i++)
        {
            if (!to[i] || socketStamp[incoming[i]] == stamp) continue;
            to[i] = false;
            changed = true;
        }
        return !changed || UpdateCell(target);
    }
}
