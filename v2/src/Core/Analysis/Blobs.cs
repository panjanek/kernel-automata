using KernelAutomata.Core.Model;

namespace KernelAutomata.Core.Analysis;

/// <summary>A connected region of matter with everything it encloses, such as a cell and its nucleus. Positions and lengths in pixels.</summary>
/// <param name="Elongation">Long axis / short axis of the ellipse with the same spread. Misses curled shapes.</param>
/// <param name="Stretch">
/// Outline² / (4π area): 1 for a disc, growing with length / width, also for curled worms. Holes are filled first, and
/// thin hairs on a thicker body do not count.
/// </param>
/// <param name="Holes">Enclosed empty areas: 1 for a ring or a cell with an empty middle.</param>
/// <param name="Meshes">Holes much wider than the strands around them: many in a net, none in the beads of a worm.</param>
/// <param name="Spans">Reaches around the whole world, so it has no meaningful position.</param>
/// <remarks>
/// In a volume Area is the volume, Stretch is surface³ / (36π volume²), which is 1 for a ball and 2 for a rod about 4 times
/// as long as thick; bumps and loose skins on a thicker body do not count. Holes are cavities without a way out, and Meshes are tunnels: 1 for a torus.
/// </remarks>
public sealed record Blob(double X, double Y, int Area, double Elongation, double Stretch, int Holes, int Meshes, bool Spans)
{
    public double Z { get; init; }
}

/// <param name="Labels">For every pixel 0 (empty) or the index of its blob plus 1.</param>
public sealed record BlobMap(int[] Labels, IReadOnlyList<Blob> Blobs);

/// <summary>Finds connected regions in a world that wraps around at its edges.</summary>
public static class BlobFinder
{
    /// <summary>Matter above a tenth of the full value counts.</summary>
    public const byte Threshold = 25;

    /// <summary>Pieces closer than this belong together. World units.</summary>
    public const double JoinDistance = 2;

    /// <summary>Smaller blobs are ignored. Square world units.</summary>
    public const double MinimumArea = 12;

    private const double MinimumHole = 4;

    /// <summary>Strands up to about this width are hairs when most of the creature is thicker. World units.</summary>
    private const double HairWidth = 4;

    /// <summary>
    /// Matter inside a hole belongs to the creature around it, unless the hole is this many times larger: then it is
    /// another creature that happens to be inside a loop.
    /// </summary>
    private const double RoomyHole = 20;

    /// <summary>A hole this many times wider than the strands around it is a mesh.</summary>
    private const double MeshWidth = 3;

    /// <summary>Counting pixel edges makes a curve longer by 4/π on average over all directions.</summary>
    private const double EdgeLength = Math.PI / 4;

    /// <param name="matter">One byte per pixel; the world starts at the offset.</param>
    public static BlobMap Find(byte[] matter, int offset, Grid grid, double scale) =>
        grid.IsFlat ? FindFlat(matter, offset, grid.Width, grid.Height, scale) : VolumeBlobs.Find(matter, offset, grid, scale);

    private static BlobMap FindFlat(byte[] matter, int offset, int width, int height, double scale)
    {
        int minimumArea = (int)Math.Ceiling(MinimumArea * scale * scale), minimumHole = (int)Math.Ceiling(MinimumHole * scale * scale);
        int hair = (int)Math.Round((HairWidth + JoinDistance) * scale / 2);
        var region = Widen(matter, offset, width, height, (int)Math.Round(JoinDistance * scale / 2));
        var pieceAt = new int[width * height]; // index of the piece plus 1
        var pieces = new List<Piece>();
        var open = new Stack<Cell>();
        for (int start = 0; start < region.Length; start++)
        {
            if (!region[start]) continue;
            var cells = new List<Cell>();
            int area = 0;
            Visit(start % width, start / width, 0, 0);
            while (open.TryPop(out var c))
            {
                cells.Add(c);
                pieceAt[c.Y * width + c.X] = pieces.Count + 1;
                if (matter[offset + c.Y * width + c.X] > Threshold) area++;
                if (c.X + 1 < width) Visit(c.X + 1, c.Y, c.ShiftX, c.ShiftY); else Visit(0, c.Y, c.ShiftX + width, c.ShiftY);
                if (c.X > 0) Visit(c.X - 1, c.Y, c.ShiftX, c.ShiftY); else Visit(width - 1, c.Y, c.ShiftX - width, c.ShiftY);
                if (c.Y + 1 < height) Visit(c.X, c.Y + 1, c.ShiftX, c.ShiftY); else Visit(c.X, 0, c.ShiftX, c.ShiftY + height);
                if (c.Y > 0) Visit(c.X, c.Y - 1, c.ShiftX, c.ShiftY); else Visit(c.X, height - 1, c.ShiftX, c.ShiftY - height);
            }
            pieces.Add(new Piece(cells, area));
        }

        // the largest first, so that a piece inside a piece inside a piece ends up in the outermost one
        foreach (var piece in pieces.Where(p => p.Area >= minimumArea).OrderByDescending(p => p.Cells.Count))
        {
            var (minX, maxX) = (piece.Cells.Min(c => c.X + c.ShiftX), piece.Cells.Max(c => c.X + c.ShiftX));
            var (minY, maxY) = (piece.Cells.Min(c => c.Y + c.ShiftY), piece.Cells.Max(c => c.Y + c.ShiftY));
            piece.Spans = maxX - minX >= width - 1 || maxY - minY >= height - 1;
            (piece.Stretch, piece.Holes, piece.Meshes) = piece.Spans
                ? OpenOutline(piece) : Outline(piece, minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        var labels = new int[width * height];
        var blobs = new List<Blob>();
        var members = pieces.ToLookup(p => p.Outermost);
        foreach (var piece in pieces)
            if (piece.Host == null && piece.Area >= minimumArea)
                blobs.Add(Describe(piece, [.. members[piece]], blobs.Count + 1));
        return new BlobMap(labels, blobs);

        void Visit(int x, int y, int shiftX, int shiftY)
        {
            ref bool unvisited = ref region[y * width + x];
            if (!unvisited) return;
            unvisited = false;
            open.Push(new Cell(x, y, shiftX, shiftY));
        }

        Blob Describe(Piece outer, Piece[] all, int label)
        {
            int area = 0;
            double mass = 0, mx = 0, my = 0, mxx = 0, myy = 0, mxy = 0;
            foreach (var piece in all)
            {
                var (moveX, moveY) = piece.MoveToOutermost();
                foreach (var c in piece.Cells)
                {
                    int i = c.Y * width + c.X;
                    double m = matter[offset + i];
                    if (m <= Threshold) continue;
                    labels[i] = label;
                    int x = c.X + c.ShiftX + moveX, y = c.Y + c.ShiftY + moveY;
                    area++;
                    mass += m;
                    mx += m * x;
                    my += m * y;
                    mxx += m * x * x;
                    myy += m * y * y;
                    mxy += m * x * y;
                }
            }
            double cx = mx / mass, cy = my / mass;
            return new Blob(Wrap(cx, width), Wrap(cy, height), area,
                Elongation(mxx / mass - cx * cx, myy / mass - cy * cy, mxy / mass - cx * cy), outer.Stretch, outer.Holes, outer.Meshes, outer.Spans);
        }

        // takes over what lies in a hole; the hole's cells are given in the coordinates of the host
        void Enclose(Piece host, List<(int X, int Y)> hole)
        {
            var found = new Dictionary<int, (int X, int Y)>();
            foreach (var (x, y) in hole)
                if (pieceAt[Wrap(y, height) * width + Wrap(x, width)] is var p and > 0)
                    found.TryAdd(p - 1, (x, y));
            if (found.Count == 0 || hole.Count > RoomyHole * found.Keys.Sum(p => pieces[p].Area)) return;
            foreach (var (index, (x, y)) in found)
            {
                var inner = pieces[index];
                if (inner.Host != null || host.Outermost == inner) continue;
                var same = inner.Cells.First(c => c.X == Wrap(x, width) && c.Y == Wrap(y, height));
                inner.Host = host;
                inner.Move = (x - same.X - same.ShiftX, y - same.Y - same.ShiftY);
            }
        }

        // a blob around the whole world has no outside: the largest empty area next to it counts as such, the others are holes
        (double Stretch, int Holes, int Meshes) OpenOutline(Piece piece)
        {
            var cells = piece.Cells;
            var taken = new bool[width * height];
            foreach (var c in cells) taken[c.Y * width + c.X] = true;
            int edges = 0;
            foreach (var c in cells)
            {
                int row = c.Y * width, above = (c.Y + height - 1) % height * width, below = (c.Y + 1) % height * width;
                edges += (taken[row + (c.X + 1) % width] ? 0 : 1) + (taken[row + (c.X + width - 1) % width] ? 0 : 1)
                    + (taken[above + c.X] ? 0 : 1) + (taken[below + c.X] ? 0 : 1);
            }

            var empty = new List<List<(int X, int Y)>>();
            var stack = new Stack<int>();
            for (int start = 0; start < taken.Length; start++)
            {
                if (taken[start]) continue;
                var area = new List<(int X, int Y)>();
                Mark(start);
                while (stack.TryPop(out int i))
                {
                    int x = i % width, row = i - x;
                    area.Add((x, i / width));
                    Mark(row + (x + 1) % width);
                    Mark(row + (x + width - 1) % width);
                    Mark((i + width) % taken.Length);
                    Mark((i + taken.Length - width) % taken.Length);
                }
                empty.Add(area);
            }
            if (empty.MaxBy(e => e.Count) is { } outside) empty.Remove(outside);
            foreach (var hole in empty) Enclose(piece, hole);
            return Summary(edges, edges, cells.Count, cells.Count, [.. empty.Select(e => e.Count)]);

            void Mark(int i)
            {
                if (taken[i]) return;
                taken[i] = true;
                stack.Push(i);
            }
        }

        (double Stretch, int Holes, int Meshes) Summary(int outerEdges, int allEdges, int filledArea, int area, List<int> holes)
        {
            double strand = 2 * area / (allEdges * EdgeLength), mesh = MeshWidth * strand;
            return (StretchOf(outerEdges, filledArea), holes.Count(h => h >= minimumHole), holes.Count(h => h >= minimumHole && h > mesh * mesh));
        }

        (double Stretch, int Holes, int Meshes) Outline(Piece piece, int left, int top, int w, int h)
        {
            const byte Empty = 0, Inside = 1, Outside = 2, Hole = 3;
            int stride = w + 2, size = stride * (h + 2); // with an empty frame, so the outside is connected
            var grid = new byte[size];
            var cells = piece.Cells;
            foreach (var c in cells)
                grid[(c.Y + c.ShiftY - top + 1) * stride + c.X + c.ShiftX - left + 1] = Inside;

            var stack = new Stack<int>();
            int outside = Flood(0, Outside), edges = 0, inner = 0;
            var holes = new List<int>();
            for (int i = 0; i < size; i++)
            {
                if (grid[i] == Empty)
                {
                    var hole = new List<(int X, int Y)>();
                    holes.Add(Flood(i, Hole, hole));
                    Enclose(piece, hole);
                }
                if (grid[i] == Outside) continue;
                edges += (grid[i - 1] == Outside ? 1 : 0) + (grid[i + 1] == Outside ? 1 : 0)
                    + (grid[i - stride] == Outside ? 1 : 0) + (grid[i + stride] == Outside ? 1 : 0);
            }
            foreach (int i in Enumerable.Range(0, size).Where(i => grid[i] == Hole))
                inner += (grid[i - 1] == Inside ? 1 : 0) + (grid[i + 1] == Inside ? 1 : 0)
                    + (grid[i - stride] == Inside ? 1 : 0) + (grid[i + stride] == Inside ? 1 : 0);
            var summary = Summary(edges, edges + inner, size - outside, cells.Count, holes);
            return summary.Stretch > Compact ? summary with { Stretch = Math.Min(summary.Stretch, WithoutHairs()) } : summary;

            // A membrane with a gap no longer encloses anything. Following it on both sides would turn a round cell into a worm.
            double WithoutHairs()
            {
                bool[] body = [.. grid.Select(g => g != Outside)];
                body = Spread(Spread(body, false), true);
                int left = body.Count(b => b), around = 0;
                if (left < (size - outside) / 2) return double.PositiveInfinity; // it consists of thin strands
                for (int i = stride; i < size - stride; i++)
                    if (body[i])
                        around += (body[i - 1] ? 0 : 1) + (body[i + 1] ? 0 : 1) + (body[i - stride] ? 0 : 1) + (body[i + stride] ? 0 : 1);
                return StretchOf(around, left);
            }

            // every pixel takes the given value if any pixel of the square around it has it
            bool[] Spread(bool[] from, bool value)
            {
                foreach (int step in new[] { 1, stride })
                {
                    var to = (bool[])from.Clone();
                    for (int i = 0; i < size; i++)
                    {
                        if (from[i] != value) continue;
                        for (int d = -hair; d <= hair; d++)
                        {
                            int j = i + d * step;
                            if (j >= 0 && j < size && (step != 1 || j / stride == i / stride)) to[j] = value;
                        }
                    }
                    from = to;
                }
                return from;
            }

            int Flood(int from, byte mark, List<(int X, int Y)>? visited = null)
            {
                int count = 0;
                Mark(from);
                while (stack.TryPop(out int i))
                {
                    count++;
                    int x = i % stride;
                    visited?.Add((x - 1 + left, i / stride - 1 + top));
                    if (x > 0) Mark(i - 1);
                    if (x < stride - 1) Mark(i + 1);
                    if (i >= stride) Mark(i - stride);
                    if (i < size - stride) Mark(i + stride);
                }
                return count;

                void Mark(int i)
                {
                    if (grid[i] != Empty) return;
                    grid[i] = mark;
                    stack.Push(i);
                }
            }
        }
    }

    private const double Compact = 1.5; // hairs cannot matter much below

    private static double StretchOf(int edges, int area)
    {
        double outline = edges * EdgeLength;
        return outline * outline / (4 * Math.PI * area);
    }

    /// <summary>All pixels within the given distance of matter, which closes narrow gaps.</summary>
    private static bool[] Widen(byte[] matter, int offset, int width, int height, int distance)
    {
        bool[] across = new bool[width * height], result = new bool[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (matter[offset + y * width + x] > Threshold)
                    for (int d = -distance; d <= distance; d++)
                        across[y * width + (x + d + width) % width] = true;
        for (int y = 0; y < height; y++)
            for (int d = -distance; d <= distance; d++)
            {
                int target = (y + d + height) % height * width;
                for (int x = 0; x < width; x++)
                    result[target + x] |= across[y * width + x];
            }
        return result;
    }

    private static double Elongation(double xx, double yy, double xy)
    {
        double spread = Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy);
        return Math.Sqrt((xx + yy + spread) / Math.Max(xx + yy - spread, 1e-6));
    }

    private static int Wrap(int v, int size) => ((v % size) + size) % size;

    private static double Wrap(double v, int size) => ((v % size) + size) % size;

    /// <summary>Connected cells, before it is known what lies inside what.</summary>
    private sealed class Piece(List<Cell> cells, int area)
    {
        public List<Cell> Cells => cells;

        /// <summary>Without the cells that were only added to close gaps.</summary>
        public int Area => area;

        public double Stretch;
        public int Holes, Meshes;
        public bool Spans;

        /// <summary>The piece around this one, and the way from the coordinates of this one to those of the host.</summary>
        public Piece? Host;
        public (int X, int Y) Move;

        public Piece Outermost => Host?.Outermost ?? this;

        public (int X, int Y) MoveToOutermost()
        {
            if (Host == null) return (0, 0);
            var (x, y) = Host.MoveToOutermost();
            return (x + Move.X, y + Move.Y);
        }
    }

    /// <summary>A pixel, and how many pixels its blob has moved past the edges of the world to reach it.</summary>
    private readonly record struct Cell(int X, int Y, int ShiftX, int ShiftY);
}
