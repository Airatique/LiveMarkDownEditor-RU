using System.Text.RegularExpressions;

namespace Domain;

/// <summary>Original Flowchart Source and the source locations of the Diagram Graph it exposes (INV-101).</summary>
public sealed partial class FlowchartSource
{
    private sealed record Entry(FlowchartStatement Statement, FlowchartChain? Chain = null, int FirstEdge = 0,
        bool IsStyle = false, bool IsOpaque = false);

    private readonly string _original;
    private readonly FlowchartStatement _header;
    private readonly List<Entry> _entries = [];
    private readonly HashSet<string> _reserved = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FlowchartNodeToken> _definitions = new(StringComparer.Ordinal);
    // Global ordinals include links to subgraphs, which are kept as source and have no canvas edge.
    private readonly List<int?> _globalEdges = [];
    private readonly Dictionary<int, string> _edgeIds = [];
    private readonly HashSet<string> _opaqueDefinitions = new(StringComparer.Ordinal);
    private bool _balanced = true;
    private bool _unknownLinkCount;

    private FlowchartSource(string source, IReadOnlyList<FlowchartStatement> lines, FlowDirection direction)
    {
        _original = source;
        _header = lines[0];
        var groups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var statement in lines.Skip(1))
        {
            foreach (Match id in Identifiers().Matches(statement.Text)) _reserved.Add(id.Value);
            var group = GroupHeader().Match(statement.Text);
            if (group.Success) groups.Add(group.Groups["id"].Value);
        }

        var edges = new List<DiagramEdge>();
        var nodes = new Dictionary<string, DiagramNode>(StringComparer.Ordinal);
        int depth = 0;
        foreach (var statement in lines.Skip(1))
        {
            string text = statement.Text;
            if (GroupStart().IsMatch(text))
            {
                depth++;
                continue;
            }
            if (text == "end")
            {
                if (--depth < 0) _balanced = false;
                continue;
            }
            if (MermaidDirection.TryReadStatement(text, out _)) continue;
            if (FlowchartStyleDirectives.IsDirective(text))
            {
                _entries.Add(new(statement, IsStyle: true));
                continue;
            }

            var chain = FlowchartChain.Read(text);
            if (chain is null || chain.Nodes.Any(n => groups.Contains(n.Id)))
            {
                _entries.Add(new(statement, IsOpaque: true));
                foreach (Match definition in OpaqueDefinitions().Matches(text))
                    _opaqueDefinitions.Add(definition.Groups["id"].Value);
                if (chain is not null)
                {
                    foreach (var _ in chain.Links) _globalEdges.Add(null);
                }
                else if (PossibleLink().IsMatch(text))
                {
                    _unknownLinkCount = true;
                }
                continue;
            }

            _entries.Add(new(statement, chain, edges.Count));
            foreach (var token in chain.Nodes)
            {
                if (!nodes.ContainsKey(token.Id) || token.Shape.HasValue)
                {
                    nodes[token.Id] = new(new NodeId(token.Id), token.Label ?? token.Id, token.Shape ?? NodeShape.Rectangle);
                    _definitions[token.Id] = token;
                }
            }
            for (int i = 0; i < chain.Links.Count; i++)
            {
                var link = chain.Links[i];
                _globalEdges.Add(edges.Count);
                if (link.Id is { } id) _edgeIds.Add(edges.Count, id);
                edges.Add(new(nodes[chain.Nodes[i].Id].Id, nodes[chain.Nodes[i + 1].Id].Id, link.Label, link.Kind));
            }
        }
        _balanced &= depth == 0;
        Graph = DiagramGraph.Create(DiagramKind.Flowchart, direction, nodes.Values, edges);
    }

    /// <summary>The editable nodes and links in original declaration order.</summary>
    public DiagramGraph Graph { get; }

    /// <summary>Returns whether the source has already used an ID, including subgraphs and opaque statements.</summary>
    public bool ContainsIdentifier(string id) => _reserved.Contains(id);

    /// <summary>Reads a flowchart or graph, including an optional Mermaid configuration and leading comments.</summary>
    public static FlowchartSource? Read(string? source)
    {
        if (string.IsNullOrWhiteSpace(source)) return null;
        var lines = FlowchartStatements.Read(source);
        if (lines.Count == 0) return null;
        var match = Header().Match(lines[0].Text);
        return match.Success ? new(source, lines, MermaidDirection.Read(match.Groups["dir"].Value)) : null;
    }

    [GeneratedRegex(@"^(?:graph|flowchart)\b(?:[ \t]+(?<dir>TD|TB|LR|RL|BT))?$", RegexOptions.IgnoreCase)]
    private static partial Regex Header();

    [GeneratedRegex("""^subgraph\s+(?<id>[\p{L}\p{N}_.-]+)(?:\s*\[.*|$)""")]
    private static partial Regex GroupHeader();

    [GeneratedRegex(@"^subgraph(?:\s|$)")]
    private static partial Regex GroupStart();

    [GeneratedRegex(@"[\p{L}\p{N}_]+(?:[.-][\p{L}\p{N}_]+)*")]
    private static partial Regex Identifiers();

    [GeneratedRegex(@"--|==|-\.\s*|~~~")]
    private static partial Regex PossibleLink();

    [GeneratedRegex(@"(?<id>" + FlowchartChain.Identifier + @")[ \t]*(?:@\s*\{|[\[({])")]
    private static partial Regex OpaqueDefinitions();
}
