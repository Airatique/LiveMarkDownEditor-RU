using System.Text.RegularExpressions;

namespace Domain;

internal sealed record FlowchartNodeToken(string Id, int Start, int ShapeStart, int ShapeEnd, int End,
    string? Inner = null, NodeShape? Shape = null)
{
    internal string? Label => Inner is null ? null : MermaidText.Unquote(Inner);
}

internal sealed record FlowchartLinkToken(int Start, int End, string? Id, string? Label, EdgeKind Kind);

/// <summary>One declaration or a chain of nodes and links, with offsets into its original statement.</summary>
internal sealed partial record FlowchartChain(List<FlowchartNodeToken> Nodes, List<FlowchartLinkToken> Links)
{
    internal const string Identifier = @"[\p{L}\p{N}_](?:[\p{L}\p{N}_.]|-(?=[\p{L}\p{N}_]))*";
    private static readonly (string Open, string Close, NodeShape Shape)[] Shapes =
    [
        ("([", "])", NodeShape.Stadium), ("((", "))", NodeShape.Circle), ("[", "]", NodeShape.Rectangle),
        ("(", ")", NodeShape.Rounded), ("{", "}", NodeShape.Diamond),
    ];

    internal static FlowchartChain? Read(string text)
    {
        int pos = 0;
        var nodes = new List<FlowchartNodeToken>();
        var links = new List<FlowchartLinkToken>();
        while (true)
        {
            if (ReadNode(text, ref pos) is not { } node) return null;
            nodes.Add(node);
            pos = SkipSpace(text, pos);
            if (pos == text.Length) return new(nodes, links);
            if (ReadLink(text, ref pos) is not { } link) return null;
            links.Add(link);
            pos = SkipSpace(text, pos);
        }
    }

    // Parallel endpoints use the same node and link tokens but describe a Cartesian product.
    // Membership needs only the endpoints and keeps the original statement intact for rendering.
    internal static string[]? ReadParallelMembers(string text)
    {
        if (!text.Contains('&')) return null;
        var ids = new List<string>();
        int pos = 0;
        while (ReadNode(text, ref pos) is { } node)
        {
            ids.Add(node.Id);
            pos = SkipSpace(text, pos);
            if (pos == text.Length) return ids.ToArray();
            if (text[pos] == '&') pos++;
            else if (ReadLink(text, ref pos) is null) break;
            pos = SkipSpace(text, pos);
        }
        return null;
    }

    private static FlowchartNodeToken? ReadNode(string text, ref int pos)
    {
        var id = IdPattern().Match(text, pos);
        if (!id.Success) return null;
        int start = pos, idEnd = pos + id.Length, shapeEnd = idEnd;
        pos = SkipSpace(text, idEnd);
        int shapeStart = pos;
        string? inner = null;
        NodeShape? shape = null;
        foreach (var form in Shapes)
        {
            if (!text.AsSpan(pos).StartsWith(form.Open)) continue;
            int begin = pos + form.Open.Length;
            // Double brackets, cylinders, parallelograms and hexagons are distinct Mermaid shapes.
            if (begin < text.Length && (form.Open == "[" && text[begin] is '[' or '(' or '/' or '\\'
                || form.Open == "{" && text[begin] == '{')) return null;
            bool quoted = false;
            int close = begin;
            for (; close < text.Length; close++)
            {
                if (text[close] == '"') quoted = !quoted;
                else if (!quoted && text.AsSpan(close).StartsWith(form.Close)) break;
            }
            if (close == text.Length) return null;
            inner = text[begin..close];
            shape = form.Shape;
            shapeEnd = close + form.Close.Length;
            break;
        }
        pos = shapeEnd;
        while (text.AsSpan(pos).StartsWith(":::"))
        {
            var style = IdPattern().Match(text, pos + 3);
            if (!style.Success) return null;
            pos += 3 + style.Length;
        }
        return new(id.Value, start, shape is null ? idEnd : shapeStart, shapeEnd, pos, inner, shape);
    }

    private static FlowchartLinkToken? ReadLink(string text, ref int pos)
    {
        var name = EdgeIdPattern().Match(text, pos);
        if (name.Success) pos += name.Length;
        int start = pos;
        var op = OpPattern().Match(text, pos);
        if (op.Success)
        {
            pos += op.Length;
            string? label = null;
            int pipe = SkipSpace(text, pos);
            if (pipe < text.Length && text[pipe] == '|')
            {
                bool quoted = false;
                int end = pipe + 1;
                for (; end < text.Length; end++)
                {
                    if (text[end] == '"') quoted = !quoted;
                    if (text[end] == '|' && !quoted) break;
                }
                if (end == text.Length) return null;
                label = MermaidText.Unquote(text[(pipe + 1)..end]);
                pos = end + 1;
            }
            return new(start, pos, name.Success ? name.Groups["id"].Value : null, label, Kind(op.Value));
        }

        var labelled = TextLinkPattern().Match(text, pos);
        if (!labelled.Success) return null;
        string prefix = labelled.Groups["prefix"].Value, tail = labelled.Groups["tail"].Value;
        if ((prefix, tail) is not (("--", "-->") or ("-.", ".->") or ("==", "==>"))) return null;
        pos += labelled.Length;
        return new(start, pos, name.Success ? name.Groups["id"].Value : null,
            MermaidText.Unquote(labelled.Groups["label"].Value), Kind(tail == ".->" ? "-.->" : tail));
    }

    private static EdgeKind Kind(string token) => token switch
    {
        "-.->" => EdgeKind.Dotted, "==>" => EdgeKind.Thick, "---" => EdgeKind.Open, _ => EdgeKind.Arrow,
    };

    internal static string NodeShapeText(NodeShape shape, string inner)
    {
        var form = Array.Find(Shapes, s => s.Shape == shape);
        return form.Open + inner + form.Close;
    }

    private static int SkipSpace(string text, int pos)
    {
        while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
        return pos;
    }

    [GeneratedRegex(@"\G" + Identifier)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\G(?<id>" + Identifier + @")@")]
    private static partial Regex EdgeIdPattern();

    [GeneratedRegex(@"\G(?:-\.->|==>|-->|---)")]
    private static partial Regex OpPattern();

    [GeneratedRegex("""\G(?<prefix>--|-\.|==)[ \t]+(?<label>"[^"]*"|[^"\r\n]+?)[ \t]+(?<tail>-->|\.->|==>)""")]
    private static partial Regex TextLinkPattern();
}
