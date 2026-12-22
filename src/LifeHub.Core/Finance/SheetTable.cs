namespace LifeHub.Core.Finance;

/// <summary>A row of a sheet table, read by column name. <see cref="SheetRow"/> is 1-based, as the sheet shows it.</summary>
public sealed class SheetTableRow(IReadOnlyDictionary<string, int> columns, IReadOnlyList<string> cells, int sheetRow, int firstColumn)
{
    public int SheetRow { get; } = sheetRow;

    public string? this[string column] =>
        columns.TryGetValue(column, out var i) && i < cells.Count ? SheetValues.Text(cells[i]) : null;

    /// <summary>The sheet's column letter for a header, for writing a single cell back.</summary>
    public string? ColumnLetter(string column) =>
        columns.TryGetValue(column, out var i) ? SheetTable.Letter(firstColumn + i) : null;
}

/// <summary>
/// Finds a table in a grid by its header row, not by fixed cell positions, so the owner can move
/// blocks around in the sheet without breaking LifeHub. Several tables can sit side by side (the
/// Accounts &amp; Goals tab has three): each is found by its own headers.
/// </summary>
public static class SheetTable
{
    /// <summary>The header row of the first table with every <paramref name="required"/> name: its index in the grid and its names from column A.</summary>
    public static (int Index, IReadOnlyList<string> Names)? HeaderRow(IReadOnlyList<IReadOnlyList<string>> grid, IReadOnlyCollection<string> required)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(required);
        for (var r = 0; r < grid.Count; r++)
        {
            if (FindStart(grid[r], required) < 0) continue;
            var names = grid[r].ToList();
            while (names.Count > 0 && string.IsNullOrWhiteSpace(names[^1])) names.RemoveAt(names.Count - 1);
            return (r, names);
        }
        return null;
    }

    /// <summary>
    /// Locates the first row whose cells include every name in <paramref name="required"/>, and reads
    /// the rows below it until <paramref name="keyColumn"/> is blank (or a non-data row starts).
    /// </summary>
    /// <param name="grid">Values as returned by the Sheets API, row by row from <paramref name="gridFirstRow"/>.</param>
    /// <param name="gridFirstRow">The sheet row number of grid[0] (1-based).</param>
    public static IReadOnlyList<SheetTableRow> Read(
        IReadOnlyList<IReadOnlyList<string>> grid,
        IReadOnlyCollection<string> required,
        string keyColumn,
        int gridFirstRow = 1,
        int maxBlankRows = 0)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(required);
        for (var r = 0; r < grid.Count; r++)
        {
            var header = grid[r];
            var start = FindStart(header, required);
            if (start < 0) continue;

            // Columns run from the first required header to the right until a blank header cell,
            // which is where a side-by-side table starts.
            var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var first = header.Select((h, i) => (h, i)).Where(x => required.Contains(x.h.Trim(), StringComparer.OrdinalIgnoreCase)).Min(x => x.i);
            var left = first;
            while (left > 0 && !string.IsNullOrWhiteSpace(header[left - 1])) left--;
            for (var c = left; c < header.Count && !string.IsNullOrWhiteSpace(header[c]); c++)
            {
                columns.TryAdd(header[c].Trim(), c - left);
            }

            var rows = new List<SheetTableRow>();
            var blanks = 0;
            for (var d = r + 1; d < grid.Count; d++)
            {
                var cells = grid[d].Skip(left).Take(columns.Count).ToList();
                var row = new SheetTableRow(columns, cells, gridFirstRow + d, left);
                if (row[keyColumn] is null)
                {
                    if (++blanks > maxBlankRows) break;
                    continue;
                }
                // A row with only its first cell filled is a section title ("GOALS & SINKING FUNDS"): the table ends.
                if (cells.Skip(1).All(string.IsNullOrWhiteSpace)) break;
                blanks = 0;
                rows.Add(row);
            }
            return rows;
        }
        return [];
    }

    private static int FindStart(IReadOnlyList<string> header, IReadOnlyCollection<string> required)
    {
        var names = new HashSet<string>(header.Select(h => h.Trim()), StringComparer.OrdinalIgnoreCase);
        return required.All(names.Contains) ? 0 : -1;
    }

    /// <summary>0 → A, 25 → Z, 26 → AA.</summary>
    public static string Letter(int index)
    {
        var s = "";
        index++;
        while (index > 0)
        {
            var m = (index - 1) % 26;
            s = (char)('A' + m) + s;
            index = (index - 1) / 26;
        }
        return s;
    }
}
