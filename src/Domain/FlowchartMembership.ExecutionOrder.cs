namespace Domain;

public sealed partial class FlowchartMembership
{
    // Independent node declarations can cross freely. Edges have global ordinals, repeated
    // declarations of a vertex override one another, and group metadata acts on an existing group.
    private bool SameExecutionOrder(FlowchartMembership other)
    {
        var left = ExecutionOrder();
        var right = other.ExecutionOrder();
        return left.Count == right.Count && left.All(pair =>
            right.TryGetValue(pair.Key, out var statements) && pair.Value.SequenceEqual(statements, StringComparer.Ordinal));
    }

    private Dictionary<(string Kind, string Id), List<string>> ExecutionOrder()
    {
        var result = new Dictionary<(string, string), List<string>>();
        var groups = Map.Groups.ToDictionary(g => Map.RuntimeId(g.Index), g => Map.EndOf(g.Index)!.End, StringComparer.Ordinal);
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in _lines)
        {
            string text = line.Span.Text;
            if (line.Single && line.Members is [var bare] && text == bare) { declared.Add(bare); continue; }
            if (line.Directive || !line.Single) Record(("edge or rule", ""), text);
            if (line.Members is { } ids)
                foreach (string id in ids.Distinct(StringComparer.Ordinal)) Record(("vertex", id), text);
            // Only directive targets have timing dependencies; a URL or label containing a group ID is data.
            foreach (var id in RuleTargets(line))
            {
                Record(("vertex", id), text);
                if (groups.TryGetValue(id, out int end))
                    Record(("group", id), (end <= line.Span.Start ? "after " : "before ") + text);
                else if (line.Directive)
                    Record(("rule on declared vertex", id), declared.Contains(id) ? "yes" : "no");
                if (text.StartsWith("style ", StringComparison.Ordinal)) declared.Add(id);
            }
            if (line.Members is { } members) declared.UnionWith(members);
        }
        return result;

        void Record((string, string) key, string statement)
        {
            if (!result.TryGetValue(key, out var list)) result[key] = list = [];
            list.Add(statement);
        }
    }

    private static IEnumerable<string> RuleTargets(Line line)
    {
        string text = line.Span.Text;
        if (Metadata().Match(text) is { Success: true } match)
        {
            yield return match.Groups["id"].Value;
            yield break;
        }
        if (!line.Directive) yield break;
        int pos = 0;
        while (pos < text.Length && !char.IsWhiteSpace(text[pos])) pos++;
        if (text[..pos] is not ("style" or "class" or "click")) yield break;
        do
        {
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
            int start = pos;
            while (pos < text.Length && !char.IsWhiteSpace(text[pos]) && text[pos] != ',') pos++;
            if (start == pos) yield break;
            yield return text[start..pos];
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
        } while (pos < text.Length && text[pos++] == ',');
    }

    // A physical move can change which group first claims a shared endpoint, or which edge a
    // linkStyle index describes. In that case keep memberships in the hierarchy and replay the
    // declarations once at root in their original order. Unknown scoped syntax cannot be split safely.
    private bool TrySeparateDeclarations(out string source)
    {
        source = _source;
        var lastEnd = Map.EndOf(Map.CloseOrder[^1])!;
        var groupIds = Map.Groups.Select(g => Map.RuntimeId(g.Index)).ToHashSet(StringComparer.Ordinal);
        var anchored = new HashSet<string>(StringComparer.Ordinal);
        var edits = new List<Change>();
        var replay = new List<string>();
        foreach (var line in _lines.TakeWhile(l => l.Span.Start < lastEnd.Start))
        {
            if (!line.Directive && line.Members is null && line.Scope != FlowchartGroup.Root) return false;
            replay.Add(line.Span.Text);
            var members = line.Scope == FlowchartGroup.Root || line.Members is null ? [] :
                line.Members.Where(id => !groupIds.Contains(id) && GroupOf(id) == line.Scope && anchored.Add(id));
            string anchors = string.Join("; ", members);
            edits.Add(anchors.Length == 0 ? RemoveStatement(line.Span) : new(line.Span.Start, line.Span.Text.Length, anchors));
        }
        if (replay.Count != 0) InsertAfterGroup(edits, lastEnd, replay);
        source = ApplyChanges(edits);
        return true;
    }
}
