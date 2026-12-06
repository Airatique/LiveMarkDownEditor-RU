using System.Text.RegularExpressions;

namespace Domain;

/// <summary>A Mermaid subgraph, identified by its opening position rather than its displayed title (INV-102).</summary>
/// <param name="Index">The stable zero-based opening-order index.</param>
/// <param name="ParentIndex">The enclosing group's index, or <see cref="Root"/> at the top level.</param>
/// <param name="Title">The displayed group title.</param>
/// <param name="MermaidId">The explicit Mermaid ID, or <see langword="null"/> when Mermaid assigns one.</param>
public sealed record FlowchartGroup(int Index, int ParentIndex, string Title, string? MermaidId)
{
    /// <summary>The group index representing the flowchart root.</summary>
    public const int Root = -1;
}

/// <summary>The bounded Flowchart Group headers and nesting index for a Flowchart Source (INV-102).</summary>
public sealed partial class FlowchartGroupMap
{
    private readonly IReadOnlyList<FlowchartStatement> _opens;
    private readonly IReadOnlyList<FlowchartStatement?> _ends;
    private readonly Dictionary<int, int> _scopes;
    private readonly string[] _runtimeIds;

    private FlowchartGroupMap(
        IReadOnlyList<FlowchartGroup> groups,
        IReadOnlyList<int> closeOrder,
        IReadOnlyList<FlowchartStatement> opens,
        IReadOnlyList<FlowchartStatement?> ends,
        Dictionary<int, int> scopes,
        bool isValid)
    {
        Groups = groups;
        CloseOrder = closeOrder;
        _opens = opens;
        _ends = ends;
        _scopes = scopes;
        _runtimeIds = new string[groups.Count];
        var known = new HashSet<string>(StringComparer.Ordinal);
        for (int ordinal = 0; ordinal < closeOrder.Count; ordinal++)
        {
            var group = groups[closeOrder[ordinal]];
            // Mermaid counts every closing group, including those with an explicit ID.
            string id = group.MermaidId ?? (group.Title.Any(char.IsWhiteSpace) || opens[group.Index].Text == "subgraph"
                ? "subGraph" + ordinal : group.Title);
            _runtimeIds[group.Index] = id;
            isValid &= known.Add(id);
        }
        IsValid = isValid;
    }

    /// <summary>The Flowchart Groups in opening/preorder, with stable per-opening indices.</summary>
    public IReadOnlyList<FlowchartGroup> Groups { get; }

    /// <summary>Whether every group is closed, every <c>end</c> is matched, and effective Mermaid IDs are unique.</summary>
    public bool IsValid { get; }

    /// <summary>The known group indices in the order Mermaid closes them.</summary>
    public IReadOnlyList<int> CloseOrder { get; }

    /// <summary>Reads the group map from Mermaid source whose first statement is the flowchart header.</summary>
    /// <param name="source">The original Mermaid source.</param>
    /// <returns>The deterministic group and nesting index.</returns>
    public static FlowchartGroupMap Read(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return Read(FlowchartStatements.Read(source));
    }

    internal static FlowchartGroupMap Read(IReadOnlyList<FlowchartStatement> statements)
    {
        ArgumentNullException.ThrowIfNull(statements);
        var groups = new List<FlowchartGroup>();
        var opens = new List<FlowchartStatement>();
        var ends = new List<FlowchartStatement?>();
        var closeOrder = new List<int>();
        var scopes = new Dictionary<int, int>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<int>();
        bool valid = true;

        foreach (var statement in statements.Skip(1))
        {
            if (GroupStart().IsMatch(statement.Text))
            {
                int index = groups.Count;
                var group = ReadGroup(statement.Text, index, stack.Count == 0 ? FlowchartGroup.Root : stack.Peek());
                if (group.MermaidId is { } id && !ids.Add(id)) valid = false;
                groups.Add(group);
                opens.Add(statement);
                ends.Add(null);
                stack.Push(index);
            }
            else if (statement.Text == "end")
            {
                if (stack.Count == 0)
                {
                    valid = false;
                    continue;
                }
                int index = stack.Pop();
                ends[index] = statement;
                closeOrder.Add(index);
            }
            else
            {
                scopes[statement.Start] = stack.Count == 0 ? FlowchartGroup.Root : stack.Peek();
            }
        }

        return new(groups, closeOrder, opens, ends, scopes, valid && stack.Count == 0);
    }

    internal int ScopeOf(int statementStart) =>
        _scopes.TryGetValue(statementStart, out int index) ? index : FlowchartGroup.Root;

    internal FlowchartStatement? EndOf(int groupIndex) => _ends[groupIndex];

    internal FlowchartStatement OpenOf(int groupIndex) => _opens[groupIndex];

    internal string RuntimeId(int groupIndex) => _runtimeIds[groupIndex] ?? Groups[groupIndex].MermaidId ?? "";

    private static FlowchartGroup ReadGroup(string text, int index, int parentIndex)
    {
        string declaration = text["subgraph".Length..].Trim();
        if (declaration.Length == 0) return new(index, parentIndex, "Группа", null);
        var header = GroupHeader().Match(declaration);
        if (!header.Success) return new(index, parentIndex, MermaidText.Unquote(declaration), null);
        string id = header.Groups["id"].Value;
        var title = header.Groups["title"];
        return new(index, parentIndex, title.Success ? MermaidText.Unquote(title.Value) : id, id);
    }

    [GeneratedRegex(@"^subgraph(?:\s|$)")]
    private static partial Regex GroupStart();

    [GeneratedRegex("^(?<id>" + FlowchartChain.Identifier + @")(?:\s*\[(?<title>.*)\])?$", RegexOptions.Singleline)]
    private static partial Regex GroupHeader();
}
