using System.Security.Cryptography;
using System.Text;
using Application;

namespace Infrastructure.Storage;

/// <summary>Stores each Markdown document's opaque Mermaid history in an isolated cache file.</summary>
public sealed class FileDiagramHistoryStore : IDiagramHistoryStore
{
    private static readonly UTF8Encoding StrictUtf8 = new(
        encoderShouldEmitUTF8Identifier: false,
        throwOnInvalidBytes: true);

    private readonly string _directory;

    public FileDiagramHistoryStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = Path.GetFullPath(directory);
    }

    /// <inheritdoc />
    public async Task<string?> LoadAsync(string documentPath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await File.ReadAllTextAsync(GetHistoryPath(documentPath), StrictUtf8, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task SaveAsync(string documentPath, string history, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(history);
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetHistoryPath(documentPath);
        Directory.CreateDirectory(_directory);
        await AtomicDocumentWriter.WriteAsync(path, history, StrictUtf8, cancellationToken).ConfigureAwait(false);
    }

    private string GetHistoryPath(string documentPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentPath);
        var canonicalPath = Path.GetFullPath(documentPath)
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .ToUpperInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonicalPath));
        return Path.Combine(_directory, $"{Convert.ToHexString(hash)}.json");
    }
}
