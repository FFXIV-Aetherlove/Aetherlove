using System;
using System.Collections.Generic;

namespace AetherOS.Apps.Aetherling.Screens.Games.Booper;

/// <summary>One Lumi on the board. The id is stable for its whole life so the game can animate it
/// across falls; the kind is which of the six faces it wears.</summary>
internal sealed class BooperPiece
{
    private static int _nextId;

    public int Id { get; } = ++_nextId;

    public int Kind { get; set; }
}

/// <summary>A piece that moved down in a fall, with the row it came from (negative for one spawned above
/// the board, counting up from -1) and the row it landed on.</summary>
internal readonly record struct BooperFall(BooperPiece Piece, int Col, int FromRow, int ToRow);

/// <summary>What one pop did: the cells that left, in order, and everything that fell into the gaps.</summary>
internal sealed class BooperStep
{
    public List<(int Col, int Row, int Kind)> Cleared { get; } = [];

    public List<BooperFall> Falls { get; } = [];
}

/// <summary>Booper's board with no opinion about pictures, timing or animation. Any size up to
/// 15x18, any number of live kinds up to six. It finds groups, pops them, applies gravity with fresh
/// biased spawns, grows by a row and a column, reshuffles a dead board and sneezes it into clusters,
/// and reports every step as data. Nothing in here draws or sounds.</summary>
internal sealed class BooperBoard
{
    public const int MaxColumns = 15;
    public const int MaxRows = 18;

    private readonly BooperPiece?[,] _cells = new BooperPiece?[MaxColumns, MaxRows];
    private readonly bool[,] _seen = new bool[MaxColumns, MaxRows];
    private Random _rng = new();

    public int Columns { get; private set; } = GameScoring.BooperStartColumns;

    public int Rows { get; private set; } = GameScoring.BooperStartRows;

    /// <summary>How many kinds new Lumis may wear. Raising it never repaints the board.</summary>
    public int Kinds { get; private set; } = GameScoring.BooperStartKinds;

    public BooperPiece? this[int col, int row] => InBounds(col, row) ? _cells[col, row] : null;

    public bool InBounds(int col, int row) => col >= 0 && col < Columns && row >= 0 && row < Rows;

    /// <summary>A fresh board at the starting size and colour count, with at least two groups on it.</summary>
    public void Reset(Random rng)
    {
        _rng = rng;
        Columns = GameScoring.BooperStartColumns;
        Rows = GameScoring.BooperStartRows;
        Kinds = GameScoring.BooperStartKinds;
        for (var c = 0; c < MaxColumns; c++)
        {
            for (var r = 0; r < MaxRows; r++)
            {
                _cells[c, r] = null;
            }
        }
        for (var c = 0; c < Columns; c++)
        {
            for (var r = Rows - 1; r >= 0; r--)
            {
                _cells[c, r] = new BooperPiece { Kind = SpawnKind(c, r) };
            }
        }
        EnsureGroups();
    }

    public void AddKind()
    {
        Kinds = Math.Min(GameScoring.BooperMaxKinds, Kinds + 1);
    }

    /// <summary>A kind for a new Lumi at a cell: a settled orthogonal neighbour's kind with the match
    /// bias, else any live kind. The bias is what keeps a board tappable without a reshuffle.</summary>
    private int SpawnKind(int col, int row)
    {
        var bias = GameScoring.BooperMatchBiasBase + (GameScoring.BooperMatchBiasPerKind * (Kinds - GameScoring.BooperStartKinds));
        if (_rng.NextDouble() < bias)
        {
            Span<int> near = stackalloc int[3];
            var n = 0;
            if (InBounds(col, row + 1) && _cells[col, row + 1] is { } below)
            {
                near[n++] = below.Kind;
            }
            if (InBounds(col - 1, row) && _cells[col - 1, row] is { } left)
            {
                near[n++] = left.Kind;
            }
            if (InBounds(col + 1, row) && _cells[col + 1, row] is { } right)
            {
                near[n++] = right.Kind;
            }
            if (n > 0)
            {
                var pick = near[_rng.Next(n)];
                if (pick < Kinds)
                {
                    return pick;
                }
            }
        }
        return _rng.Next(Kinds);
    }

    /// <summary>The same-kind group a cell belongs to, four-connected, in flood order. Empty when the
    /// cell is empty; a single cell when it has no same-kind neighbour.</summary>
    public List<(int Col, int Row)> GroupAt(int col, int row)
    {
        var group = new List<(int, int)>();
        if (!InBounds(col, row) || _cells[col, row] is not { } start)
        {
            return group;
        }
        ClearSeen();
        var kind = start.Kind;
        var stack = new Stack<(int, int)>();
        stack.Push((col, row));
        _seen[col, row] = true;
        while (stack.Count > 0)
        {
            var (c, r) = stack.Pop();
            group.Add((c, r));
            Visit(c + 1, r, kind, stack);
            Visit(c - 1, r, kind, stack);
            Visit(c, r + 1, kind, stack);
            Visit(c, r - 1, kind, stack);
        }
        return group;
    }

    private void Visit(int c, int r, int kind, Stack<(int, int)> stack)
    {
        if (!InBounds(c, r) || _seen[c, r] || _cells[c, r] is not { } p || p.Kind != kind)
        {
            return;
        }
        _seen[c, r] = true;
        stack.Push((c, r));
    }

    private void ClearSeen()
    {
        for (var c = 0; c < Columns; c++)
        {
            for (var r = 0; r < Rows; r++)
            {
                _seen[c, r] = false;
            }
        }
    }

    /// <summary>Every poppable group on the board, each as its cells.</summary>
    public List<List<(int Col, int Row)>> Groups()
    {
        var groups = new List<List<(int, int)>>();
        var counted = new bool[Columns, Rows];
        for (var c = 0; c < Columns; c++)
        {
            for (var r = 0; r < Rows; r++)
            {
                if (counted[c, r] || _cells[c, r] is null)
                {
                    continue;
                }
                var group = GroupAt(c, r);
                foreach (var (gc, gr) in group)
                {
                    counted[gc, gr] = true;
                }
                if (group.Count >= 3)
                {
                    groups.Add(group);
                }
            }
        }
        return groups;
    }

    public bool HasGroup() => Groups().Count > 0;

    /// <summary>The biggest group on the board, for the idle hint. Null means the board is dead.</summary>
    public List<(int Col, int Row)>? FindLargestGroup()
    {
        List<(int, int)>? best = null;
        foreach (var group in Groups())
        {
            if (best is null || group.Count > best.Count)
            {
                best = group;
            }
        }
        return best;
    }

    /// <summary>Removes a group and lets everything above it fall, spawning biased Lumis into the gaps.</summary>
    public BooperStep Pop(List<(int Col, int Row)> group)
    {
        var step = new BooperStep();
        foreach (var (c, r) in group)
        {
            if (_cells[c, r] is { } p)
            {
                step.Cleared.Add((c, r, p.Kind));
                _cells[c, r] = null;
            }
        }
        ApplyGravity(step);
        return step;
    }

    private void ApplyGravity(BooperStep step)
    {
        for (var c = 0; c < Columns; c++)
        {
            var write = Rows - 1;
            for (var r = Rows - 1; r >= 0; r--)
            {
                if (_cells[c, r] is { } p)
                {
                    if (write != r)
                    {
                        _cells[c, write] = p;
                        _cells[c, r] = null;
                        step.Falls.Add(new BooperFall(p, c, r, write));
                    }
                    write--;
                }
            }
            var spawnFrom = -1;
            for (var r = write; r >= 0; r--)
            {
                var p = new BooperPiece { Kind = SpawnKind(c, r) };
                _cells[c, r] = p;
                step.Falls.Add(new BooperFall(p, c, spawnFrom, r));
                spawnFrom--;
            }
        }
    }

    /// <summary>One column on the right and one row at the bottom, dealt with the spawn bias. The
    /// existing cells keep their coordinates, so the game only has to zoom.</summary>
    public List<(int Col, int Row, BooperPiece Piece)> Grow()
    {
        var added = new List<(int, int, BooperPiece)>();
        if (Columns >= MaxColumns || Rows >= MaxRows)
        {
            return added;
        }
        Columns++;
        Rows++;
        var newCol = Columns - 1;
        var newRow = Rows - 1;
        for (var r = 0; r < Rows; r++)
        {
            var p = new BooperPiece { Kind = SpawnKind(newCol, r) };
            _cells[newCol, r] = p;
            added.Add((newCol, r, p));
        }
        for (var c = 0; c < newCol; c++)
        {
            var p = new BooperPiece { Kind = SpawnKind(c, newRow) };
            _cells[c, newRow] = p;
            added.Add((c, newRow, p));
        }
        EnsureGroups();
        return added;
    }

    /// <summary>Re-deals every kind until at least two groups exist, then paints one by hand if the
    /// dice never got there. Pieces keep their ids: the game re-reads the board wholesale after.</summary>
    public void Shuffle()
    {
        var kinds = new List<int>();
        for (var c = 0; c < Columns; c++)
        {
            for (var r = 0; r < Rows; r++)
            {
                if (_cells[c, r] is { } p)
                {
                    kinds.Add(p.Kind);
                }
            }
        }
        var guard = 0;
        do
        {
            for (var i = kinds.Count - 1; i > 0; i--)
            {
                var j = _rng.Next(i + 1);
                (kinds[i], kinds[j]) = (kinds[j], kinds[i]);
            }
            var k = 0;
            for (var c = 0; c < Columns; c++)
            {
                for (var r = 0; r < Rows; r++)
                {
                    if (_cells[c, r] is { } p)
                    {
                        p.Kind = kinds[k++];
                    }
                }
            }
            guard++;
        }
        while (Groups().Count < 2 && guard < 200);
        EnsureGroups();
    }

    /// <summary>Guarantees at least two groups by painting a vertical run of three somewhere, twice, when
    /// the board came up dead. Used after every deal so a dead board is impossible, not merely unlikely.</summary>
    private void EnsureGroups()
    {
        var guard = 0;
        while (Groups().Count < 2 && guard < 20)
        {
            var c = _rng.Next(Columns);
            var r = _rng.Next(Math.Max(1, Rows - 2));
            var kind = _rng.Next(Kinds);
            for (var i = 0; i < 3 && r + i < Rows; i++)
            {
                if (_cells[c, r + i] is { } p)
                {
                    p.Kind = kind;
                }
            }
            guard++;
        }
    }

    /// <summary>The sneeze: the same Lumis, landed as clusters. Random seeds grow into blobs of five to
    /// nine cells by breadth-first flood, each blob taking the next kind off the shuffled multiset, so
    /// nothing is created or lost and the board comes back a feast of groups.</summary>
    public void Sneeze()
    {
        var counts = new int[GameScoring.BooperMaxKinds];
        for (var c = 0; c < Columns; c++)
        {
            for (var r = 0; r < Rows; r++)
            {
                if (_cells[c, r] is { } p)
                {
                    counts[p.Kind]++;
                }
            }
        }

        var assigned = new int[Columns, Rows];
        var unassigned = new List<(int Col, int Row)>();
        for (var c = 0; c < Columns; c++)
        {
            for (var r = 0; r < Rows; r++)
            {
                assigned[c, r] = -1;
                if (_cells[c, r] is not null)
                {
                    unassigned.Add((c, r));
                }
            }
        }

        var queue = new Queue<(int, int)>();
        while (unassigned.Count > 0)
        {
            var seedIndex = _rng.Next(unassigned.Count);
            var seed = unassigned[seedIndex];
            var kind = RichestKind(counts);
            if (kind < 0)
            {
                break;
            }
            var target = Math.Min(counts[kind], 5 + _rng.Next(5));

            queue.Clear();
            queue.Enqueue(seed);
            Take(seed, kind);
            var placed = 1;
            while (queue.Count > 0 && placed < target)
            {
                var (c, r) = queue.Dequeue();
                Span<(int, int)> around = [(c + 1, r), (c - 1, r), (c, r + 1), (c, r - 1)];
                for (var i = around.Length - 1; i > 0; i--)
                {
                    var j = _rng.Next(i + 1);
                    (around[i], around[j]) = (around[j], around[i]);
                }
                foreach (var cell in around)
                {
                    if (placed >= target)
                    {
                        break;
                    }
                    var (nc, nr) = cell;
                    if (InBounds(nc, nr) && _cells[nc, nr] is not null && assigned[nc, nr] < 0)
                    {
                        Take(cell, kind);
                        placed++;
                        queue.Enqueue(cell);
                    }
                }
            }
        }

        for (var c = 0; c < Columns; c++)
        {
            for (var r = 0; r < Rows; r++)
            {
                if (_cells[c, r] is { } p && assigned[c, r] >= 0)
                {
                    p.Kind = assigned[c, r];
                }
            }
        }
        EnsureGroups();
        return;

        void Take((int Col, int Row) cell, int kind)
        {
            assigned[cell.Col, cell.Row] = kind;
            counts[kind]--;
            unassigned.Remove(cell);
        }
    }

    /// <summary>The kind with the most Lumis still to place, ties broken at random, so the blobs are
    /// dealt evenly and the last few cells never all fall to one colour.</summary>
    private int RichestKind(int[] counts)
    {
        var best = -1;
        var bestCount = 0;
        var ties = 0;
        for (var k = 0; k < counts.Length; k++)
        {
            if (counts[k] <= 0)
            {
                continue;
            }
            if (counts[k] > bestCount)
            {
                best = k;
                bestCount = counts[k];
                ties = 1;
            }
            else if (counts[k] == bestCount && _rng.Next(++ties) == 0)
            {
                best = k;
            }
        }
        return best;
    }
}
