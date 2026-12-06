namespace Application;

/// <summary>Persists and restores the opaque Mermaid undo/redo history for one Markdown document.</summary>
public interface IDiagramHistoryStore
{
    /// <summary>Loads the document's history, or returns <see langword="null"/> when none is cached.</summary>
    Task<string?> LoadAsync(string documentPath, CancellationToken cancellationToken = default);

    /// <summary>Atomically replaces the document's cached history.</summary>
    Task SaveAsync(string documentPath, string history, CancellationToken cancellationToken = default);
}
