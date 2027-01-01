namespace KernelAutomata.Core.Output;

/// <summary>Many small labelled pictures on one page.</summary>
public static class Sheet
{
    private const int Gap = 4;
    private static readonly Color Page = new(0.13f, 0.13f, 0.14f), Ink = new(0.92f, 0.92f, 0.92f);

    /// <param name="columns">Default: as many as make the page about twice as wide as high.</param>
    public static Image Compose(IReadOnlyList<(string Label, Image Picture)> tiles, int? columns = null)
    {
        int tileWidth = tiles.Max(t => t.Picture.Width), tileHeight = tiles.Max(t => t.Picture.Height);
        int perRow = Math.Min(tiles.Count, columns ?? Math.Max(1, (int)Math.Ceiling(Math.Sqrt(2.0 * tiles.Count * tileHeight / tileWidth))));
        int rows = (tiles.Count + perRow - 1) / perRow;
        int text = TextSize(tiles.Select(t => t.Label), tileWidth), bar = Font.Height * text + 4;
        var page = new Image(perRow * (tileWidth + Gap) + Gap, rows * (tileHeight + bar + Gap) + Gap, Page);
        for (int i = 0; i < tiles.Count; i++)
        {
            int x = Gap + i % perRow * (tileWidth + Gap), y = Gap + i / perRow * (tileHeight + bar + Gap);
            page.Write(Fit(tiles[i].Label, tileWidth, text), x, y + 1, Ink, text);
            page.Paste(tiles[i].Picture, x, y + bar);
        }
        return page;
    }

    /// <summary>A grid with a value for every column and row.</summary>
    /// <param name="tiles">Row by row.</param>
    public static Image Grid(IReadOnlyList<Image> tiles, string title, IReadOnlyList<string> columns, IReadOnlyList<string> rows)
    {
        const int Text = 2, Line = Font.Height * Text + 4;
        int tileWidth = tiles[0].Width, tileHeight = tiles[0].Height;
        int left = Gap + rows.Max(r => r.Length) * Font.Advance * Text + Gap, top = Gap + 2 * Line;
        int width = Math.Max(left + columns.Count * (tileWidth + Gap), Gap + title.Length * Font.Advance * Text + Gap);
        var page = new Image(width, top + rows.Count * (tileHeight + Gap), Page);
        page.Write(title, Gap, Gap, Ink, Text);
        for (int c = 0; c < columns.Count; c++)
            page.Write(Fit(columns[c], tileWidth, TextSize(columns, tileWidth)), left + c * (tileWidth + Gap), Gap + Line, Ink, TextSize(columns, tileWidth));
        for (int r = 0; r < rows.Count; r++)
            page.Write(rows[r], Gap, top + r * (tileHeight + Gap) + tileHeight / 2 - Line / 2, Ink, Text);
        for (int i = 0; i < tiles.Count; i++)
            page.Paste(tiles[i], left + i % columns.Count * (tileWidth + Gap), top + i / columns.Count * (tileHeight + Gap));
        return page;
    }

    private static int TextSize(IEnumerable<string> labels, int width) => labels.Max(l => l.Length) * Font.Advance * 2 <= width ? 2 : 1;

    private static string Fit(string label, int width, int size) => label[..Math.Min(label.Length, width / (Font.Advance * size))];
}
