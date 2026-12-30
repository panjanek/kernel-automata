using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Analysis;

/// <summary>
/// Finds connected bodies in a world with three dimensions. Follows the same rules as <see cref="BlobFinder"/>, but
/// surfaces take the place of outlines, cavities that of holes, and tunnels that of meshes.
/// </summary>
internal static class VolumeBlobs
{
    /// <summary>Smaller bodies and cavities are ignored. Cubic world units.</summary>
    private const double MinimumVolume = 30, MinimumCavity = 8;

    /// <summary>As for flat worlds: a cavity this many times larger than what is in it does not belong to it.</summary>
    private const double RoomyCavity = 20;

    /// <summary>Counting the faces of cells makes a surface larger by 3/2 on average over all directions.</summary>
    private const double FaceArea = 2.0 / 3;

    /// <summary>Bodies with a smaller stretch are round enough, so nobody has to look for bumps.</summary>
    private const double Compact = 1.5;

    /// <summary>Less than this share of a body cannot stand for the whole.</summary>
    private const double Mostly = 0.4;

    public static BlobMap Find(byte[] matter, int offset, Grid grid, double scale)
    {
        // a search looks at millions of worlds, so the large arrays are used again and again
        bool[] region = ArrayPool<bool>.Shared.Rent(grid.Cells);
        int[] pieceAt = ArrayPool<int>.Shared.Rent(grid.Cells);
        Cell[] cells = ArrayPool<Cell>.Shared.Rent(grid.Cells);
        try
        {
            Array.Clear(pieceAt, 0, grid.Cells);
            Widen(matter, offset, grid, (int)Math.Round(BlobFinder.JoinDistance * scale / 2), region.AsSpan(0, grid.Cells));
            return Find(matter, offset, grid, grid.PixelsPerUnit(scale), region, pieceAt, cells);
        }
        finally
        {
            ArrayPool<bool>.Shared.Return(region);
            ArrayPool<int>.Shared.Return(pieceAt);
            ArrayPool<Cell>.Shared.Return(cells);
        }
    }

    /// <param name="region">Where bodies are, with gaps closed. Will be empty in the end.</param>
    /// <param name="pieceAt">Zeros; will hold the index of the piece plus 1.</param>
    /// <param name="cells">Room for the cells of all pieces, one after the other.</param>
    private static BlobMap Find(byte[] matter, int offset, Grid grid, double unit, bool[] region, int[] pieceAt, Cell[] cells)
    {
        var (width, height, depth) = grid;
        int layer = width * height, used = 0;
        int minimum = (int)Math.Ceiling(MinimumVolume * unit), minimumCavity = (int)Math.Ceiling(MinimumCavity * unit);
        var pieces = new List<Piece>();
        int open = cells.Length; // cells to visit lie at the end of the same array; every cell comes only once, so there is room
        for (int start = 0; ; start++)
        {
            int next = region.AsSpan(start, grid.Cells - start).IndexOf(true);
            if (next < 0) break;
            start += next;
            int first = used, area = 0, label = pieces.Count + 1;
            Visit(start, start % width, start / width % height, start / layer);
            while (open < cells.Length)
            {
                var c = cells[open++];
                cells[used++] = c;
                int x = Wrap(c.X, width), y = Wrap(c.Y, height) * width, z = Wrap(c.Z, depth) * layer;
                if (matter[offset + z + y + x] > BlobFinder.Threshold) area++;
                Visit(z + y + (x == width - 1 ? 0 : x + 1), c.X + 1, c.Y, c.Z);
                Visit(z + y + (x == 0 ? width : x) - 1, c.X - 1, c.Y, c.Z);
                Visit(z + (y == layer - width ? 0 : y + width) + x, c.X, c.Y + 1, c.Z);
                Visit(z + (y == 0 ? layer : y) - width + x, c.X, c.Y - 1, c.Z);
                Visit((z == grid.Cells - layer ? 0 : z + layer) + y + x, c.X, c.Y, c.Z + 1);
                Visit((z == 0 ? grid.Cells : z) - layer + y + x, c.X, c.Y, c.Z - 1);
            }
            pieces.Add(new Piece { Cells = new ArraySegment<Cell>(cells, first, used - first), Area = area, Label = label });

            void Visit(int i, int x, int y, int z)
            {
                if (!region[i]) return;
                region[i] = false;
                pieceAt[i] = label;
                cells[--open] = new Cell(x, y, z);
            }
        }

        // the largest first, so that a piece inside a piece inside a piece ends up in the outermost one
        foreach (var piece in pieces.Where(p => p.Area >= minimum).OrderByDescending(p => p.Cells.Count)) Shape(piece);

        var labels = new int[grid.Cells];
        var blobs = new List<Blob>();
        var members = pieces.ToLookup(p => p.Outermost);
        foreach (var piece in pieces)
            if (piece.Host == null && piece.Area >= minimum)
                blobs.Add(Describe(piece, [.. members[piece]], blobs.Count + 1));
        return new BlobMap(labels, blobs);

        int Index(Cell c) => (Wrap(c.Z, depth) * height + Wrap(c.Y, height)) * width + Wrap(c.X, width);

        void Shape(Piece piece)
        {
            var own = piece.Cells.AsSpan();
            Cell low = own[0], high = low;
            foreach (var c in own)
            {
                low = new Cell(Math.Min(low.X, c.X), Math.Min(low.Y, c.Y), Math.Min(low.Z, c.Z));
                high = new Cell(Math.Max(high.X, c.X), Math.Max(high.Y, c.Y), Math.Max(high.Z, c.Z));
            }
            piece.Spans = high.X - low.X >= width - 1 || high.Y - low.Y >= height - 1 || high.Z - low.Z >= depth - 1;

            // Euler: bodies - tunnels + cavities = cells - pairs + squares - cubes
            long euler = own.Length;
            int faces = 6 * own.Length, label = piece.Label;
            foreach (var c in own)
            {
                int x = Wrap(c.X, width), y = Wrap(c.Y, height) * width, z = Wrap(c.Z, depth) * layer;
                int right = Wrap(c.X + 1, width), down = Wrap(c.Y + 1, height) * width, far = Wrap(c.Z + 1, depth) * layer;
                bool hasX = pieceAt[z + y + right] == label, hasY = pieceAt[z + down + x] == label, hasZ = pieceAt[far + y + x] == label;
                int pairs = (hasX ? 1 : 0) + (hasY ? 1 : 0) + (hasZ ? 1 : 0);
                euler -= pairs;
                faces -= 2 * pairs;
                if (pairs < 2) continue;
                bool xy = hasX && hasY && pieceAt[z + down + right] == label, xz = hasX && hasZ && pieceAt[far + y + right] == label,
                    yz = hasY && hasZ && pieceAt[far + down + x] == label;
                euler += (xy ? 1 : 0) + (xz ? 1 : 0) + (yz ? 1 : 0) - (xy && xz && yz && pieceAt[far + down + right] == label ? 1 : 0);
            }
            int filled = own.Length;
            Func<double?>? core = null;
            if (!piece.Spans) (piece.Cavities, filled, faces, core) = Inside(piece, low, high, faces);
            piece.Tunnels = (int)Math.Max(0, 1 + piece.AllCavities - euler);
            double surface = faces * FaceArea;
            piece.Stretch = surface * surface * surface / (36 * Math.PI * filled * filled);
            if (piece.Stretch > Compact && core?.Invoke() is { } withoutBumps)
                piece.Stretch = Math.Clamp(withoutBumps, Compact, piece.Stretch);
        }

        // cavities, the volume with cavities, the number of faces towards the outside, and the stretch without bumps
        (int Cavities, int Filled, int Faces, Func<double?> Core) Inside(Piece piece, Cell low, Cell high, int allFaces)
        {
            const byte Body = 1, Outside = 2;
            int w = high.X - low.X + 3, h = high.Y - low.Y + 3, d = high.Z - low.Z + 3; // with an empty frame, so the outside is connected
            var box = new byte[w * h * d];
            foreach (var c in piece.Cells) box[((c.Z - low.Z + 1) * h + c.Y - low.Y + 1) * w + c.X - low.X + 1] = Body;

            var runs = EmptyRuns(box, w, h, d);
            int outside = 0, large = 0, faces = allFaces;
            foreach (var run in runs)
            {
                if (run.Group != 0) continue;
                box.AsSpan(run.From, run.Length).Fill(Outside);
                outside += run.Length;
            }
            foreach (var cavity in runs.Where(r => r.Group != 0).GroupBy(r => r.Group))
            {
                piece.AllCavities++;
                Cell[] empty = [.. cavity.SelectMany(r => Enumerable.Range(r.From, r.Length)).Select(j => new Cell(j % w + low.X - 1, j / w % h + low.Y - 1, j / w / h + low.Z - 1))];
                if (empty.Length >= minimumCavity) large++;
                Enclose(piece, empty);
            }
            if (piece.AllCavities > 0)
            {
                faces = 0;
                foreach (var c in piece.Cells)
                {
                    int i = ((c.Z - low.Z + 1) * h + c.Y - low.Y + 1) * w + c.X - low.X + 1;
                    faces += (box[i - 1] == Outside ? 1 : 0) + (box[i + 1] == Outside ? 1 : 0) + (box[i - w] == Outside ? 1 : 0) + (box[i + w] == Outside ? 1 : 0)
                        + (box[i - w * h] == Outside ? 1 : 0) + (box[i + w * h] == Outside ? 1 : 0);
                }
            }
            return (large, box.Length - outside, faces, () => StretchOfCore(Array.ConvertAll(box, b => b != Outside), w, h));
        }

        // takes over what lies in a cavity
        void Enclose(Piece host, Cell[] cavity)
        {
            var found = new Dictionary<int, Cell>();
            foreach (var c in cavity)
                if (pieceAt[Index(c)] is var p and > 0) found.TryAdd(p - 1, c);
            if (found.Count == 0 || cavity.Length > RoomyCavity * found.Keys.Sum(p => pieces[p].Area)) return;
            foreach (var (index, c) in found)
            {
                var inner = pieces[index];
                if (inner.Host != null || host.Outermost == inner) continue;
                var same = inner.Cells.First(i => Index(i) == Index(c));
                inner.Host = host;
                inner.Move = new Cell(c.X - same.X, c.Y - same.Y, c.Z - same.Z);
            }
        }

        Blob Describe(Piece outer, Piece[] all, int label)
        {
            int area = 0;
            double mass = 0;
            double x = 0, y = 0, z = 0, xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
            foreach (var piece in all)
            {
                var move = piece.MoveToOutermost();
                foreach (var c in piece.Cells)
                {
                    int i = Index(c);
                    double m = matter[offset + i];
                    if (m <= BlobFinder.Threshold) continue;
                    labels[i] = label;
                    area++;
                    mass += m;
                    double px = c.X + move.X, py = c.Y + move.Y, pz = c.Z + move.Z;
                    x += m * px;
                    y += m * py;
                    z += m * pz;
                    xx += m * px * px;
                    yy += m * py * py;
                    zz += m * pz * pz;
                    xy += m * px * py;
                    xz += m * px * pz;
                    yz += m * py * pz;
                }
            }
            (x, y, z) = (x / mass, y / mass, z / mass);
            var (longest, shortest) = Extremes(xx / mass - x * x, yy / mass - y * y, zz / mass - z * z, xy / mass - x * y, xz / mass - x * z, yz / mass - y * z);
            return new Blob(Wrap(x, width), Wrap(y, height), area, Math.Sqrt(longest / Math.Max(shortest, 1e-6)),
                outer.Stretch, outer.Cavities, outer.Tunnels, outer.Spans) { Z = Wrap(z, depth) };
        }
    }

    /// <summary>
    /// The volume of the body without bumps, hairs and loose skins, compared with the widest ball that fits into it. What a
    /// ball of half that width cannot reach from inside counts as such.
    /// </summary>
    /// <returns>Null when most of it is that thin.</returns>
    private static double? StretchOfCore(bool[] inside, int w, int h)
    {
        float[] depth = Distances(Array.ConvertAll(inside, i => !i), inside, w, h);
        double widest = depth.Max() - 0.5, half = widest / 2;
        float[] outOfCore = Distances(Array.ConvertAll(depth, d => d > half), inside, w, h);
        int core = 0;
        for (int i = 0; i < inside.Length; i++) core += inside[i] && outOfCore[i] <= half ? 1 : 0;
        return core < Mostly * inside.Count(i => i) ? null : core / (4 * Math.PI / 3 * widest * widest * widest);
    }

    /// <summary>
    /// The way to the nearest marked cell, by steps to neighbours, straight and diagonal. That is exact in 26 directions and
    /// up to a tenth too long in the others.
    /// </summary>
    /// <param name="inside">Cells for which it is wanted, none of them at the edge of the box.</param>
    private static float[] Distances(bool[] marked, bool[] inside, int w, int h)
    {
        float edge = MathF.Sqrt(2), corner = MathF.Sqrt(3);
        int layer = w * h, size = Vector<float>.Count;
        var way = Array.ConvertAll(marked, m => m ? 0 : float.MaxValue);
        var wall = new float[way.Length]; // cells outside keep what they have
        for (int i = 0; i < way.Length; i++) wall[i] = inside[i] ? 0 : way[i];
        for (int row = layer + w; row < way.Length - layer - w; row += w)
        {
            FromRows(row, -1);
            for (int i = row + 1; i < row + w - 1; i++)
                if (inside[i]) way[i] = Math.Min(way[i], way[i - 1] + 1);
        }
        for (int row = way.Length - layer - 2 * w; row >= layer + w; row -= w)
        {
            FromRows(row, 1);
            for (int i = row + w - 2; i > row; i--)
                if (inside[i]) way[i] = Math.Min(way[i], way[i + 1] + 1);
        }
        return Array.ConvertAll(way, v => v == float.MaxValue ? 0 : v);

        // the four neighbouring rows that were done before, many cells at once
        void FromRows(int row, int side)
        {
            int i = row + 1, end = row + w - 1;
            if (end - i >= size)
                for (; i < end; i += size)
                {
                    int at = Math.Min(i, end - size); // the last ones overlap, which changes nothing
                    var straight = Vector.Min(Load(at + side * w), Load(at + side * layer));
                    var acrossEdge = Vector.Min(Vector.Min(Sides(at + side * w), Sides(at + side * layer)), Vector.Min(Load(at + side * layer - w), Load(at + side * layer + w)));
                    var acrossCorner = Vector.Min(Sides(at + side * layer - w), Sides(at + side * layer + w));
                    var nearest = Vector.Min(Load(at), Vector.Min(straight + Vector<float>.One, Vector.Min(acrossEdge + new Vector<float>(edge), acrossCorner + new Vector<float>(corner))));
                    Vector.Max(nearest, new Vector<float>(wall, at)).CopyTo(way, at);
                }
            for (; i < end; i++)
            {
                if (!inside[i]) continue;
                int back = i + side * w, next = i + side * layer;
                float straight = Math.Min(way[back], way[next]);
                float acrossEdge = Math.Min(Math.Min(Math.Min(way[back - 1], way[back + 1]), Math.Min(way[next - 1], way[next + 1])), Math.Min(way[next - w], way[next + w]));
                float acrossCorner = Math.Min(Math.Min(way[next - w - 1], way[next - w + 1]), Math.Min(way[next + w - 1], way[next + w + 1]));
                way[i] = Math.Min(way[i], Math.Min(straight + 1, Math.Min(acrossEdge + edge, acrossCorner + corner)));
            }

            Vector<float> Load(int at) => new(way, at);
            Vector<float> Sides(int at) => Vector.Min(Load(at - 1), Load(at + 1));
        }
    }

    /// <summary>
    /// The empty cells of a box as runs along the rows. Cells that touch at a corner are connected, because cells of a body
    /// are not. The group that holds the first cell is number 0.
    /// </summary>
    private static Run[] EmptyRuns(byte[] box, int w, int h, int d)
    {
        var runs = new List<Run>();
        var parent = new List<int>();
        var firstOf = new int[h * d + 1]; // the first run of every row
        for (int row = 0; row < h * d; row++)
        {
            firstOf[row] = runs.Count;
            for (int x = 0; x < w; x++)
            {
                if (box[row * w + x] != 0) continue;
                int length = box.AsSpan(row * w + x, w - x).IndexOfAnyExcept((byte)0);
                if (length < 0) length = w - x;
                parent.Add(runs.Count);
                runs.Add(new Run(row * w + x, length, 0));
                x += length;
            }
            int y = row % h, z = row / h;
            if (y > 0) Connect(row, row - 1);
            for (int other = Math.Max(0, y - 1); z > 0 && other <= Math.Min(h - 1, y + 1); other++) Connect(row, (z - 1) * h + other);
        }
        return [.. runs.Select((r, i) => r with { Group = Root(i) })];

        void Connect(int row, int earlier)
        {
            for (int a = firstOf[row], b = firstOf[earlier], end = firstOf[earlier + 1]; a < runs.Count && b < end;)
            {
                int from = runs[a].From - row * w, to = from + runs[a].Length, otherFrom = runs[b].From - earlier * w, otherTo = otherFrom + runs[b].Length;
                if (from <= otherTo && otherFrom <= to)
                {
                    int p = Root(a), q = Root(b);
                    parent[Math.Max(p, q)] = Math.Min(p, q);
                }
                if (to < otherTo) a++;
                else b++;
            }
        }

        int Root(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
    }

    /// <summary>All cells within the given distance of matter along every axis, which closes narrow gaps.</summary>
    private static void Widen(byte[] matter, int offset, Grid grid, int distance, Span<bool> result)
    {
        var (width, height, depth) = grid;
        var dense = matter.AsSpan(offset, result.Length);
        var there = MemoryMarshal.AsBytes(result);
        int done = 0;
        for (; done <= result.Length - Vector<byte>.Count; done += Vector<byte>.Count)
            (Vector.GreaterThan(new Vector<byte>(dense[done..]), new Vector<byte>(BlobFinder.Threshold)) & Vector<byte>.One).CopyTo(there[done..]);
        for (; done < result.Length; done++) result[done] = dense[done] > BlobFinder.Threshold;
        if (distance == 0) return;
        bool[] copy = ArrayPool<bool>.Shared.Rent(result.Length);
        var from = copy.AsSpan(0, result.Length);
        foreach (var (stride, size) in new[] { (1, width), (width, height), (width * height, depth) })
        {
            result.CopyTo(from);
            int line = stride * size, reach = Math.Min(distance, size - 1);
            for (int start = 0; start < result.Length; start += line)
                for (int way = 1; way <= reach; way++)
                {
                    int moved = way * stride;
                    Add(result.Slice(start + moved, line - moved), from.Slice(start, line - moved));
                    Add(result.Slice(start, moved), from.Slice(start + line - moved, moved));
                    Add(result.Slice(start, line - moved), from.Slice(start + moved, line - moved));
                    Add(result.Slice(start + line - moved, moved), from.Slice(start, moved));
                }
        }
        ArrayPool<bool>.Shared.Return(copy);

        static void Add(Span<bool> region, ReadOnlySpan<bool> more)
        {
            var to = MemoryMarshal.AsBytes(region);
            var from = MemoryMarshal.AsBytes(more);
            int i = 0;
            for (; i <= to.Length - Vector<byte>.Count; i += Vector<byte>.Count)
                (new Vector<byte>(to[i..]) | new Vector<byte>(from[i..])).CopyTo(to[i..]);
            for (; i < to.Length; i++) to[i] |= from[i];
        }
    }

    /// <summary>Largest and smallest eigenvalue of a symmetric 3 x 3 matrix.</summary>
    private static (double Largest, double Smallest) Extremes(double xx, double yy, double zz, double xy, double xz, double yz)
    {
        double mean = (xx + yy + zz) / 3, off = xy * xy + xz * xz + yz * yz;
        double p = Math.Sqrt(((xx - mean) * (xx - mean) + (yy - mean) * (yy - mean) + (zz - mean) * (zz - mean) + 2 * off) / 6);
        if (p < 1e-12) return (mean, mean);
        double a = (xx - mean) / p, b = (yy - mean) / p, c = (zz - mean) / p, u = xy / p, v = xz / p, w = yz / p;
        double angle = Math.Acos(Math.Clamp((a * (b * c - w * w) - u * (u * c - w * v) + v * (u * w - b * v)) / 2, -1, 1)) / 3;
        return (mean + 2 * p * Math.Cos(angle), mean + 2 * p * Math.Cos(angle + 2 * Math.PI / 3));
    }

    private static int Wrap(int v, int size) => (uint)v < (uint)size ? v : ((v % size) + size) % size;

    private static double Wrap(double v, int size) => ((v % size) + size) % size;

    private sealed class Piece
    {
        public required ArraySegment<Cell> Cells { get; init; }

        /// <summary>What the map of pieces holds where it lies.</summary>
        public required int Label { get; init; }

        /// <summary>Without the cells that were only added to close gaps.</summary>
        public required int Area { get; init; }

        public double Stretch;
        public int Cavities, AllCavities, Tunnels;
        public bool Spans;

        /// <summary>The piece around this one, and the way from the coordinates of this one to those of the host.</summary>
        public Piece? Host;
        public Cell Move;

        public Piece Outermost => Host?.Outermost ?? this;

        public Cell MoveToOutermost()
        {
            if (Host == null) return default;
            var way = Host.MoveToOutermost();
            return new Cell(way.X + Move.X, way.Y + Move.Y, way.Z + Move.Z);
        }
    }

    /// <summary>Not wrapped, so that the cells of one piece lie side by side.</summary>
    private readonly record struct Cell(int X, int Y, int Z);

    /// <summary>Neighbouring cells of one row of a box.</summary>
    private readonly record struct Run(int From, int Length, int Group);
}
