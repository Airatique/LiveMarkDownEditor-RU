using System.Text;
using Infrastructure.Storage;
using Shouldly;
using Xunit;

namespace Infrastructure.Tests;

/// <summary>Tests for <see cref="AtomicDocumentWriter"/> and complete-document saves (INV-099/INV-100).</summary>
public sealed class AtomicDocumentWriterTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("lmde-atomic-").FullName;
    private readonly string _path;

    public AtomicDocumentWriterTests()
    {
        _path = Path.Combine(_folder, "Документ.md");
    }

    [Fact]
    public async Task WriteAsync_ToNewCyrillicFile_WritesEncodingAndPreamble_INV099_INV100()
    {
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true);
        const string text = "# Привет\n\nЁлка и 🌲.";

        await AtomicDocumentWriter.WriteAsync(_path, text, encoding, CancellationToken.None);

        var expected = encoding.GetPreamble().Concat(encoding.GetBytes(text)).ToArray();
        (await File.ReadAllBytesAsync(_path)).ShouldBe(expected);
        OnlyDestinationShouldRemain();
    }

    [Fact]
    public async Task WriteAsync_GivenUnrepresentableLegacyText_PreservesPreviousBytes_INV099_INV100()
    {
        var encoding = CodePagesEncodingProvider.Instance.GetEncoding(
            1251, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
        var original = encoding.GetPreamble().Concat(encoding.GetBytes("Старая версия")).ToArray();
        await File.WriteAllBytesAsync(_path, original);

        await Should.ThrowAsync<EncoderFallbackException>(() =>
            AtomicDocumentWriter.WriteAsync(_path, "Новая версия 😀", encoding, CancellationToken.None));

        (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
        OnlyDestinationShouldRemain();
    }

    [Fact]
    public async Task WriteAsync_WhenCancelledBeforeSave_PreservesPreviousBytesAndCleansTemp_INV099()
    {
        var encoding = new UTF8Encoding(false, true);
        var original = encoding.GetBytes("Старая версия");
        await File.WriteAllBytesAsync(_path, original);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Should.ThrowAsync<OperationCanceledException>(() =>
            AtomicDocumentWriter.WriteAsync(_path, "Новая версия", encoding, cancellation.Token));

        (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
        OnlyDestinationShouldRemain();
    }

    [Fact]
    public async Task WriteAsync_WithCompetingWrites_CommitsOneCompletePayload_INV099()
    {
        var encoding = new UTF8Encoding(false, true);
        var first = new string('А', 256 * 1024);
        var second = new string('Б', 256 * 1024);
        var firstBytes = encoding.GetBytes(first);
        var secondBytes = encoding.GetBytes(second);
        await File.WriteAllTextAsync(_path, "Начальная версия", encoding);

        await Task.WhenAll(
            AtomicDocumentWriter.WriteAsync(_path, first, encoding, CancellationToken.None),
            AtomicDocumentWriter.WriteAsync(_path, second, encoding, CancellationToken.None));

        var bytes = await File.ReadAllBytesAsync(_path);
        (bytes.SequenceEqual(firstBytes) || bytes.SequenceEqual(secondBytes)).ShouldBeTrue();
        OnlyDestinationShouldRemain();
    }

    [Fact]
    public async Task WriteAsync_WithReaderSharingDelete_KeepsCompleteOldSnapshot_INV099()
    {
        var encoding = new UTF8Encoding(false, true);
        const string oldText = "Старая версия\nс несколькими строками";
        const string newText = "Новая версия\nзначительно длиннее прежней";
        await File.WriteAllTextAsync(_path, oldText, encoding);
        await using var snapshot = new FileStream(
            _path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            bufferSize: 4096, FileOptions.Asynchronous);

        await AtomicDocumentWriter.WriteAsync(_path, newText, encoding, CancellationToken.None);

        using var previous = new StreamReader(
            snapshot, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
        (await previous.ReadToEndAsync()).ShouldBe(oldText);
        (await File.ReadAllTextAsync(_path, encoding)).ShouldBe(newText);
        OnlyDestinationShouldRemain();
    }

    [Fact]
    public async Task WriteAsync_WindowsLockedDestination_SurfacesAndPreservesPreviousBytes_INV099()
    {
        if (!OperatingSystem.IsWindows()) return;
        var encoding = new UTF8Encoding(false, true);
        var original = encoding.GetBytes("Старая версия");
        await File.WriteAllBytesAsync(_path, original);
        await using var locked = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);

        var error = await Should.ThrowAsync<Exception>(() =>
            AtomicDocumentWriter.WriteAsync(_path, "Новая версия", encoding, CancellationToken.None));

        (error is IOException or UnauthorizedAccessException).ShouldBeTrue();
        locked.Dispose();
        (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
        OnlyDestinationShouldRemain();
    }

    [Fact]
    public async Task WriteAsync_WindowsReadOnlyDestination_SurfacesAndPreservesPreviousBytes_INV099()
    {
        if (!OperatingSystem.IsWindows()) return;
        var encoding = new UTF8Encoding(false, true);
        var original = encoding.GetBytes("Старая версия");
        await File.WriteAllBytesAsync(_path, original);
        File.SetAttributes(_path, FileAttributes.ReadOnly);

        try
        {
            var error = await Should.ThrowAsync<Exception>(() =>
                AtomicDocumentWriter.WriteAsync(_path, "Новая версия", encoding, CancellationToken.None));

            (error is IOException or UnauthorizedAccessException).ShouldBeTrue();
            (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
            OnlyDestinationShouldRemain();
        }
        finally
        {
            File.SetAttributes(_path, FileAttributes.Normal);
        }
    }

    private void OnlyDestinationShouldRemain()
    {
        Directory.EnumerateFileSystemEntries(_folder).Select(Path.GetFileName)
            .ShouldBe([Path.GetFileName(_path)]);
    }

    /// <summary>Removes only this test's temporary directory.</summary>
    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
