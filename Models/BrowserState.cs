namespace NEXORA.Models;

public sealed class BrowserState
{
    public BrowserSettings Settings { get; set; } = new();
    public List<BookmarkEntry> Bookmarks { get; set; } = [];
    public List<HistoryEntry> History { get; set; } = [];
    public List<string> OpenTabs { get; set; } = [];
}

public sealed class BrowserSettings
{
    public string Theme { get; set; } = "Nebula";
    public bool GameMode { get; set; }
    public bool TrackerProtection { get; set; } = true;
    public bool MemorySaver { get; set; } = true;
    public bool RestoreSession { get; set; } = true;
    public string SearchEngine { get; set; } = "Bing";
}

public sealed class BookmarkEntry
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

public sealed class HistoryEntry
{
    public string Title { get; set; } = "";
    public string Url { get; set; } = "";
    public DateTime VisitedAt { get; set; } = DateTime.UtcNow;
}
