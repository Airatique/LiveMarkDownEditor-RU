using System.IO;
using System.Text;
using Application;
using Domain;
using UI.Core;
using UI.Notifications;

namespace UI.ViewModels;

public sealed partial class EditorSessionViewModel
{
    private readonly IEncodingPreviewPrompt? _encodingPrompt;
    private readonly ISnackbarService? _notices;
    private readonly SemaphoreSlim _fileOperations = new(1, 1);
    private Encoding _encoding = DocumentFileRead.Utf8;
    private Encoding? _conflictingEncoding;
    private string? _lastDiskText;
    private bool _disposed;

    /// <summary>The Document Encoding shown in the status bar and used by ordinary Save.</summary>
    public string EncodingName => _encoding.CodePage switch
    {
        1251 => "Windows-1251",
        866 => "CP866",
        65001 when !_encoding.Preamble.IsEmpty => "UTF-8 BOM",
        _ => _encoding.WebName.ToUpperInvariant(),
    };

    /// <summary>Whether the current document has no authoritative Unicode preamble.</summary>
    public bool CanPreviewEncoding => FilePath is not null && _encoding.Preamble.IsEmpty;

    /// <summary>Loads and watches a document after any encoding choice. Dismissal leaves the tab intact.</summary>
    public async Task<bool> LoadAsync(string path, bool showPreview = false)
    {
        await _fileOperations.WaitAsync();
        try
        {
            var file = await ReadDocumentAsync(path, null, showPreview);
            if (file is null || _disposed) return false;
            if (!string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase)) await LoadDiagramHistoryAsync(path);
            if (_disposed) return false;
            SetSourceText(file.Document.Source.Text);
            SetDocumentEncoding(file.Encoding);
            _lastDiskText = Markdown;
            FilePath = path;
            HasUnsavedEdits = false;
            ChangeHighlight = [];
            ClearConflict();
            _watcher.Watch(path);
            return true;
        }
        finally { _fileOperations.Release(); }
    }

    /// <summary>Commits a snapshot. Later typing remains dirty. Save As creates an unmarked UTF-8 document.</summary>
    public async Task SaveAsync(string path, bool saveAsUtf8 = false)
    {
        await _fileOperations.WaitAsync();
        try
        {
            var snapshot = Markdown;
            var encoding = saveAsUtf8 ? DocumentFileRead.Utf8 : _encoding;
            bool newPath = !string.Equals(FilePath, path, StringComparison.OrdinalIgnoreCase);
            string? history = _diagramHistoryStore is null ? null : DiagramHistory.ForSave(snapshot);
            long historyRevision = DiagramHistory.Revision;
            await _store.SaveEncodedAsync(path, new MarkdownDocument(snapshot), encoding);
            if (_disposed) return;
            FilePath = path;
            _lastDiskText = snapshot;
            SetDocumentEncoding(encoding);
            HasUnsavedEdits = Markdown != snapshot;
            ChangeHighlight = [];
            ClearConflict();
            _watcher.Watch(path);
            await SaveDiagramHistoryAsync(path, history, historyRevision, newPath);
        }
        finally { _fileOperations.Release(); }
    }

    /// <summary>Reads an external revision after any in-flight save and applies the usual conflict rules.</summary>
    public async Task HandleExternalChangeAsync(string path)
    {
        await _fileOperations.WaitAsync();
        try
        {
            if (_disposed || !string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase)) return;
            var previous = _encoding.CodePage is 1251 or 866 ? (LegacyEncoding?)_encoding.CodePage : null;
            var disk = await ReadDocumentAsync(path, previous);
            if (_disposed || disk is null || !string.Equals(path, FilePath, StringComparison.OrdinalIgnoreCase)) return;
            var text = disk.Document.Source.Text;
            if (text == _lastDiskText || ChangesNoContent(text))
            {
                if (!HasConflict) SetDocumentEncoding(disk.Encoding);
                _lastDiskText = text;
                return;
            }
            _lastDiskText = text;
            if (ExternalChangeReconciler.Reconcile(HasUnsavedEdits) == ExternalChangeResolution.ReloadFromDisk)
            {
                SetDocumentEncoding(disk.Encoding);
                ReloadInto(text);
            }
            else
            {
                _conflictingDiskText = text;
                _conflictingEncoding = disk.Encoding;
                HasConflict = true;
                RefreshDifferenceIfVisible();
            }
        }
        catch (IOException) { /* Another writer can temporarily hold the Watched File. */ }
        finally { _fileOperations.Release(); }
    }

    private async Task<DecodedDocument?> ReadDocumentAsync(string path, LegacyEncoding? previous, bool showPreview = false)
    {
        try
        {
            var result = await _store.ReadAsync(path, previous, showPreview);
            if (result is DecodedDocument document) return document;
            if (_disposed) return null;
            var preview = (LegacyEncodingPreview)result;
            return _encodingPrompt?.Choose(path, preview) is { } choice ? preview.Decode(choice) : null;
        }
        catch (DocumentEncodingException error) when (_notices is not null)
        {
            _notices.Show(error.Message);
            return null;
        }
    }

    private void SetDocumentEncoding(Encoding encoding)
    {
        _encoding = encoding;
        Raise(nameof(EncodingName));
        Raise(nameof(CanPreviewEncoding));
    }
}
