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
        var (width, height, depth) = grid;
        double unit = grid.PixelsPerUnit(scale);
        int minimum = (int)Math.Ceiling(MinimumVolume * unit), minimumCavity = (int)Math.Ceiling(MinimumCavity * unit);
        var region = Widen(matter, offset, grid, (int)Math.Round(BlobFinder.JoinDistance * scale / 2));
        var pieceAt = new int[grid.Cells]; // index of the piece plus 1
        var pieces = new List<Piece>();
        var open = new Stack<Cell>();
        for (int start = 0; start < region.Length; start++)
        {
            if (!region[start]) continue;
            var piece = new Piece();
            VisitCell(new Cell(start % width, start / width % height, start / width / height));
            while (open.TryPop(out var c))
            {
                piece.Cells.Add(c);
                int i = Index(c);
                if (matter[offset + i] > BlobFinder.Threshold) piece.Area++;
                VisitCell(new Cell(c.X + 1, c.Y, c.Z));
                VisitCell(new Cell(c.X - 1, c.Y, c.Z));
                VisitCell(new Cell(c.X, c.Y + 1, c.Z));
                VisitCell(new Cell(c.X, c.Y - 1, c.Z));
                VisitCell(new Cell(c.X, c.Y, c.Z + 1));
                VisitCell(new Cell(c.X, c.Y, c.Z - 1));
            }
            pieces.Add(piece);

            void VisitCell(Cell c)
            {
                int i = Index(c);
                if (!region[i]) return;
                region[i] = false;
                pieceAt[i] = pieces.Count + 1;
                open.Push(c);
            }
        }

        // the largest first, so that a piece inside a piece inside a piece ends up in the outermost one
        foreach (var piece in pieces.Where(p => p.Area >= minimum).OrderByDescending(p => p.Cells.Count)) Shape(piece, pieces.IndexOf(piece) + 1);

        var labels = new int[grid.Cells];
        var blobs = new List<Blob>();
        var members = pieces.ToLookup(p => p.Outermost);
        foreach (var piece in pieces)
            if (piece.Host == null && piece.Area >= minimum)
                blobs.Add(Describe(piece, [.. members[piece]], blobs.Count + 1));
        return new BlobMap(labels, blobs);

        int Index(Cell c) => (Wrap(c.Z, depth) * height + Wrap(c.Y, height)) * width + Wrap(c.X, width);

        void Shape(Piece piece, int label)
        {
            Cell low = piece.Cells[0], high = low;
            foreach (var c in piece.Cells)
            {
                low = new Cell(Math.Min(low.X, c.X), Math.Min(low.Y, c.Y), Math.Min(low.Z, c.Z));
                high = new Cell(Math.Max(high.X, c.X), Math.Max(high.Y, c.Y), Math.Max(high.Z, c.Z));
            }
            piece.Spans = high.X - low.X >= width - 1 || high.Y - low.Y >= height - 1 || high.Z - low.Z >= depth - 1;
            int cavities = 0, filled = piece.Cells.Count, faces;
            Func<double?>? core = null;
            if (piece.Spans)
                faces = piece.Cells.Sum(c => Sides(c).Count(n => pieceAt[Index(n)] != label));
            else
                (cavities, filled, faces, core) = Inside(piece, low, high);

            // Euler: bodies - tunnels + cavities = cells - pairs + squares - cubes
            long euler = 0;
            foreach (var c in piece.Cells)
            {
                bool Has(int dx, int dy, int dz) => pieceAt[Index(new Cell(c.X + dx, c.Y + dy, c.Z + dz))] == label;
                bool x = Has(1, 0, 0), y = Has(0, 1, 0), z = Has(0, 0, 1);
                bool xy = x && y && Has(1, 1, 0), xz = x && z && Has(1, 0, 1), yz = y && z && Has(0, 1, 1);
                euler += 1 - (x ? 1 : 0) - (y ? 1 : 0) - (z ? 1 : 0) + (xy ? 1 : 0) + (xz ? 1 : 0) + (yz ? 1 : 0) - (xy && xz && yz && Has(1, 1, 1) ? 1 : 0);
            }
            piece.Tunnels = (int)Math.Max(0, 1 + piece.AllCavities - euler);
            piece.Cavities = cavities;
            double surface = faces * FaceArea;
            piece.Stretch = surface * surface * surface / (36 * Math.PI * filled * filled);
            if (piece.Stretch > Compact && core?.Invoke() is { } withoutBumps)
                piece.Stretch = Math.Clamp(withoutBumps, Compact, piece.Stretch);
        }

        // cavities, the volume with cavities, the number of faces towards the outside, and the stretch without bumps
        (int Cavities, int Filled, int Faces, Func<double?> Core) Inside(Piece piece, Cell low, Cell high)
        {
            const byte Empty = 0, Body = 1, Outside = 2, Cavity = 3;
            int w = high.X - low.X + 3, h = high.Y - low.Y + 3, d = high.Z - low.Z + 3; // with an empty frame, so the outside is connected
            var box = new byte[w * h * d];
            foreach (var c in piece.Cells) box[((c.Z - low.Z + 1) * h + c.Y - low.Y + 1) * w + c.X - low.X + 1] = Body;
            var stack = new Stack<int>();
            int outside = Flood(0, Outside).Count, large = 0, faces = 0;
            for (int i = 0; i < box.Length; i++)
            {
                if (box[i] == Empty)
                {
                    var cavity = Flood(i, Cavity);
                    piece.AllCavities++;
                    if (cavity.Count >= minimumCavity) large++;
                    Enclose(piece, [.. cavity.Select(j => new Cell(j % w + low.X - 1, j / w % h + low.Y - 1, j / w / h + low.Z - 1))]);
                }
                if (box[i] != Body) continue;
                foreach (int step in new[] { 1, w, w * h })
                    faces += (box[i - step] == Outside ? 1 : 0) + (box[i + step] == Outside ? 1 : 0);
            }
            return (large, box.Length - outside, faces, () => StretchOfCore([.. box.Select(b => b != Outside)], w, h));

            // empty cells that touch at a corner are connected, because cells of a body are not
            List<int> Flood(int from, byte mark)
            {
                var cells = new List<int>();
                box[from] = mark;
                stack.Push(from);
                while (stack.TryPop(out int i))
                {
                    cells.Add(i);
                    int x = i % w, y = i / w % h, z = i / w / h;
                    for (int nz = Math.Max(0, z - 1); nz <= Math.Min(d - 1, z + 1); nz++)
                        for (int ny = Math.Max(0, y - 1); ny <= Math.Min(h - 1, y + 1); ny++)
                            for (int nx = Math.Max(0, x - 1); nx <= Math.Min(w - 1, x + 1); nx++)
                            {
                                int j = (nz * h + ny) * w + nx;
                                if (box[j] != Empty) continue;
                                box[j] = mark;
                                stack.Push(j);
                            }
                }
                return cells;
            }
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
            var first = new double[3];
            var second = new double[3, 3];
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
                    double[] p = [c.X + move.X, c.Y + move.Y, c.Z + move.Z];
                    for (int a = 0; a < 3; a++)
                    {
                        first[a] += m * p[a];
                        for (int b = a; b < 3; b++) second[a, b] += m * p[a] * p[b];
                    }
                }
            }
            double[] center = [.. first.Select(v => v / mass)];
            double Spread(int a, int b) => second[a, b] / mass - center[a] * center[b];
            var (longest, shortest) = Extremes(Spread(0, 0), Spread(1, 1), Spread(2, 2), Spread(0, 1), Spread(0, 2), Spread(1, 2));
            return new Blob(Wrap(center[0], width), Wrap(center[1], height), area, Math.Sqrt(longest / Math.Max(shortest, 1e-6)),
                outer.Stretch, outer.Cavities, outer.Tunnels, outer.Spans) { Z = Wrap(center[2], depth) };
        }
    }

    /// <summary>
    /// The volume of the body without bumps, hairs and loose skins, compared with the widest ball that fits into it. What a
    /// ball of half that width cannot reach from inside counts as such.
    /// </summary>
    /// <returns>Null when most of it is that thin.</returns>
    private static double? StretchOfCore(bool[] inside, int w, int h)
    {
        float[] depth = Distances([.. inside.Select(i => !i)], inside, w, h);
        double widest = depth.Max() - 0.5, half = widest / 2;
        float[] outOfCore = Distances([.. depth.Select(d => d > half)], inside, w, h);
        int core = Enumerable.Range(0, inside.Length).Count(i => inside[i] && outOfCore[i] <= half);
        return core < Mostly * inside.Count(i => i) ? null : core / (4 * Math.PI / 3 * widest * widest * widest);
    }

    /// <summary>
    /// The way to the nearest marked cell, by steps to neighbours, straight and diagonal. That is exact in 26 directions and
    /// up to a tenth too long in the others.
    /// </summary>
    /// <param name="inside">Cells for which it is wanted, none of them at the edge of the box.</param>
    private static float[] Distances(bool[] marked, bool[] inside, int w, int h)
    {
        var steps = new List<(int Offset, float Length)>();
        for (int dz = -1; dz <= 0; dz++)
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    if ((dz * 3 + dy) * 3 + dx < 0) steps.Add(((dz * h + dy) * w + dx, MathF.Sqrt(dx * dx + dy * dy + dz * dz)));
        var way = Array.ConvertAll(marked, m => m ? 0 : float.MaxValue);
        for (int i = 0; i < way.Length; i++)
            if (inside[i])
                foreach (var (offset, length) in steps) way[i] = Math.Min(way[i], way[i + offset] + length);
        for (int i = way.Length - 1; i >= 0; i--)
            if (inside[i])
                foreach (var (offset, length) in steps) way[i] = Math.Min(way[i], way[i - offset] + length);
        return Array.ConvertAll(way, v => v == float.MaxValue ? 0 : v);
    }

    private static IEnumerable<Cell> Sides(Cell c) =>
        [c with { X = c.X + 1 }, c with { X = c.X - 1 }, c with { Y = c.Y + 1 }, c with { Y = c.Y - 1 }, c with { Z = c.Z + 1 }, c with { Z = c.Z - 1 }];

    /// <summary>All cells within the given distance of matter along every axis, which closes narrow gaps.</summary>
    private static bool[] Widen(byte[] matter, int offset, Grid grid, int distance)
    {
        var (width, height, depth) = grid;
        var from = new bool[grid.Cells];
        for (int i = 0; i < from.Length; i++) from[i] = matter[offset + i] > BlobFinder.Threshold;
        if (distance == 0) return from;
        foreach (var (stride, size) in new[] { (1, width), (width, height), (width * height, depth) })
        {
            var to = (bool[])from.Clone();
            for (int i = 0; i < from.Length; i++)
            {
                if (!from[i]) continue;
                int at = i / stride % size, start = i - at * stride;
                for (int d = -distance; d <= distance; d++) to[start + Wrap(at + d, size) * stride] = true;
            }
            from = to;
        }
        return from;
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
        public readonly List<Cell> Cells = [];

        /// <summary>Without the cells that were only added to close gaps.</summary>
        public int Area;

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
}
