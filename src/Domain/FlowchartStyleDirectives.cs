using System.Globalization;
using System.Text;

namespace Domain;

/// <summary>
/// Rewrites the target fields of hand-authored Mermaid Flowchart style directives after Diagram Nodes
/// and Diagram Edges are removed, preserving every other source character (INV-101).
/// </summary>
public static class FlowchartStyleDirectives
{
    /// <summary>Whether a trimmed Mermaid statement is a supported standalone style directive.</summary>
    /// <param name="statement">One statement, without an outer separator or comment.</param>
    /// <returns>
    /// <see langword="true"/> for <c>classDef</c>, <c>class</c>, <c>style</c>, <c>click</c>, and
    /// <c>linkStyle</c>; otherwise <see langword="false"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="statement"/> is null.</exception>
    public static bool IsDirective(string statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        return KindOf(statement, out _) != DirectiveKind.None;
    }

    /// <summary>
    /// Removes deleted targets and maps original global edge ordinals to their new ordinals. Class
    /// definitions, default link styles, opaque payloads, and unaffected formatting are preserved.
    /// </summary>
    /// <param name="statement">One trimmed Mermaid statement, without an outer separator or comment.</param>
    /// <param name="removedIds">The ordinal, case-sensitive IDs of deleted Diagram Nodes and edges.</param>
    /// <param name="edgeIndexes">
    /// New ordinal for each original global edge ordinal, or null when that edge was removed.
    /// </param>
    /// <param name="replacement">
    /// The rewritten statement, the original statement when it is unaffected or cannot safely be
    /// rewritten, or empty when every target was deliberately removed.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the directive was handled; <see langword="false"/> for an unknown
    /// statement or target syntax whose rewrite would be ambiguous.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when any argument is null.</exception>
    public static bool TryRewrite(
        string statement,
        IReadOnlySet<string> removedIds,
        IReadOnlyList<int?> edgeIndexes,
        out string replacement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        ArgumentNullException.ThrowIfNull(removedIds);
        ArgumentNullException.ThrowIfNull(edgeIndexes);

        replacement = statement;
        var kind = KindOf(statement, out var keywordLength);
        switch (kind)
        {
            case DirectiveKind.None:
                return false;
            case DirectiveKind.ClassDefinition:
                return true;
            case DirectiveKind.SingleNode:
                return RewriteSingleNode(statement, keywordLength, removedIds, out replacement);
            case DirectiveKind.LinkStyle when IsDefaultLinkStyle(statement, keywordLength):
                return true;
            case DirectiveKind.ClassList:
            case DirectiveKind.LinkStyle:
                return RewriteList(statement, kind, keywordLength, removedIds, edgeIndexes, out replacement);
            default:
                return false;
        }
    }

    private static bool RewriteSingleNode(
        string statement, int keywordLength, IReadOnlySet<string> removedIds, out string replacement)
    {
        replacement = statement;
        if (!TryReadSingleTarget(statement, keywordLength, out var target) ||
            !IsUnambiguousId(statement.Substring(target.Start, target.Length)))
        {
            return false;
        }

        var id = statement.Substring(target.Start, target.Length);
        if (removedIds.Contains(id))
        {
            replacement = string.Empty;
        }

        return true;
    }

    private static bool RewriteList(
        string statement,
        DirectiveKind kind,
        int keywordLength,
        IReadOnlySet<string> removedIds,
        IReadOnlyList<int?> edgeIndexes,
        out string replacement)
    {
        replacement = statement;
        if (!TryReadTargetList(statement, keywordLength, out var targets))
        {
            return false;
        }

        var removed = new bool[targets.Count];
        var mappedTexts = new string?[targets.Count];
        var surviving = 0;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = statement.Substring(targets[i].Start, targets[i].Length);
            if (kind == DirectiveKind.ClassList)
            {
                if (!IsUnambiguousId(target))
                {
                    return false;
                }

                removed[i] = removedIds.Contains(target);
            }
            else if (!TryMapEdge(target, edgeIndexes, out removed[i], out mappedTexts[i]))
            {
                return false;
            }

            if (!removed[i])
            {
                surviving++;
            }
        }

        if (surviving == 0)
        {
            replacement = string.Empty;
            return true;
        }

        var edits = new List<Edit>();
        for (var i = 0; i < targets.Count;)
        {
            if (removed[i])
            {
                var last = i;
                while (last + 1 < targets.Count && removed[last + 1])
                {
                    last++;
                }

                var start = last == targets.Count - 1 && i > 0 ? targets[i - 1].End : targets[i].Start;
                var end = last < targets.Count - 1 ? targets[last + 1].Start : targets[last].End;
                edits.Add(new Edit(start, end, null));
                i = last + 1;
                continue;
            }

            if (mappedTexts[i] is { } mapped)
            {
                edits.Add(new Edit(targets[i].Start, targets[i].End, mapped));
            }

            i++;
        }

        if (edits.Count == 0)
        {
            return true;
        }

        replacement = Apply(statement, edits);
        return true;
    }

    private static bool TryReadSingleTarget(string statement, int position, out Target target)
    {
        target = default;
        if (!SkipRequiredWhitespace(statement, ref position))
        {
            return false;
        }

        var start = position;
        while (position < statement.Length && !char.IsWhiteSpace(statement[position]))
        {
            position++;
        }

        if (position == start || position == statement.Length)
        {
            return false;
        }

        target = new Target(start, position);
        return true;
    }

    private static bool TryReadTargetList(string statement, int position, out List<Target> targets)
    {
        targets = [];
        if (!SkipRequiredWhitespace(statement, ref position))
        {
            return false;
        }

        while (position < statement.Length)
        {
            var start = position;
            while (position < statement.Length && statement[position] != ',' &&
                   !char.IsWhiteSpace(statement[position]))
            {
                position++;
            }

            if (position == start)
            {
                return false;
            }

            targets.Add(new Target(start, position));
            if (position == statement.Length)
            {
                return false;
            }

            SkipWhitespace(statement, ref position);
            if (position < statement.Length && statement[position] == ',')
            {
                position++;
                SkipWhitespace(statement, ref position);
                if (position == statement.Length)
                {
                    return false;
                }

                continue;
            }

            return position < statement.Length;
        }

        return false;
    }

    private static bool TryMapEdge(
        string target, IReadOnlyList<int?> edgeIndexes, out bool removed, out string? mappedText)
    {
        removed = false;
        mappedText = null;
        foreach (var character in target)
        {
            if (character is < '0' or > '9')
            {
                return false;
            }
        }

        if (!int.TryParse(target, NumberStyles.None, CultureInfo.InvariantCulture, out var original) ||
            original >= edgeIndexes.Count)
        {
            return false;
        }

        var mapped = edgeIndexes[original];
        if (mapped is null)
        {
            removed = true;
            return true;
        }

        if (mapped < 0)
        {
            return false;
        }

        if (mapped != original)
        {
            mappedText = mapped.Value.ToString(CultureInfo.InvariantCulture);
        }

        return true;
    }

    private static string Apply(string statement, List<Edit> edits)
    {
        var result = new StringBuilder(statement.Length);
        var position = 0;
        foreach (var edit in edits)
        {
            result.Append(statement, position, edit.Start - position);
            if (edit.Text is not null)
            {
                result.Append(edit.Text);
            }

            position = edit.End;
        }

        result.Append(statement, position, statement.Length - position);
        return result.ToString();
    }

    private static bool IsUnambiguousId(string target)
    {
        foreach (var character in target)
        {
            if (character is '\\' or '"' or '\'' or ',' or '[' or ']' or '{' or '}' or '(' or ')')
            {
                return false;
            }
        }

        return target.Length > 0;
    }

    private static DirectiveKind KindOf(string statement, out int keywordLength)
    {
        keywordLength = 0;
        while (keywordLength < statement.Length && !char.IsWhiteSpace(statement[keywordLength]))
        {
            keywordLength++;
        }

        var keyword = statement.AsSpan(0, keywordLength);
        if (keyword.SequenceEqual("classDef".AsSpan()))
        {
            return DirectiveKind.ClassDefinition;
        }

        if (keyword.SequenceEqual("class".AsSpan()))
        {
            return DirectiveKind.ClassList;
        }

        if (keyword.SequenceEqual("style".AsSpan()) || keyword.SequenceEqual("click".AsSpan()))
        {
            return DirectiveKind.SingleNode;
        }

        return keyword.SequenceEqual("linkStyle".AsSpan()) ? DirectiveKind.LinkStyle : DirectiveKind.None;
    }

    private static bool IsDefaultLinkStyle(string statement, int keywordLength)
    {
        var position = keywordLength;
        if (!SkipRequiredWhitespace(statement, ref position))
        {
            return false;
        }

        const string keyword = "default";
        return statement.IndexOf(keyword, position, StringComparison.Ordinal) == position &&
               (statement.Length == position + keyword.Length ||
                char.IsWhiteSpace(statement[position + keyword.Length]));
    }

    private static bool SkipRequiredWhitespace(string statement, ref int position)
    {
        var start = position;
        SkipWhitespace(statement, ref position);
        return position > start && position < statement.Length;
    }

    private static void SkipWhitespace(string statement, ref int position)
    {
        while (position < statement.Length && char.IsWhiteSpace(statement[position]))
        {
            position++;
        }
    }

    private enum DirectiveKind
    {
        None,
        ClassDefinition,
        ClassList,
        SingleNode,
        LinkStyle,
    }

    private readonly record struct Target(int Start, int End)
    {
        public int Length => End - Start;
    }

    private readonly record struct Edit(int Start, int End, string? Text);
}
