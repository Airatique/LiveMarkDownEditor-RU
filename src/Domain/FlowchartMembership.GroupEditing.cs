namespace Domain;

public sealed partial class FlowchartMembership
{
    /// <summary>Changes only the title. References keep the group's former explicit or generated Mermaid ID.</summary>
    public bool TryRenameGroup(int group, string title, out string source)
    {
        source = _source;
        if (!IsGroup(group) || string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl)) return false;
        title = title.Trim();
        if (Map.Groups[group].Title == title) return true;
        if (TitleChange(group, Map.RuntimeId(group), title) is not { } change) return false;
        source = ApplyChanges([change]);
        return true;
    }

    /// <summary>Whether the two groups are valid drag endpoints and the drop would keep the hierarchy acyclic.</summary>
    public bool CanMoveGroup(int group, int target)
    {
        if (!IsGroup(group) || (target != FlowchartGroup.Root && !IsGroup(target))) return false;
        for (int i = target; i != FlowchartGroup.Root; i = Map.Groups[i].ParentIndex)
            if (i == group) return false;
        return true;
    }

    /// <summary>Moves a whole group. The selected index is the moved group in the resulting source.</summary>
    public bool TryMoveGroup(int group, int target, out string source, out int selected)
    {
        source = _source;
        selected = group;
        if (!CanMoveGroup(group, target)) return false;
        return Map.Groups[group].ParentIndex == target || TryEditHierarchy(group, target, false, out source, out selected);
    }

    /// <summary>Removes the wrapper and its own references, promoting its direct contents to its former parent.</summary>
    public bool TryRemoveGroup(int group, out string source, out int selected)
    {
        source = _source;
        selected = group;
        if (!IsGroup(group) || !FlowchartGroupReferences.TryRemove(_source, Map.RuntimeId(group), out var cleaned)) return false;
        var basis = cleaned == _source ? this : Read(cleaned);
        if (!basis.TryEditHierarchy(group, Map.Groups[group].ParentIndex, true, out var edited, out selected)) return false;
        source = edited;
        return true;
    }

    private bool IsGroup(int group) => Map.IsValid && group >= 0 && group < Map.Groups.Count;

    private Change? TitleChange(int index, string id, string title)
    {
        var header = Map.OpenOf(index);
        string quoted = "\"" + MermaidText.Encode(title, "#") + "\"";
        int bracket = header.Text.IndexOf('[');
        if (Map.Groups[index].MermaidId is not null && bracket >= 0)
            return new(header.Start + bracket + 1, header.Text.Length - bracket - 2, quoted);
        if (!ValidId().IsMatch(id)) return null;
        int pos = "subgraph".Length;
        while (pos < header.Text.Length && char.IsWhiteSpace(header.Text[pos])) pos++;
        return new(header.Start + pos, header.Text.Length - pos, (pos == "subgraph".Length ? " " : "") + id + " [" + quoted + "]");
    }

    private bool TryEditHierarchy(int group, int target, bool remove, out string source, out int selected)
    {
        source = _source;
        selected = group;
        var order = GroupOrder(group, target, remove);
        var newIndex = order.Select((old, i) => (old, i)).ToDictionary(pair => pair.old, pair => pair.i);
        FlowchartMembership? Build(FlowchartMembership basis) =>
            WithOriginalIds(remove ? basis.Unwrap(group) : basis.MoveBranch(group, target), order);

        bool MatchesOwners(FlowchartMembership edited)
        {
            foreach (string id in _owners.Keys.Concat(edited._owners.Keys).Distinct(StringComparer.Ordinal))
            {
                if (remove && id == Map.RuntimeId(group)) continue;
                int parent = GroupOf(id);
                if ((!remove && id == Map.RuntimeId(group)) || (remove && parent == group)) parent = target;
                int expected = parent == FlowchartGroup.Root ? parent : newIndex[parent];
                if (edited.GroupOf(id) != expected) return false;
            }
            return true;
        }

        var next = Build(this);
        if (next is null) return false;
        if (!MatchesOwners(next) || (!remove && !SameExecutionOrder(next)))
        {
            if (!TrySeparateDeclarations(out var separated)) return false;
            next = Build(Read(separated));
            if (next is null || !MatchesOwners(next) || !SameExecutionOrder(next)) return false;
        }
        int selection = remove ? target : group;
        selected = selection == FlowchartGroup.Root ? selection : newIndex[selection];
        source = next._source;
        return true;
    }

    // Implicit IDs depend on closing order. Make an affected ID explicit so links, clicks and
    // group styles still point at the same group after an insertion, move or removal.
    private FlowchartMembership? WithOriginalIds(string source, IReadOnlyList<int> order)
    {
        var candidate = Read(source);
        if (candidate.Map.Groups.Count != order.Count) return null;
        var pins = new List<Change>();
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i] >= Map.Groups.Count) continue;
            string originalId = Map.RuntimeId(order[i]);
            if (originalId == candidate.Map.RuntimeId(i)) continue;
            if (candidate.TitleChange(i, originalId, Map.Groups[order[i]].Title) is not { } pin) return null;
            pins.Add(pin);
        }
        if (pins.Count > 0) candidate = Read(candidate.ApplyChanges(pins));
        return candidate.Map.IsValid ? candidate : null;
    }

    // The branch is contiguous in opening order. New siblings go last, matching the tree's drop gesture.
    private List<int> GroupOrder(int group, int target, bool remove)
    {
        var ordered = Map.Groups.Select(g => g.Index).ToList();
        if (remove) { ordered.Remove(group); return ordered; }
        int end = Map.EndOf(group)!.End;
        var branch = ordered.Skip(group).TakeWhile(i => Map.OpenOf(i).Start < end).ToList();
        ordered.RemoveRange(group, branch.Count);
        int before = target == FlowchartGroup.Root ? int.MaxValue : Map.EndOf(target)!.Start;
        int at = ordered.FindIndex(i => Map.OpenOf(i).Start >= before);
        ordered.InsertRange(at < 0 ? ordered.Count : at, branch);
        return ordered;
    }

    private string Unwrap(int group)
    {
        var edits = new List<Change> { RemoveStatement(Map.OpenOf(group)), RemoveStatement(Map.EndOf(group)!) };
        foreach (var s in FlowchartStatements.Read(_source))
            if (Map.ScopeOf(s.Start) == group && MermaidDirection.TryReadStatement(s.Text, out _))
                edits.Add(RemoveStatement(s));
        return ApplyChanges(edits);
    }

    private string MoveBranch(int group, int target)
    {
        var open = Map.OpenOf(group);
        int start = StartOfLineOrStatement(open.Start), end = AfterGroup(Map.EndOf(group)!);
        int at = target == FlowchartGroup.Root ? AfterGroup(Map.EndOf(Map.CloseOrder[^1])!) :
            StartOfLineOrStatement(Map.EndOf(target)!.Start);
        var eol = NewLine;
        string body = _source[start..end].TrimEnd('\r', '\n');
        // Keep authored indentation, quoting and multiline labels intact. Line boundaries also
        // protect an inline closing comment and semicolon-separated target headers.
        bool needsStart = at > 0 && _source[at - 1] is not ('\r' or '\n');
        bool needsEnd = at < _source.Length || _source.EndsWith('\n') || _source.EndsWith('\r');
        return ApplyChanges([new(start, end - start, ""), new(at, 0, (needsStart ? eol : "") + body + (needsEnd ? eol : ""))]);
    }

    private int StartOfLineOrStatement(int position)
    {
        string prefix = LinePrefix(position);
        return string.IsNullOrWhiteSpace(prefix) ? position - prefix.Length : position;
    }

    private int AfterGroup(FlowchartStatement end)
    {
        int pos = end.End;
        while (pos < _source.Length && _source[pos] is ' ' or '\t') pos++;
        if (pos < _source.Length && _source[pos] == ';') pos++;
        while (pos < _source.Length && _source[pos] is ' ' or '\t') pos++;
        if (_source.AsSpan(pos).StartsWith("%%") && !_source.AsSpan(pos).StartsWith("%%{"))
            while (pos < _source.Length && _source[pos] is not ('\r' or '\n')) pos++;
        if (pos < _source.Length && _source[pos] == '\r') pos++;
        if (pos < _source.Length && _source[pos] == '\n') pos++;
        return pos;
    }
}
