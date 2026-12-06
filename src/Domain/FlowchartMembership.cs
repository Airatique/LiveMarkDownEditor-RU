using System.Text;
using System.Text.RegularExpressions;

namespace Domain;

/// <summary>Reads and edits direct subgraph membership using Mermaid's first-closing-group rule (INV-102).</summary>
public sealed partial class FlowchartMembership
{
    private sealed record Line(FlowchartStatement Span, int Scope, string[]? Members, bool Single, bool Directive);
    private sealed record Change(int Start, int Length, string Text);

    private readonly string _source;
    private readonly List<Line> _lines = [];
    private readonly Dictionary<string, int> _owners = new(StringComparer.Ordinal);
    private readonly HashSet<string> _edgeIds = new(StringComparer.Ordinal);

    private FlowchartMembership(string source)
    {
        _source = source;
        var statements = FlowchartStatements.Read(source);
        Map = FlowchartGroupMap.Read(statements);
        foreach (var statement in statements.Skip(1))
        {
            string text = statement.Text;
            if (text == "end" || GroupStart().IsMatch(text) || MermaidDirection.TryReadStatement(text, out _)) continue;
            int scope = Map.ScopeOf(statement.Start);
            bool directive = FlowchartStyleDirectives.IsDirective(text);
            var chain = directive ? null : FlowchartChain.ReadEndpointLists(text);
            var ids = chain?.Stages.SelectMany(stage => stage).Select(n => n.Id).ToArray();
            if (chain is not null)
                foreach (var link in chain.Links) if (link.Id is { } id) _edgeIds.Add(id);
            _lines.Add(new(statement, scope, ids, ids?.Length == 1, directive));
        }
        var members = new Dictionary<int, HashSet<string>>();
        for (int i = 0; i < _lines.Count; i++)
        {
            var line = _lines[i];
            if (!line.Directive && line.Members is null && Metadata().Match(line.Span.Text) is { Success: true } match)
            {
                string id = match.Groups["id"].Value;
                line = _lines[i] = _edgeIds.Contains(id) ? line with { Directive = true }
                    : line with { Members = [id], Single = true };
            }
            if (line.Scope == FlowchartGroup.Root || line.Members is null) continue;
            if (!members.TryGetValue(line.Scope, out var ids)) members[line.Scope] = ids = new(StringComparer.Ordinal);
            ids.UnionWith(line.Members);
        }
        // A nested declaration itself contributes its ID to the parent in Mermaid's parser.
        foreach (var group in Map.Groups.Where(g => g.ParentIndex != FlowchartGroup.Root))
        {
            if (!members.TryGetValue(group.ParentIndex, out var ids)) members[group.ParentIndex] = ids = new(StringComparer.Ordinal);
            ids.Add(Map.RuntimeId(group.Index));
        }
        foreach (int group in Map.CloseOrder)
            if (members.TryGetValue(group, out var ids))
                foreach (string id in ids) _owners.TryAdd(id, group);
    }

    /// <summary>The source's group hierarchy in declaration order.</summary>
    public FlowchartGroupMap Map { get; }

    /// <summary>The source against which pending group and node placements are indexed.</summary>
    public string Source => _source;

    /// <summary>Reads a source document without changing it.</summary>
    public static FlowchartMembership Read(string source) => new(source);

    /// <summary>The direct owner of an editable node, or the diagram root.</summary>
    public int GroupOf(string id) => _owners.GetValueOrDefault(id, FlowchartGroup.Root);

    /// <summary>Applies new groups and direct node placements to the original source. Returns the input intact on a conflict.</summary>
    public bool TryApply(IReadOnlyList<FlowchartGroup> added, IReadOnlyDictionary<string, int> placements, out string source)
    {
        source = _source;
        if (added.Count == 0 && placements.Count == 0) return true;
        if (!Map.IsValid || !ValidGroups(added)) return false;
        int groupCount = Map.Groups.Count + added.Count;
        var moves = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, target) in placements)
        {
            if (target < FlowchartGroup.Root || target >= groupCount) return false;
            if (GroupOf(id) != target) moves.Add(id, target);
        }
        if (added.Count == 0 && moves.Count == 0) return true;

        var occurrences = moves.Keys.ToDictionary(id => id, _ => new List<Line>(), StringComparer.Ordinal);
        foreach (var line in _lines)
        {
            if (line.Members is { } members)
            {
                foreach (string id in members.Distinct(StringComparer.Ordinal))
                    if (occurrences.TryGetValue(id, out var lines)) lines.Add(line);
            }
            else if (!line.Directive && line.Scope != FlowchartGroup.Root &&
                     Ids().Matches(line.Span.Text).Any(m => moves.TryGetValue(m.Value, out int target) && target != line.Scope))
                return false;
        }

        var simple = new HashSet<int>();
        var replayFrom = new Dictionary<int, int>();
        var insertions = new Dictionary<int, List<string>>();
        foreach (var (id, target) in moves)
        {
            var lines = occurrences[id];
            if (lines.Count == 0) return false;
            if (lines.Count == 1 && lines[0].Single)
            {
                var span = lines[0].Span;
                simple.Add(span.Start);
                Append(insertions, target, span.Text);
                continue;
            }
            if (target != FlowchartGroup.Root && !lines.Any(line => line.Scope == target))
                Append(insertions, target, id);
            foreach (var line in lines.Where(line => line.Scope != FlowchartGroup.Root && line.Scope != target))
            {
                int outer = TopGroup(line.Scope);
                replayFrom[outer] = Math.Min(line.Span.Start, replayFrom.GetValueOrDefault(outer, int.MaxValue));
            }
        }

        var edits = new List<Change>();
        var replays = new Dictionary<int, List<string>>();
        foreach (var line in _lines)
        {
            var span = line.Span;
            if (simple.Contains(span.Start)) { edits.Add(RemoveStatement(span)); continue; }
            if (line.Scope == FlowchartGroup.Root) continue;
            int outer = TopGroup(line.Scope);
            if (!replayFrom.TryGetValue(outer, out int first) || span.Start < first) continue;
            // Endpoints written inside a subgraph implicitly become members. Leave just their intended
            // memberships here and replay the actual declarations at root, keeping global edge/style order.
            if (line.Members is null && !line.Directive) return false;
            var anchors = line.Members?.Distinct(StringComparer.Ordinal)
                .Where(id => !moves.TryGetValue(id, out int target) || target == line.Scope);
            string retained = anchors is null ? "" : string.Join("; ", anchors);
            edits.Add(retained.Length == 0 ? RemoveStatement(span) : new(span.Start, span.Text.Length, retained));
            Append(replays, outer, span.Text);
        }

        foreach (var (group, replay) in replays)
            InsertAfterGroup(edits, Map.EndOf(group)!, replay);
        var addedByParent = added.ToLookup(g => g.ParentIndex);
        foreach (int parent in insertions.Keys.Concat(added.Select(g => g.ParentIndex)).Distinct().Order())
        {
            if (parent >= Map.Groups.Count) continue; // emitted recursively with its new parent
            var body = Body(parent, "", insertions, addedByParent).ToList();
            if (parent == FlowchartGroup.Root) InsertAtEnd(edits, body);
            else InsertBeforeEnd(edits, Map.EndOf(parent)!, body);
        }
        string proposed = ApplyChanges(edits);
        if (added.Count > 0 && Map.Groups.Any(g => g.MermaidId is null))
        {
            var children = Map.Groups.Concat(added).ToLookup(g => g.ParentIndex);
            var order = GroupsUnder(FlowchartGroup.Root).ToList();
            if (WithOriginalIds(proposed, order) is not { } pinned) return false;
            proposed = pinned._source;

            IEnumerable<int> GroupsUnder(int parent)
            {
                foreach (var group in children[parent])
                {
                    yield return group.Index;
                    foreach (int child in GroupsUnder(group.Index)) yield return child;
                }
            }
        }
        source = proposed;
        return true;
    }

    private string ApplyChanges(List<Change> edits)
    {
        var result = new StringBuilder(_source);
        // At the same offset a replacement must run before an insertion. Reversing additions also
        // keeps a replay before a root append when the last original character closes a group.
        foreach (var edit in edits.AsEnumerable().Reverse().OrderByDescending(e => e.Start).ThenByDescending(e => e.Length))
            result.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text);
        return result.ToString();
    }

    private bool ValidGroups(IReadOnlyList<FlowchartGroup> added)
    {
        if (added.Count == 0) return true;
        var used = new HashSet<string>(_edgeIds, StringComparer.Ordinal);
        foreach (var group in Map.Groups) used.Add(Map.RuntimeId(group.Index));
        foreach (var line in _lines) if (line.Members is { } ids) used.UnionWith(ids);
        for (int i = 0; i < added.Count; i++)
        {
            var group = added[i];
            if (group.Index != Map.Groups.Count + i || group.ParentIndex < FlowchartGroup.Root || group.ParentIndex >= group.Index ||
                group.MermaidId is not string id || !ValidId().IsMatch(id) || !used.Add(id) ||
                string.IsNullOrWhiteSpace(group.Title) || group.Title.Any(char.IsControl)) return false;
        }
        return true;
    }

    private int TopGroup(int index)
    {
        while (Map.Groups[index].ParentIndex != FlowchartGroup.Root) index = Map.Groups[index].ParentIndex;
        return index;
    }

    private static void Append(Dictionary<int, List<string>> groups, int index, string line)
    {
        if (!groups.TryGetValue(index, out var body)) groups[index] = body = [];
        body.Add(line);
    }

    private static IEnumerable<string> Body(int group, string indent, Dictionary<int, List<string>> declarations,
        ILookup<int, FlowchartGroup> children)
    {
        if (declarations.TryGetValue(group, out var lines)) foreach (string line in lines) yield return indent + line;
        foreach (var child in children[group])
        {
            yield return indent + "subgraph " + child.MermaidId + " [\"" + MermaidText.Encode(child.Title, "#") + "\"]";
            foreach (string line in Body(child.Index, indent + "    ", declarations, children)) yield return line;
            yield return indent + "end";
        }
    }

    private string NewLine => _source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : _source.Contains('\r') ? "\r" : "\n";

    private Change RemoveStatement(FlowchartStatement span)
    {
        int end = span.End;
        while (end < _source.Length && _source[end] is ' ' or '\t') end++;
        if (end < _source.Length && _source[end] == ';') return new(span.Start, end + 1 - span.Start, "");
        var prefix = LinePrefix(span.Start);
        if (string.IsNullOrWhiteSpace(prefix) && (end == _source.Length || _source[end] is '\r' or '\n'))
        {
            if (end < _source.Length && _source[end] == '\r') end++;
            if (end < _source.Length && _source[end] == '\n') end++;
            int start = span.Start - prefix.Length;
            return new(start, end - start, "");
        }
        return new(span.Start, span.Text.Length, "");
    }

    private string LinePrefix(int position)
    {
        int start = position;
        while (start > 0 && _source[start - 1] is not ('\r' or '\n')) start--;
        return _source[start..position];
    }

    private void InsertBeforeEnd(List<Change> edits, FlowchartStatement end, List<string> body)
    {
        string prefix = LinePrefix(end.Start), eol = NewLine;
        if (string.IsNullOrWhiteSpace(prefix))
            edits.Add(new(end.Start - prefix.Length, 0, string.Concat(body.Select(line => prefix + "    " + line + eol))));
        else
            edits.Add(new(end.Start, 0, eol + string.Join(eol, body) + eol));
    }

    private void InsertAfterGroup(List<Change> edits, FlowchartStatement end, List<string> replay)
    {
        int pos = end.End;
        while (pos < _source.Length && _source[pos] is ' ' or '\t') pos++;
        if (pos < _source.Length && _source[pos] == ';')
        {
            int after = pos + 1;
            while (after < _source.Length && _source[after] is ' ' or '\t') after++;
            if (_source.AsSpan(after).StartsWith("%%") && !_source.AsSpan(after).StartsWith("%%{")) pos = after;
        }
        if (_source.AsSpan(pos).StartsWith("%%") && !_source.AsSpan(pos).StartsWith("%%{"))
            while (pos < _source.Length && _source[pos] is not ('\r' or '\n')) pos++;
        string prefix = LinePrefix(end.Start);
        if (!string.IsNullOrWhiteSpace(prefix)) prefix = "";
        string eol = NewLine;
        edits.Add(new(pos, 0, eol + string.Join(eol, replay.Select(line => prefix + line))));
    }

    private void InsertAtEnd(List<Change> edits, List<string> body)
    {
        string eol = NewLine;
        bool terminated = _source.EndsWith('\n') || _source.EndsWith('\r');
        edits.Add(new(_source.Length, 0, (terminated ? "" : eol) + string.Join(eol, body) + (terminated ? eol : "")));
    }

    [GeneratedRegex(@"^subgraph(?:\s|$)")]
    private static partial Regex GroupStart();
    [GeneratedRegex(FlowchartChain.Identifier)]
    private static partial Regex Ids();
    [GeneratedRegex(@"^(?<id>" + FlowchartChain.Identifier + @")@\s*\{.+\}$", RegexOptions.Singleline)]
    private static partial Regex Metadata();
    [GeneratedRegex(@"\A" + FlowchartChain.Identifier + @"\z")]
    private static partial Regex ValidId();
}
