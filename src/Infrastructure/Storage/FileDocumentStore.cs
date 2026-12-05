using System.Text;
using Application;
using Domain;

namespace Infrastructure.Storage;

/// <summary>Reads one byte snapshot and atomically writes a Markdown Document in its selected encoding.</summary>
public sealed class FileDocumentStore : IDocumentStore
{
    // UTF-32 LE starts with the complete UTF-16 LE marker, so check the longer markers first.
    private static readonly Encoding[] MarkedEncodings =
    [
        new UTF32Encoding(false, true, true), new UTF32Encoding(true, true, true),
        new UTF8Encoding(true, true), new UnicodeEncoding(false, true, true), new UnicodeEncoding(true, true, true),
    ];

    /// <inheritdoc />
    public async Task<DocumentFileRead> ReadAsync(string path, LegacyEncoding? knownLegacy = null,
        bool showPreview = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        cancellationToken.ThrowIfCancellationRequested();
        byte[] bytes;
        await using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
                         81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            if (file.Length > Array.MaxLength)
                throw new IOException("Документ слишком велик для открытия в редакторе.");
            bytes = GC.AllocateUninitializedArray<byte>((int)file.Length);
            await file.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        foreach (var encoding in MarkedEncodings)
        {
            if (!bytes.AsSpan().StartsWith(encoding.Preamble)) continue;
            try
            {
                var text = encoding.GetString(bytes.AsSpan(encoding.Preamble.Length));
                return new DecodedDocument(new MarkdownDocument(text), encoding);
            }
            catch (DecoderFallbackException error)
            {
                throw new DocumentEncodingException($"Файл «{Path.GetFileName(path)}» содержит повреждённый текст в кодировке {encoding.WebName}.", error);
            }
        }

        if (showPreview) return new LegacyEncodingPreview(bytes);
        if (knownLegacy is { } choice) return new LegacyEncodingPreview(bytes).Decode(choice);
        try
        {
            return new DecodedDocument(new MarkdownDocument(DocumentFileRead.Utf8.GetString(bytes)), DocumentFileRead.Utf8);
        }
        catch (DecoderFallbackException)
        {
            return new LegacyEncodingPreview(bytes);
        }
    }

    /// <inheritdoc />
    public async Task<MarkdownDocument> LoadAsync(string path, CancellationToken cancellationToken = default) =>
        await ReadAsync(path, cancellationToken: cancellationToken).ConfigureAwait(false) is DecodedDocument decoded
            ? decoded.Document
            : throw new DocumentEncodingException("Для этого файла требуется выбор кодировки Windows-1251 или CP866.");

    /// <inheritdoc />
    public Task SaveAsync(string path, MarkdownDocument document, CancellationToken cancellationToken = default) =>
        SaveEncodedAsync(path, document, DocumentFileRead.Utf8, cancellationToken);

    /// <inheritdoc />
    public async Task SaveEncodedAsync(string path, MarkdownDocument document, Encoding encoding, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(encoding);
        try
        {
            await AtomicDocumentWriter.WriteAsync(path, document.Source.Text, encoding, cancellationToken).ConfigureAwait(false);
        }
        catch (EncoderFallbackException error)
        {
            throw new DocumentEncodingException($"Не все символы можно записать в кодировке {encoding.WebName}. "
                + "Выберите «Сохранить как» (Ctrl+Shift+S), чтобы записать текст в UTF-8. Исходный файл не изменён.", error);
        }
    }
}
