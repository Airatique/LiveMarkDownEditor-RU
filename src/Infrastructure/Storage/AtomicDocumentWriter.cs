using System.Text;

namespace Infrastructure.Storage;

/// <summary>
/// Stages a Markdown Document beside its destination, flushes and closes it, then commits one complete
/// old-or-new file. Replacement uses <c>File.Replace</c> to preserve Windows ACLs; creation uses an atomic rename.
/// </summary>
internal static class AtomicDocumentWriter
{
    private const int MaxCommitAttempts = 3;

    /// <summary>
    /// Writes text with the supplied encoding and preamble. Cancellation and errors before commit preserve the
    /// destination; destination-state races have bounded retries, with no in-place overwrite fallback.
    /// </summary>
    internal static async Task WriteAsync(
        string path, string text, Encoding encoding, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(encoding);
        cancellationToken.ThrowIfCancellationRequested();

        var destination = ResolveFinalFile(Path.GetFullPath(path));
        var directory = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("Путь к документу должен указывать файл в существующем каталоге.", nameof(path));
        var temp = Path.Combine(directory, $".lmde-{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(
            temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
            bufferSize: 4096, FileOptions.Asynchronous);

        try
        {
            await using (stream)
            {
                await WriteTempAsync(stream, text, encoding, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            Commit(temp, destination, cancellationToken);
        }
        catch
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception)
            {
                // Cleanup must not replace the save's original failure.
            }

            throw;
        }
    }

    private static async Task WriteTempAsync(
        FileStream stream, string text, Encoding encoding, CancellationToken cancellationToken)
    {
        await using (var writer = new StreamWriter(stream, encoding, bufferSize: 4096, leaveOpen: true))
        {
            await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
            await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        stream.Flush(flushToDisk: true);
    }

    private static readonly SemaphoreSlim[] CommitLocks =
        Enumerable.Range(0, 16).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static void Commit(string temp, string destination, CancellationToken cancellationToken)
    {
        var lockIndex = (int)((uint)StringComparer.OrdinalIgnoreCase.GetHashCode(destination)
            % (uint)CommitLocks.Length);
        var commitLock = CommitLocks[lockIndex];
        commitLock.Wait(cancellationToken);

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(destination))
                {
                    try
                    {
                        File.Replace(temp, destination, destinationBackupFileName: null);
                        return;
                    }
                    catch (FileNotFoundException) when (attempt < MaxCommitAttempts
                        && !File.Exists(destination) && File.Exists(temp))
                    {
                        // The destination disappeared; retry as an atomic creation.
                    }
                }
                else
                {
                    try
                    {
                        File.Move(temp, destination, overwrite: false);
                        return;
                    }
                    catch (IOException) when (attempt < MaxCommitAttempts
                        && File.Exists(destination) && File.Exists(temp))
                    {
                        // A destination appeared; retry as an atomic replacement.
                    }
                }
            }
        }
        finally
        {
            commitLock.Release();
        }
    }

    private static string ResolveFinalFile(string path)
    {
        var file = new FileInfo(path);
        if (file.LinkTarget is null) return path;

        if (file.ResolveLinkTarget(returnFinalTarget: true) is FileInfo { Exists: true } target)
            return target.FullName;

        throw new IOException($"Символическая ссылка «{path}» не указывает на существующий обычный файл.");
    }
}
