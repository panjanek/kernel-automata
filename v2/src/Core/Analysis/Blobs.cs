namespace KernelAutomata.Core.Analysis;

/// <summary>A connected region of matter. Positions in pixels, area in pixels.</summary>
public sealed record Blob(double X, double Y, int Area, double Mass, double Elongation);

public static class BlobFinder
{
    public const float Threshold = 0.1f;

    /// <summary>Finds connected regions in a field that wraps around at its edges.</summary>
    public static List<Blob> Find(float[] field, int width, int height, int minimumArea)
    {
        var blobs = new List<Blob>();
        var visited = new bool[field.Length];
        var open = new Stack<(int X, int Y)>(); // unwrapped, so that moments are correct across the edge

        for (int start = 0; start < field.Length; start++)
        {
            if (visited[start] || !(field[start] > Threshold)) continue;
            visited[start] = true;
            open.Push((start % width, start / width));
            int area = 0;
            double mass = 0, mx = 0, my = 0, mxx = 0, myy = 0, mxy = 0;

            while (open.TryPop(out var cell))
            {
                var (x, y) = cell;
                double m = field[Index(x, y)];
                area++;
                mass += m;
                mx += m * x;
                my += m * y;
                mxx += m * x * x;
                myy += m * y * y;
                mxy += m * x * y;
                Visit(x + 1, y);
                Visit(x - 1, y);
                Visit(x, y + 1);
                Visit(x, y - 1);
            }

            if (area < minimumArea) continue;
            double cx = mx / mass, cy = my / mass;
            blobs.Add(new Blob(Wrap(cx, width), Wrap(cy, height), area, mass,
                Elongation(mxx / mass - cx * cx, myy / mass - cy * cy, mxy / mass - cx * cy)));
        }
        return blobs;

        void Visit(int x, int y)
        {
            int i = Index(x, y);
            if (visited[i] || !(field[i] > Threshold)) return;
            visited[i] = true;
            open.Push((x, y));
        }

        int Index(int x, int y) => ((y % height) + height) % height * width + ((x % width) + width) % width;
    }

    /// <summary>Ratio of the long to the short axis of the ellipse with the same moments.</summary>
    private static double Elongation(double xx, double yy, double xy)
    {
        double spread = Math.Sqrt((xx - yy) * (xx - yy) + 4 * xy * xy);
        return Math.Sqrt((xx + yy + spread) / Math.Max(xx + yy - spread, 1e-6));
    }

    private static double Wrap(double v, int size) => ((v % size) + size) % size;
}
