using Application;

namespace UI.Core;

/// <summary>Asks the user which of two readings of the original file should be opened.</summary>
public interface IEncodingPreviewPrompt
{
    /// <summary>Returns the selected single-byte encoding, or null on dismissal.</summary>
    LegacyEncoding? Choose(string path, LegacyEncodingPreview preview);
}
