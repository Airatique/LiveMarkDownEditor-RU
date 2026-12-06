using System.Text;
using Application;
using Infrastructure.Storage;
using Shouldly;
using Xunit;

namespace Infrastructure.Tests;

/// <summary>Tests the isolated per-document Mermaid history cache.</summary>
public sealed class FileDiagramHistoryStoreTests : IDisposable
{
    private const string DocumentPath = @"C:\Vault\Документ.md";

    private readonly string _directory = Path.Combine(
        Path.GetTempPath(), $"lmde-diagram-history-{Guid.NewGuid():N}");
    private readonly IDiagramHistoryStore _store;

    public FileDiagramHistoryStoreTests()
    {
        _store = new FileDiagramHistoryStore(_directory);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTripsUnicodeWithoutBomOrTempFiles()
    {
        const string history = "{\"undo\":[\"# Привет 🌲\"],\"redo\":[]}";

        await _store.SaveAsync(DocumentPath, history);

        (await _store.LoadAsync(DocumentPath)).ShouldBe(history);
        var path = Directory.EnumerateFiles(_directory).Single();
        var bytes = await File.ReadAllBytesAsync(path);
        bytes.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }).ShouldBeFalse();
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
            .GetString(bytes).ShouldBe(history);
        NoTemporaryFilesShouldRemain();
    }

    [Fact]
    public async Task SaveAsync_GivenSameBasenameInDifferentDirectories_IsolatesHistories()
    {
        const string firstPath = @"C:\First\README.md";
        const string secondPath = @"D:\Second\README.md";

        await _store.SaveAsync(firstPath, "{\"undo\":[\"first\"]}");
        await _store.SaveAsync(secondPath, "{\"undo\":[\"second\"]}");

        (await _store.LoadAsync(firstPath)).ShouldBe("{\"undo\":[\"first\"]}");
        (await _store.LoadAsync(secondPath)).ShouldBe("{\"undo\":[\"second\"]}");
        Directory.EnumerateFiles(_directory).Count().ShouldBe(2);
    }

    [Fact]
    public async Task LoadAsync_GivenAlternateCaseAndSeparators_UsesTheSameHistory()
    {
        const string path = @"C:\Vault\Diagrams\Document.md";
        const string alternatePath = @"c:\vault/diagrams/document.MD";
        const string history = "{\"undo\":[\"graph TD; A-->B\"]}";

        await _store.SaveAsync(path, history);

        (await _store.LoadAsync(alternatePath)).ShouldBe(history);
        Directory.EnumerateFiles(_directory).Count().ShouldBe(1);
    }

    [Fact]
    public async Task SaveAsync_ReplacementThenCancellation_PreservesLastCommittedHistory()
    {
        const string replacement = "{\"undo\":[\"replacement\"]}";
        await _store.SaveAsync(DocumentPath, "{\"undo\":[\"original\"]}");
        await _store.SaveAsync(DocumentPath, replacement);
        (await _store.LoadAsync(DocumentPath)).ShouldBe(replacement);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Should.ThrowAsync<OperationCanceledException>(() =>
            _store.SaveAsync(DocumentPath, "{\"undo\":[\"cancelled\"]}", cancellation.Token));

        (await _store.LoadAsync(DocumentPath)).ShouldBe(replacement);
        NoTemporaryFilesShouldRemain();
    }

    [Fact]
    public async Task LoadAsync_GivenMissingDirectoryOrFile_ReturnsNullWithoutCreatingDirectory()
    {
        Directory.Exists(_directory).ShouldBeFalse();

        (await _store.LoadAsync(DocumentPath)).ShouldBeNull();

        Directory.Exists(_directory).ShouldBeFalse();
        Directory.CreateDirectory(_directory);
        (await _store.LoadAsync(DocumentPath)).ShouldBeNull();
    }

    private void NoTemporaryFilesShouldRemain()
    {
        Directory.EnumerateFileSystemEntries(_directory, "*.tmp").ShouldBeEmpty();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
