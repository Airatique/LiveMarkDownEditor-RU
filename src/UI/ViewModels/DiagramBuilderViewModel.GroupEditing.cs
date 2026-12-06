using Domain;
using UI.Core;

namespace UI.ViewModels;

public sealed partial class DiagramBuilderViewModel
{
    private bool _explicitGroup, _refreshingGroups, _isRenamingGroup;
    private string _editedGroupTitle = "";

    /// <summary>Starts editing the selected group's displayed title.</summary>
    public RelayCommand BeginGroupRenameCommand { get; }
    /// <summary>Commits the edited group title to the builder's preview.</summary>
    public RelayCommand ApplyGroupRenameCommand { get; }
    /// <summary>Discards the text in the rename field.</summary>
    public RelayCommand CancelGroupRenameCommand { get; }
    /// <summary>Unwraps the selected group, keeping its child groups and nodes.</summary>
    public RelayCommand RemoveGroupCommand { get; }

    /// <summary>Whether the group title field is open.</summary>
    public bool IsRenamingGroup
    {
        get => _isRenamingGroup;
        private set { if (Set(ref _isRenamingGroup, value)) ApplyGroupRenameCommand.RaiseCanExecuteChanged(); }
    }

    /// <summary>The draft title. The diagram changes only when the user applies it.</summary>
    public string EditedGroupTitle
    {
        get => _editedGroupTitle;
        set { if (Set(ref _editedGroupTitle, value)) ApplyGroupRenameCommand.RaiseCanExecuteChanged(); }
    }

    private bool CanChangeSelectedGroup() => CanEditGroups && _canApply && _explicitGroup && _selectedGroup != FlowchartGroup.Root;

    private void RefreshGroupCommands()
    {
        BeginGroupRenameCommand.RaiseCanExecuteChanged();
        RemoveGroupCommand.RaiseCanExecuteChanged();
    }

    private void BeginGroupRename()
    {
        if (!CanChangeSelectedGroup()) return;
        EditedGroupTitle = _membership.Map.Groups.Concat(_newGroups).Single(g => g.Index == _selectedGroup).Title;
        IsRenamingGroup = true;
    }

    private void ApplyGroupRename()
    {
        if (IsRenamingGroup && RenameGroup(_selectedGroup, EditedGroupTitle)) IsRenamingGroup = false;
    }

    // New groups are appended to their parent in source preorder, which can differ from creation order.
    private int SourceIndex(int row)
    {
        if (row == FlowchartGroup.Root || _newGroups.Count == 0) return row;
        return GroupsInOrder(GroupRoots[0]).Select((g, i) => (g.Index, i)).First(p => p.Index == row).i;

        static IEnumerable<DiagramGroupViewModel> GroupsInOrder(DiagramGroupViewModel parent)
        {
            foreach (var child in parent.Children.OfType<DiagramGroupViewModel>())
            {
                yield return child;
                foreach (var nested in GroupsInOrder(child)) yield return nested;
            }
        }
    }

    /// <summary>Changes the displayed title of an existing or newly created group.</summary>
    public bool RenameGroup(int row, string title)
    {
        if (!CanEditGroups || !_canApply || !_groupRows.ContainsKey(row)) return false;
        int index = SourceIndex(row);
        return FlowchartMembership.Read(_currentSource).TryRenameGroup(index, title, out var edited)
            ? AcceptGroupEdit(edited, index, row) : GroupFailure("Не удалось переименовать группу. Проверьте название и её идентификатор.");
    }

    /// <summary>Deletes a group wrapper from the current source, promoting its contents one level.</summary>
    public bool RemoveGroup(int row)
    {
        if (!CanEditGroups || !_canApply || row == FlowchartGroup.Root || !_groupRows.ContainsKey(row)) return false;
        return FlowchartMembership.Read(_currentSource).TryRemoveGroup(SourceIndex(row), out var edited, out int selected)
            ? AcceptGroupEdit(edited, selected, row) : GroupFailure("Удаление отменено. Не удалось сохранить ссылки и стили остальных элементов.");
    }

    /// <summary>Whether a group can be dropped on the target without creating a cycle.</summary>
    public bool CanMoveGroup(int row, int target)
    {
        if (!CanEditGroups || !_canApply || row == FlowchartGroup.Root || !_groupRows.ContainsKey(row) || !_groupRows.ContainsKey(target))
            return false;
        for (int i = target; i != FlowchartGroup.Root;)
        {
            if (i == row) return false;
            i = i < _membership.Map.Groups.Count ? _membership.Map.Groups[i].ParentIndex : _newGroups[i - _membership.Map.Groups.Count].ParentIndex;
        }
        return true;
    }

    internal bool IsCurrentGroup(DiagramGroupViewModel row) => _groupRows.GetValueOrDefault(row.Index) == row;

    /// <summary>Moves the group and all its descendants into a new parent or to the diagram root.</summary>
    public bool MoveGroup(int row, int target)
    {
        if (!CanMoveGroup(row, target)) return false;
        return FlowchartMembership.Read(_currentSource).TryMoveGroup(SourceIndex(row), SourceIndex(target), out var edited, out int selected)
            ? AcceptGroupEdit(edited, selected, row) : GroupFailure("Перенос группы отменён. Не удалось сохранить порядок связей и оформление схемы.");
    }

    private bool GroupFailure(string message)
    {
        GroupMessage = message;
        return false;
    }

    private bool AcceptGroupEdit(string edited, int selected, int previousGroup)
    {
        if (edited == _currentSource) { GroupMessage = ""; return true; }
        var parsed = FlowchartSource.Read(edited);
        if (parsed is null) return GroupFailure("Не удалось прочитать изменённую блок-схему.");
        _refreshingGroups = _coercing = true;
        try
        {
            _flowchart = parsed;
            _membership = FlowchartMembership.Read(edited);
            _placements.Clear();
            _newGroups.Clear();
            RefreshCanvas(parsed.Graph);
            RebuildGroupTree();
            _currentSource = edited;
        }
        finally { _refreshingGroups = _coercing = false; }
        IsRenamingGroup = false;
        SelectGroup(selected);
        _groupRows[selected].RequestTreeFocus();
        GroupMessage = "";
        RecordEdit(BuildGraph(), previousGroup);
        NotifySourceChanged();
        return true;
    }

    private void RebuildGroupTree()
    {
        _selectedGroup = FlowchartGroup.Root;
        GroupRoots[0].Children.Clear();
        _groupRows.Clear();
        SeedGroups();
    }

    // Preserve positions and the node presenters used by drag/selection. Removing group endpoints
    // can expose a formerly opaque edge chain, so refresh its new editable nodes and global origins.
    private void RefreshCanvas(DiagramGraph graph, DiagramState? history = null)
    {
        var ids = graph.Nodes.Select(n => n.Id).ToHashSet();
        foreach (var old in Nodes.Where(n => !ids.Contains(n.Id)).ToList())
        {
            if (SelectedNode == old) SelectedNode = null;
            old.PropertyChanged -= OnNodeChanged;
            Nodes.Remove(old);
        }
        var byId = Nodes.ToDictionary(n => n.Id);
        foreach (var n in graph.Nodes)
        {
            if (byId.TryGetValue(n.Id, out var known)) { known.Label = n.Label; known.Shape = n.Shape; continue; }
            var (x, y) = history is not null ? history.Positions[n.Id] : NextSpot();
            var node = new DiagramNodeViewModel(n.Id, n.Label, n.Shape, x, y);
            node.PropertyChanged += OnNodeChanged;
            Nodes.Add(node);
            byId.Add(n.Id, node);
        }
        if (history is not null)
        {
            for (int i = 0; i < graph.Nodes.Count; i++)
            {
                var node = byId[graph.Nodes[i].Id];
                if (Nodes[i] != node) Nodes.Move(Nodes.IndexOf(node), i);
                // A surviving node keeps any view-only drag made between undo and redo.
                history.Positions[node.Id] = (node.X, node.Y);
            }
        }

        if (!Edges.Select(e => e.ToDomain()).SequenceEqual(graph.Edges))
        {
            SelectedEdge = null;
            foreach (var old in Edges.ToArray()) RemoveEdge(old);
            SeedEdges(graph, byId);
        }
        _edgeOrigins.Clear();
        for (int i = 0; i < Edges.Count; i++)
        {
            int? origin = history is null ? i : history.EdgeOrigins[i];
            if (origin.HasValue) _edgeOrigins.Add(Edges[i], origin.Value);
        }
    }
}
