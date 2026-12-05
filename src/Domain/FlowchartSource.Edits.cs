using System.Text;
using System.Text.RegularExpressions;

namespace Domain;

public sealed partial class FlowchartSource
{
    /// <summary>Applies an edit to the source. Original edge indices distinguish parallel links.
    /// New edges use null. Returns the original text if an affected reference cannot be safely rewritten.</summary>
    public bool TryApply(DiagramGraph graph, IReadOnlyList<int?> edgeOrigins, out string source)
    {
        source = _original;
        if (graph.Kind != DiagramKind.Flowchart || graph.Edges.Count != edgeOrigins.Count) return false;
        var edges = new Dictionary<int, DiagramEdge>();
        int last = -1;
        bool hasNew = false;
        for (int i = 0; i < edgeOrigins.Count; i++)
        {
            if (edgeOrigins[i] is not { } old) { hasNew = true; continue; }
            if (hasNew || old <= last || old >= Graph.Edges.Count) return false;
            var edge = graph.Edges[i];
            if (Graph.Edges[old].FromId != edge.FromId || Graph.Edges[old].ToId != edge.ToId) return false;
            edges.Add(old, edge);
            last = old;
        }
        if (!hasNew && edges.Count == Graph.Edges.Count && graph.Direction == Graph.Direction &&
            Graph.Nodes.SequenceEqual(graph.Nodes) && Graph.Edges.SequenceEqual(graph.Edges)) return true;
        if (!_balanced) return false;

        var nodes = graph.Nodes.ToDictionary(n => n.Id.Value, StringComparer.Ordinal);
        foreach (var old in Graph.Nodes)
            if (_opaqueDefinitions.Contains(old.Id.Value) && nodes.TryGetValue(old.Id.Value, out var updated) && old != updated)
                return false;
        var removedIds = _definitions.Keys.Where(id => !nodes.ContainsKey(id)).ToHashSet(StringComparer.Ordinal);
        foreach (var (index, id) in _edgeIds)
            if (!edges.ContainsKey(index)) removedIds.Add(id);
        var additions = graph.Nodes.Where(n => !_definitions.ContainsKey(n.Id.Value)).ToList();
        if (additions.Any(n => ContainsIdentifier(n.Id.Value))) return false;

        int kept = 0;
        int?[] styleIndices = _globalEdges.Select(idx =>
            idx is null || edges.ContainsKey(idx.Value) ? (int?)kept++ : null).ToArray();
        var result = new StringBuilder(_original.Length);
        int cursor = 0;
        if (graph.Direction != Graph.Direction)
        {
            var token = Header().Match(_header.Text).Groups["dir"];
            string direction = MermaidDirection.HeaderToken(graph.Direction);
            int position = token.Success ? _header.Start + token.Index : _header.End;
            result.Append(_original, 0, position).Append(token.Success ? direction : " " + direction);
            cursor = position + token.Length;
        }
        foreach (var entry in _entries)
        {
            string text = entry.Statement.Text, replacement = text;
            if (entry.IsStyle)
            {
                bool edgesRemoved = edges.Count != Graph.Edges.Count;
                if (!edgesRemoved && (removedIds.Count == 0 || IndexedStyle().IsMatch(text))) continue;
                if (_unknownLinkCount && edgesRemoved && IndexedStyle().IsMatch(text)) return false;
                if (!FlowchartStyleDirectives.TryRewrite(text, removedIds, styleIndices, out replacement)) return false;
            }
            else if (entry.IsOpaque)
            {
                if (removedIds.Count == 0) continue;
                var metadata = StandaloneMetadata().Match(text);
                if (metadata.Success)
                {
                    if (removedIds.Contains(metadata.Groups["id"].Value)) replacement = string.Empty;
                }
                else if (Identifiers().Matches(text).Any(m => removedIds.Contains(m.Value))) return false;
            }
            else if (entry.Chain is { } chain)
            {
                replacement = RewriteChain(text, chain, entry.FirstEdge, nodes, edges);
            }
            if (replacement == text) continue;
            result.Append(_original, cursor, entry.Statement.Start - cursor).Append(replacement);
            cursor = entry.Statement.End;
            if (replacement.Length == 0)
            {
                int separator = cursor;
                while (separator < _original.Length && _original[separator] is ' ' or '\t') separator++;
                if (separator < _original.Length && _original[separator] == ';') cursor = separator + 1;
            }
        }
        result.Append(_original, cursor, _original.Length - cursor);
        var newStatements = additions.Select(FlowchartMermaidFormat.NodeDeclaration).Concat(
            graph.Edges.Where((_, i) => edgeOrigins[i] is null).Select(FlowchartMermaidFormat.EdgeLine)).ToList();
        if (newStatements.Count > 0)
        {
            var ending = Regex.Match(_original, @"\r\n|\r|\n");
            string newline = ending.Success ? ending.Value : "\n";
            bool finalNewline = result.Length > 0 && result[^1] is '\r' or '\n';
            if (!finalNewline) result.Append(newline);
            result.AppendJoin(newline, newStatements.Select(line => "    " + line));
            if (finalNewline) result.Append(newline);
        }
        source = result.ToString();
        return true;
    }

    private string RewriteChain(string text, FlowchartChain chain, int firstEdge,
        Dictionary<string, DiagramNode> nodes, Dictionary<int, DiagramEdge> edges)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < chain.Nodes.Count; i++)
        {
            var token = chain.Nodes[i];
            if (!nodes.TryGetValue(token.Id, out var updated)) continue;
            int edgeIndex = firstEdge + i - 1;
            if (i > 0 && edges.TryGetValue(edgeIndex, out var edge))
            {
                var link = chain.Links[i - 1];
                int afterNode = chain.Nodes[i - 1].End;
                if (Graph.Edges[edgeIndex] == edge)
                    result.Append(text, afterNode, token.Start - afterNode);
                else
                {
                    result.Append(text, afterNode, link.Start - afterNode);
                    result.Append(FlowchartMermaidFormat.EdgeSyntax(edge));
                    result.Append(text, link.End, token.Start - link.End);
                }
            }
            else if (result.Length > 0) result.Append("; ");

            string originalLabel = token.Label?.Trim() ?? token.Id;
            if (!ReferenceEquals(token, _definitions[token.Id]) ||
                (updated.Label == originalLabel && updated.Shape == (token.Shape ?? NodeShape.Rectangle)))
            {
                result.Append(text, token.Start, token.End - token.Start);
                continue;
            }
            result.Append(text, token.Start, token.ShapeStart - token.Start);
            string inner = token.Inner is not null && originalLabel == updated.Label ? token.Inner : MermaidText.Quote(updated.Label);
            result.Append(FlowchartChain.NodeShapeText(updated.Shape, inner));
            result.Append(text, token.ShapeEnd, token.End - token.ShapeEnd);
        }
        return result.ToString();
    }

    [GeneratedRegex(@"^linkStyle\s+(?!default\b)", RegexOptions.IgnoreCase)]
    private static partial Regex IndexedStyle();

    [GeneratedRegex(@"^(?<id>" + FlowchartChain.Identifier + @")@\s*\{.*\}$", RegexOptions.Singleline)]
    private static partial Regex StandaloneMetadata();
}
