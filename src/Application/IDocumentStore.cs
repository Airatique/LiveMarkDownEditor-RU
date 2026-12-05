using Domain;
using System.Text;

namespace Application;

/// <summary>
/// Port for persisting and retrieving a <see cref="MarkdownDocument"/> to and from its Watched File.
/// The Application layer owns this contract; an adapter in the Infrastructure layer implements it
/// against the file system.
/// </summary>
public interface IDocumentStore
{
    /// <summary>Reads one byte snapshot, honoring a BOM or returning the available legacy previews.</summary>
    /// <param name="path">Watched File path.</param>
    /// <param name="knownLegacy">Previous choice for subsequent external changes to an unmarked file.</param>
    /// <param name="showPreview">Requests the two previews even if the unmarked bytes are valid UTF-8.</param>
    /// <param name="cancellationToken">Token to cancel the read.</param>
    Task<DocumentFileRead> ReadAsync(string path, LegacyEncoding? knownLegacy = null, bool showPreview = false,
        CancellationToken cancellationToken = default);

    /// <summary>Atomically saves a complete Markdown Document using its original or newly selected encoding.</summary>
    Task SaveEncodedAsync(string path, MarkdownDocument document, Encoding encoding, CancellationToken cancellationToken = default);

    /// <summary>Loads the Markdown Document stored at the given Watched File path.</summary>
    /// <param name="path">The absolute path of the Watched File.</param>
    /// <param name="cancellationToken">Token to cancel the load.</param>
    /// <returns>The Markdown Document read from disk.</returns>
    Task<MarkdownDocument> LoadAsync(string path, CancellationToken cancellationToken = default);

    /// <summary>Saves the given Markdown Document to the Watched File path.</summary>
    /// <param name="path">The absolute path of the Watched File.</param>
    /// <param name="document">The Markdown Document to persist.</param>
    /// <param name="cancellationToken">Token to cancel the save.</param>
    Task SaveAsync(string path, MarkdownDocument document, CancellationToken cancellationToken = default);
}
