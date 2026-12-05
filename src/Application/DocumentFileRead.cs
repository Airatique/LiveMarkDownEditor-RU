using System.Text;
using Domain;

namespace Application;

/// <summary>One snapshot of a Watched File, either decoded or awaiting an Encoding Preview choice.</summary>
public abstract record DocumentFileRead
{
    /// <summary>The default Document Encoding for new documents and Save As.</summary>
    public static Encoding Utf8 { get; } = new UTF8Encoding(false, true);
}

/// <summary>A decoded Markdown Document together with the encoding to use on the next Save.</summary>
public sealed record DecodedDocument(MarkdownDocument Document, Encoding Encoding) : DocumentFileRead;

/// <summary>The two unmarked single-byte encodings offered by the editor.</summary>
public enum LegacyEncoding
{
    /// <summary>Windows Cyrillic.</summary>
    Windows1251 = 1251,
    /// <summary>DOS Cyrillic.</summary>
    Cp866 = 866,
}

/// <summary>A decoding or encoding failure the user can act on without changing the original file.</summary>
public sealed class DocumentEncodingException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>Previews of the same original bytes. Only the chosen reading is decoded in full.</summary>
public sealed record LegacyEncodingPreview : DocumentFileRead
{
    private const int PreviewLength = 4096;
    private readonly byte[] _bytes;

    /// <summary>Takes ownership of the bytes read from the file.</summary>
    public LegacyEncodingPreview(byte[] bytes) => _bytes = bytes ?? throw new ArgumentNullException(nameof(bytes));

    /// <summary>Returns a bounded preview, including non-ASCII text even after a long ASCII header.</summary>
    public string Preview(LegacyEncoding choice)
    {
        int firstNonAscii = _bytes.AsSpan().IndexOfAnyInRange((byte)128, byte.MaxValue);
        int start = firstNonAscii < PreviewLength - 128 ? 0 : Math.Max(0, firstNonAscii - 128);
        int count = Math.Min(PreviewLength, _bytes.Length - start);
        return (start > 0 ? "…\n" : "") + Codec(choice).GetString(_bytes, start, count)
            + (start + count < _bytes.Length ? "\n…" : "");
    }

    /// <summary>Decodes the entire snapshot with the selected Document Encoding.</summary>
    public DecodedDocument Decode(LegacyEncoding choice)
    {
        Encoding encoding = Codec(choice);
        return new DecodedDocument(new MarkdownDocument(encoding.GetString(_bytes)), encoding);
    }

    private static Encoding Codec(LegacyEncoding choice) => choice switch
    {
        LegacyEncoding.Windows1251 or LegacyEncoding.Cp866 => CodePagesEncodingProvider.Instance.GetEncoding(
            (int)choice, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!,
        _ => throw new ArgumentOutOfRangeException(nameof(choice)),
    };
}
