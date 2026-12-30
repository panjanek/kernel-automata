namespace KernelAutomata.Core.Analysis;

/// <summary>A connected region of matter. Positions and lengths in pixels.</summary>
/// <param name="Elongation">Long axis / short axis of the ellipse with the same spread. Misses curled shapes.</param>
/// <param name="Stretch">
/// Outline² / (4π area): 1 for a disc, growing with length / width, also for curled worms. Holes are filled first.
/// </param>
/// <param name="Holes">Enclosed empty areas: 1 for a ring or a cell with an empty middle.</param>
/// <param name="Spans">Reaches around the whole world, so it has no meaningful position.</param>
public sealed record Blob(double X, double Y, int Area, double Elongation, double Stretch, int Holes, bool Spans);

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

    /// <param name="matter">One byte per pixel; the world starts at the offset.</param>
    public static BlobMap Find(byte[] matter, int offset, int width, int height, double scale)
    {
        int minimumArea = (int)Math.Ceiling(MinimumArea * scale * scale), minimumHole = (int)Math.Ceiling(MinimumHole * scale * scale);
        var region = Widen(matter, offset, width, height, (int)Math.Round(JoinDistance * scale / 2));
        var labels = new int[width * height];
        var blobs = new List<Blob>();
        var cells = new List<Cell>();
        var open = new Stack<Cell>();

        for (int start = 0; start < region.Length; start++)
        {
            if (!region[start]) continue;
            cells.Clear();
            Visit(start % width, start / width, 0, 0);
            while (open.TryPop(out var c))
            {
                cells.Add(c);
                if (c.X + 1 < width) Visit(c.X + 1, c.Y, c.ShiftX, c.ShiftY); else Visit(0, c.Y, c.ShiftX + width, c.ShiftY);
                if (c.X > 0) Visit(c.X - 1, c.Y, c.ShiftX, c.ShiftY); else Visit(width - 1, c.Y, c.ShiftX - width, c.ShiftY);
                if (c.Y + 1 < height) Visit(c.X, c.Y + 1, c.ShiftX, c.ShiftY); else Visit(c.X, 0, c.ShiftX, c.ShiftY + height);
                if (c.Y > 0) Visit(c.X, c.Y - 1, c.ShiftX, c.ShiftY); else Visit(c.X, height - 1, c.ShiftX, c.ShiftY - height);
            }
            if (Describe(cells, blobs.Count + 1) is Blob blob)
                blobs.Add(blob);
        }
        return new BlobMap(labels, blobs);

        void Visit(int x, int y, int shiftX, int shiftY)
        {
            ref bool unvisited = ref region[y * width + x];
            if (!unvisited) return;
            unvisited = false;
            open.Push(new Cell(x, y, shiftX, shiftY));
        }

        Blob? Describe(List<Cell> cells, int label)
        {
            int area = 0, minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            double mass = 0, mx = 0, my = 0, mxx = 0, myy = 0, mxy = 0;
            foreach (var c in cells)
            {
                int x = c.X + c.ShiftX, y = c.Y + c.ShiftY;
                (minX, maxX, minY, maxY) = (Math.Min(minX, x), Math.Max(maxX, x), Math.Min(minY, y), Math.Max(maxY, y));
                double m = matter[offset + c.Y * width + c.X];
                if (m <= Threshold) continue;
                area++;
                mass += m;
                mx += m * x;
                my += m * y;
                mxx += m * x * x;
                myy += m * y * y;
                mxy += m * x * y;
            }
            if (area < minimumArea) return null;
            foreach (var c in cells)
                if (matter[offset + c.Y * width + c.X] > Threshold)
                    labels[c.Y * width + c.X] = label;

            double cx = mx / mass, cy = my / mass;
            bool spans = maxX - minX >= width - 1 || maxY - minY >= height - 1;
            var (stretch, holes) = spans ? (OpenStretch(cells), 0) : Outline(cells, minX, minY, maxX - minX + 1, maxY - minY + 1);
            return new Blob(Wrap(cx, width), Wrap(cy, height), area,
                Elongation(mxx / mass - cx * cx, myy / mass - cy * cy, mxy / mass - cx * cy), stretch, holes, spans);
        }

        // a blob around the whole world has no outside, so holes cannot be told apart
        double OpenStretch(List<Cell> cells)
        {
            var inside = cells.Select(c => c.Y * width + c.X).ToHashSet();
            int edges = cells.Sum(c =>
                (inside.Contains(c.Y * width + (c.X + 1) % width) ? 0 : 1) + (inside.Contains(c.Y * width + (c.X + width - 1) % width) ? 0 : 1)
                + (inside.Contains((c.Y + 1) % height * width + c.X) ? 0 : 1) + (inside.Contains((c.Y + height - 1) % height * width + c.X) ? 0 : 1));
            return StretchOf(edges, cells.Count);
        }

        (double Stretch, int Holes) Outline(List<Cell> cells, int left, int top, int w, int h)
        {
            const byte Empty = 0, Inside = 1, Outside = 2, Hole = 3;
            int stride = w + 2, size = stride * (h + 2); // with an empty frame, so the outside is connected
            var grid = new byte[size];
            foreach (var c in cells)
                grid[(c.Y + c.ShiftY - top + 1) * stride + c.X + c.ShiftX - left + 1] = Inside;

            var stack = new Stack<int>();
            int outside = Flood(0, Outside), edges = 0, holes = 0;
            for (int i = 0; i < size; i++)
            {
                if (grid[i] == Empty && Flood(i, Hole) >= minimumHole) holes++;
                if (grid[i] == Outside) continue;
                edges += (grid[i - 1] == Outside ? 1 : 0) + (grid[i + 1] == Outside ? 1 : 0)
                    + (grid[i - stride] == Outside ? 1 : 0) + (grid[i + stride] == Outside ? 1 : 0);
            }
            return (StretchOf(edges, size - outside), holes);

            int Flood(int from, byte mark)
            {
                int count = 0;
                Mark(from);
                while (stack.TryPop(out int i))
                {
                    count++;
                    int x = i % stride;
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

    /// <summary>Counting pixel edges makes a curve longer by 4/π on average over all directions.</summary>
    private static double StretchOf(int edges, int area)
    {
        double outline = edges * Math.PI / 4;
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

    private static double Wrap(double v, int size) => ((v % size) + size) % size;

    /// <summary>A pixel, and how many pixels its blob has moved past the edges of the world to reach it.</summary>
    private readonly record struct Cell(int X, int Y, int ShiftX, int ShiftY);
}
