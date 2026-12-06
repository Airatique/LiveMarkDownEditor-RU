using System.IO;

namespace UI.ViewModels;

/// <summary>One opening of the diagram builder. Its edits become reusable only when accepted.</summary>
public sealed class DiagramEditSession
{
    internal DiagramTimeline? Timeline { get; private set; }
    internal DiagramEditSession(DiagramTimeline? timeline = null) => Timeline = timeline;

    internal static bool SameSource(string? left, string? right) => left == right ||
        (left is not null && right is not null && left.ReplaceLineEndings("\n") == right.ReplaceLineEndings("\n"));

    /// <summary>Opens a working copy of the history matching the source currently in the document.</summary>
    public DiagramBuilderViewModel Open(string? source, bool isDark = false)
    {
        if (Timeline is not null && source is not null)
        {
            try { return DiagramBuilderViewModel.Resume(source, isDark, Timeline); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException
                or IndexOutOfRangeException or KeyNotFoundException or NullReferenceException)
            {
                // An obsolete or damaged optional cache must never prevent editing the actual Markdown.
            }
        }
        return new DiagramBuilderViewModel(source, isDark);
    }

    /// <summary>Captures the accepted history, including any remaining redo steps.</summary>
    public void Accept(DiagramBuilderViewModel builder)
    {
        if (builder.Result is not null) Timeline = builder.ExportTimeline();
    }
}
