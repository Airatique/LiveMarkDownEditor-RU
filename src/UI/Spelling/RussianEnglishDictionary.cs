namespace UI.Spelling;

/// <summary>Routes prose to the installed Russian or English Windows spelling service.</summary>
internal sealed class RussianEnglishDictionary(ISpellDictionary russian, ISpellDictionary english) : ISpellDictionary
{
    /// <inheritdoc />
    public bool IsMisspelled(string word) => For(word).IsMisspelled(word);

    /// <inheritdoc />
    public IReadOnlyList<string> Suggest(string word) => For(word).Suggest(word);

    private ISpellDictionary For(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word.Any(c => c is >= '\u0400' and <= '\u04ff') ? russian : english;
    }
}
