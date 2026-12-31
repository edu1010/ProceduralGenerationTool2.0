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
    private readonly HashSet<string> sockets = new HashSet<string>(StringComparer.Ordinal);
    private readonly SortedSet<(double entropy, int tie, int index)> pending =
        new SortedSet<(double, int, int)>();
    private readonly (double entropy, int tie, int index)[] keys;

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
        keys = new (double, int, int)[possible.Length];
        for (int i = 0; i < possible.Length; i++)
            possible[i] = new bool[tiles.Length];
    }

    private bool Attempt()
    {
        pending.Clear();
        changes.Clear();
        Array.Clear(queued, 0, queued.Length);
        for (int i = 0; i < possible.Length; i++)
        {
            Array.Fill(possible[i], true);
            keys[i] = (0, random.Next(), i);
            UpdateCell(i);
        }

        // Propagate even before the first choice, including grids with only one tile type.
        while (Propagate())
        {
            if (pending.Count == 0) return true;
            int index = pending.Min.index;
            double totalWeight = 0;
            for (int i = 0; i < tiles.Length; i++)
                if (possible[index][i]) totalWeight += tiles[i].weight;

            double roll = random.NextDouble() * totalWeight;
            for (int i = 0; i < tiles.Length; i++)
            {
                if (!possible[index][i]) continue;
                roll -= tiles[i].weight;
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
        pending.Remove(keys[index]);
        double total = 0, weightedLog = 0;
        int count = 0;
        for (int i = 0; i < tiles.Length; i++)
        {
            if (!possible[index][i]) continue;
            int weight = tiles[i].weight;
            total += weight;
            weightedLog += weight * Math.Log(weight);
            count++;
        }
        if (count == 0) return false;
        if (count > 1)
        {
            keys[index].entropy = Math.Log(total) - weightedLog / total;
            pending.Add(keys[index]);
        }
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
        sockets.Clear();
        for (int i = 0; i < tiles.Length; i++)
            if (possible[source][i]) sockets.Add(tiles[i].Socket(direction));

        bool changed = false;
        int opposite = (direction + 2) % 4;
        for (int i = 0; i < tiles.Length; i++)
        {
            if (!possible[target][i] || sockets.Contains(tiles[i].Socket(opposite))) continue;
            possible[target][i] = false;
            changed = true;
        }
        return !changed || UpdateCell(target);
    }
}
