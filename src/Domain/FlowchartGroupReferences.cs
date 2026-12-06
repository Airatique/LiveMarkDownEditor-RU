using System.Text;
using System.Text.RegularExpressions;

namespace Domain;

internal static partial class FlowchartGroupReferences
{
    internal static bool TryRemove(string source, string groupId, out string result)
    {
        result = source;
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(groupId);

        var statements = FlowchartStatements.Read(source);
        var map = FlowchartGroupMap.Read(statements);
        if (!map.IsValid || map.Groups.Count(g => map.RuntimeId(g.Index) == groupId) != 1) return false;

        var chains = new Dictionary<int, FlowchartEndpointLists>();
        var indexes = new FlowchartGroupEdgeIndexes();
        var removedIds = new HashSet<string>(StringComparer.Ordinal) { groupId };
        bool unknownLinkCount = false;
        foreach (var statement in statements.Skip(1))
        {
            string text = statement.Text;
            if (IsStructural(text)) continue;
            if (FlowchartStyleDirectives.IsDirective(text)) continue;

            var chain = FlowchartChain.ReadEndpointLists(text);
            if (chain is null)
            {
                if (PossibleLink().IsMatch(text)) unknownLinkCount = true;
                continue;
            }

            chains.Add(statement.Start, chain);
            if (!indexes.TryAdd(chain, groupId)) return false;
            for (int i = 0; i < chain.Links.Count; i++)
            {
                if (chain.Links[i].Id is { } id && chain.RemovesNamedEdge(i, groupId)) removedIds.Add(id);
            }
        }

        var rewritten = new StringBuilder(source.Length);
        int cursor = 0;
        foreach (var statement in statements.Skip(1))
        {
            string text = statement.Text, replacement = text;
            if (IsStructural(text)) continue;
            if (FlowchartStyleDirectives.IsDirective(text))
            {
                bool indexed = IndexedStyle().IsMatch(text);
                if (!indexes.Changed && indexed) continue;
                if (unknownLinkCount && indexed) return false;
                if (!FlowchartStyleDirectives.TryRewrite(text, removedIds, indexes, out replacement))
                    return false;
            }
            else if (chains.TryGetValue(statement.Start, out var chain))
            {
                if (chain.Stages.All(stage => stage.All(node => node.Id != groupId))) continue;
                replacement = chain.WithoutGroup(text, groupId);
            }
            else
            {
                var metadata = StandaloneMetadata().Match(text);
                if (metadata.Success)
                {
                    if (removedIds.Contains(metadata.Groups["id"].Value)) replacement = string.Empty;
                }
                else if (Identifiers().Matches(text).Any(match => removedIds.Contains(match.Value)))
                {
                    return false;
                }
            }

            if (replacement == text) continue;
            rewritten.Append(source, cursor, statement.Start - cursor).Append(replacement);
            cursor = statement.End;
            if (replacement.Length == 0)
            {
                int separator = cursor;
                while (separator < source.Length && source[separator] is ' ' or '\t') separator++;
                if (separator < source.Length && source[separator] == ';') cursor = separator + 1;
            }
        }

        rewritten.Append(source, cursor, source.Length - cursor);
        result = rewritten.ToString();
        return true;
    }

    private static bool IsStructural(string text) =>
        text == "end" || GroupStart().IsMatch(text) || MermaidDirection.TryReadStatement(text, out _);

    [GeneratedRegex(@"^subgraph(?:\s|$)")]
    private static partial Regex GroupStart();

    [GeneratedRegex(@"^linkStyle\s+(?!default\b)", RegexOptions.IgnoreCase)]
    private static partial Regex IndexedStyle();

    [GeneratedRegex(@"^(?<id>" + FlowchartChain.Identifier + @")@\s*\{.*\}$", RegexOptions.Singleline)]
    private static partial Regex StandaloneMetadata();

    [GeneratedRegex(@"[\p{L}\p{N}_]+(?:[.-][\p{L}\p{N}_]+)*")]
    private static partial Regex Identifiers();

    [GeneratedRegex(@"--|==|-\.\s*|~~~")]
    private static partial Regex PossibleLink();
}
