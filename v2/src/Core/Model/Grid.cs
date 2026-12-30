namespace KernelAutomata.Core.Model;

/// <summary>
/// The size of a world in pixels. A flat world is one pixel deep. Values are stored as [z][y][x], so a volume looks like
/// a flat world of <see cref="Rows"/> rows to everything that works on single cells or along x.
/// </summary>
public readonly record struct Grid(int Width, int Height, int Depth = 1)
{
    public bool IsFlat => Depth == 1;

    public int Rows => Height * Depth;

    public int Cells => Width * Height * Depth;

    public override string ToString() => IsFlat ? $"{Width} x {Height}" : $"{Width} x {Height} x {Depth}";
}
