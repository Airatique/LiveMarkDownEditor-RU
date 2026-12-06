using System.IO;
using System.Text;
using Application;

namespace UI.ViewModels;

public sealed partial class EditorSessionViewModel
{
    private readonly IDiagramHistoryStore? _diagramHistoryStore;

    /// <summary>The histories of diagrams in this tab, also available before the document's first save.</summary>
    public DocumentDiagramHistory DiagramHistory { get; } = new();

    private async Task LoadDiagramHistoryAsync(string path)
    {
        string? json = null;
        if (_diagramHistoryStore is not null)
        {
            try { json = await _diagramHistoryStore.LoadAsync(path); }
            catch (Exception ex) when (IsHistoryStoreError(ex))
            {
                _notices?.Show("Не удалось прочитать локальную историю схем. Документ можно редактировать.");
            }
        }
        DiagramHistory.Load(json);
    }

    private void PersistCleanHistory()
    {
        // An accepted edit can change just the redo branch, keeping the on-disk Markdown clean.
        if (!HasUnsavedEdits && FilePath is not null) _ = FlushDiagramHistoryAsync();
    }

    internal async Task FlushDiagramHistoryAsync(bool copyToNewPath = false)
    {
        if (_diagramHistoryStore is null) return;
        await _fileOperations.WaitAsync();
        try
        {
            if (!_disposed && FilePath is { } path && !HasUnsavedEdits && (DiagramHistory.Changed || copyToNewPath))
                await SaveDiagramHistoryAsync(path, DiagramHistory.ForSave(Markdown), DiagramHistory.Revision, copyToNewPath);
        }
        finally { _fileOperations.Release(); }
    }

    private async Task SaveDiagramHistoryAsync(string path, string? json, long revision, bool newPath)
    {
        if (_diagramHistoryStore is null) return;
        try
        {
            if (json is null)
            {
                // Save As can overwrite a document with a pre-existing, independent history.
                if (!newPath || await _diagramHistoryStore.LoadAsync(path) is null) return;
                json = """{"Version":1,"Diagrams":[]}""";
            }
            await _diagramHistoryStore.SaveAsync(path, json);
            DiagramHistory.MarkSaved(revision);
        }
        catch (Exception ex) when (IsHistoryStoreError(ex))
        {
            _notices?.Show("Не удалось записать локальную историю схем. Она доступна в этой вкладке.");
        }
    }

    private static bool IsHistoryStoreError(Exception error) =>
        error is IOException or UnauthorizedAccessException or DecoderFallbackException or EncoderFallbackException;
}
