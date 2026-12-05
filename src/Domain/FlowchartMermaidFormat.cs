namespace Domain;

/// <summary>Canonical spelling for a new Flowchart and for elements added to an existing Flowchart Source.</summary>
internal static class FlowchartMermaidFormat
{
    internal static string Emit(DiagramGraph graph)
    {
        var lines = new List<string> { $"flowchart {MermaidDirection.HeaderToken(graph.Direction)}" };
        lines.AddRange(graph.Nodes.Select(node => "    " + NodeDeclaration(node)));
        lines.AddRange(graph.Edges.Select(edge => "    " + EdgeLine(edge)));
        return string.Join("\n", lines);
    }

    internal static string NodeDeclaration(DiagramNode node) =>
        node.Id.Value + FlowchartChain.NodeShapeText(node.Shape, MermaidText.Quote(node.Label));

    internal static string EdgeLine(DiagramEdge edge) =>
        $"{edge.FromId.Value} {EdgeSyntax(edge)} {edge.ToId.Value}";

    internal static string EdgeSyntax(DiagramEdge edge)
    {
        string op = edge.Kind switch
        {
            EdgeKind.Dotted => "-.->",
            EdgeKind.Thick => "==>",
            EdgeKind.Open => "---",
            _ => "-->",
        };
        return edge.Label is { } label ? $"{op}|{MermaidText.Encode(label, "|")}|" : op;
    }
}
