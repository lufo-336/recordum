namespace Recordum.Plugins.Contracts.Export;

/// <summary>An export in the user's words: language, dates, numbers and units exactly as the app shows them. The host
/// writes it, because the words live there; a formatter lays it out and never adds a word of its own.</summary>
/// <param name="Language">The language of the texts, for documents that declare it ("it").</param>
/// <param name="Period">The days covered, in words.</param>
/// <param name="Generated">When and with what the document was made.</param>
public sealed record ExportReading(
    string Language,
    string Title,
    string Period,
    string Generated,
    IReadOnlyList<ExportReadingHabit> Habits)
{
    /// <summary>What a photo without its bytes leaves in the text; {0} is the file name.</summary>
    public string MissingPhoto { get; init; } = "[{0}]";

    /// <summary>"{0} / {1}": the page and how many there are.</summary>
    public string Page { get; init; } = "{0} / {1}";

    /// <summary>The title of the list of habits, in a document that has more than one.</summary>
    public string Contents { get; init; } = "";

    /// <summary>The whole export as one table, for a spreadsheet.</summary>
    public ExportSheet? Sheet { get; init; }
}

/// <param name="Kind">A line under the name: the type and the groups the habit lives in.</param>
public sealed record ExportReadingHabit(string Name, string Kind, string ColorHex)
{
    public string? Description { get; init; }
    public IReadOnlyList<ExportFact> Facts { get; init; } = [];
    public ExportMap? Map { get; init; }
    public ExportTable? Records { get; init; }
    public string? EntriesTitle { get; init; }
    public IReadOnlyList<ExportEntry> Entries { get; init; } = [];

    /// <summary>Said instead of an empty section when the range holds nothing.</summary>
    public string? Empty { get; init; }
}

public sealed record ExportFact(string Label, string Value);

public sealed record ExportTable(string Title, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);

/// <summary>The map of the days: the cells, the months above the columns and the words of its legend.</summary>
public sealed record ExportMap(
    string Caption, int Weeks, IReadOnlyList<ExportHeatmapCell> Cells, IReadOnlyList<ExportMapMonth> Months, string Less, string More)
{
    /// <summary>The first day the map speaks about, counted from its first Monday: the squares before it are not drawn,
    /// or they would say "nothing recorded" about days nobody asked for.</summary>
    public int FirstDay { get; init; }

    /// <summary>The last one, today for an export that arrives to today.</summary>
    public int LastDay { get; init; } = Weeks * 7 - 1;
}

public readonly record struct ExportMapMonth(int Week, string Name);

/// <summary>A diary entry or a note, with its day in words.</summary>
public sealed record ExportEntry(string When, string BodyMd)
{
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<ExportAttachmentRef> Attachments { get; init; } = [];
}

/// <summary>A table for a spreadsheet: the cells are already written the way the user's one reads them.</summary>
public sealed record ExportSheet(char Separator, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<ExportCell>> Rows);

/// <param name="IsText">Words of the user: a formatter must keep a spreadsheet from running them as a formula.</param>
public readonly record struct ExportCell(string Value, bool IsText = false);
