using System.Collections.ObjectModel;
using Domain;
using UI.Core;

namespace UI.ViewModels;

/// <summary>A group row in the builder. Its children are group rows and their direct diagram nodes.</summary>
public sealed class DiagramGroupViewModel(int index, string title, string path) : ObservableObject
{
    private bool _isTarget;
    private bool _isDropTarget;
    private bool _isTreeSelected;
    private object? _treeFocusRequest;
    public int Index { get; } = index;
    public string Label { get; } = title;
    public string TreeAutomationId => "Group_" + Index;
    public string Path { get; } = path;
    public ObservableCollection<object> Children { get; } = [];
    public bool IsTarget
    {
        get => _isTarget;
        internal set { if (Set(ref _isTarget, value) && !value) TreeFocusRequest = null; }
    }
    public bool IsDropTarget { get => _isDropTarget; internal set => Set(ref _isDropTarget, value); }
    /// <summary>Synchronises the hierarchy's keyboard selection after a structural edit.</summary>
    public bool IsTreeSelected { get => _isTreeSelected; set => Set(ref _isTreeSelected, value); }
    /// <summary>Requests keyboard focus once the rebuilt hierarchy has created this row's container.</summary>
    public object? TreeFocusRequest { get => _treeFocusRequest; private set => Set(ref _treeFocusRequest, value); }
    internal void RequestTreeFocus() => TreeFocusRequest = new object();
}

public sealed partial class DiagramBuilderViewModel
{
    private FlowchartMembership _membership;
    private readonly List<FlowchartGroup> _newGroups = [];
    private readonly Dictionary<string, int> _placements = new(StringComparer.Ordinal);
    private readonly Dictionary<int, DiagramGroupViewModel> _groupRows = [];
    private int _selectedGroup = FlowchartGroup.Root;
    private string _newGroupTitle = "";
    private string _groupMessage = "";

    /// <summary>The visible root and its nested groups. The root is a valid add and drop target.</summary>
    public IReadOnlyList<DiagramGroupViewModel> GroupRoots { get; } =
        [new(FlowchartGroup.Root, "Верхний уровень", "Верхний уровень")];
    public bool ShowsGroups => CanEditGraph && Kind == DiagramKind.Flowchart;
    public bool CanEditGroups => ShowsGroups && _membership.Map.IsValid;
    public string TargetGroupPath => _groupRows[_selectedGroup].Path;
    public string GroupMessage { get => _groupMessage; private set => Set(ref _groupMessage, value); }
    public string NewGroupTitle
    {
        get => _newGroupTitle;
        set { if (Set(ref _newGroupTitle, value)) AddGroupCommand.RaiseCanExecuteChanged(); }
    }

    public RelayCommand AddGroupCommand { get; }
    public RelayCommand MoveSelectedToGroupCommand { get; }

    private void SeedGroups()
    {
        var root = GroupRoots[0];
        _groupRows.Add(root.Index, root);
        root.IsTarget = true;
        foreach (var group in _membership.Map.Groups.Concat(_newGroups)) AddGroupRow(group);
        foreach (var node in Nodes) _groupRows[GroupOf(node)].Children.Add(node);
        if (!_membership.Map.IsValid) GroupMessage = "Проверьте парность subgraph и end и уникальность идентификаторов групп.";
    }

    private DiagramGroupViewModel AddGroupRow(FlowchartGroup group)
    {
        var parent = _groupRows[group.ParentIndex];
        string title = group.Title;
        if (_membership.Map.Groups.Concat(_newGroups).Count(other => other.ParentIndex == group.ParentIndex && other.Title == title) > 1)
            title += " (" + (group.MermaidId ?? (group.Index + 1).ToString()) + ")";
        var row = new DiagramGroupViewModel(group.Index, title, parent.Path + " › " + title);
        _groupRows.Add(group.Index, row);
        parent.Children.Add(row);
        return row;
    }

    /// <summary>Selects the destination for adding a node, adding a subgroup or moving the selected node.</summary>
    public void SelectGroup(int index, bool selectGroupRow = true)
    {
        if (_refreshingGroups || !_groupRows.ContainsKey(index)) return;
        if (_selectedGroup != index || !selectGroupRow) IsRenamingGroup = false;
        _explicitGroup = selectGroupRow;
        if (_selectedGroup != index) _groupRows[_selectedGroup].IsTarget = false;
        _selectedGroup = index;
        _groupRows[index].IsTarget = true;
        if (selectGroupRow) _groupRows[index].IsTreeSelected = true;
        Raise(nameof(TargetGroupPath));
        RefreshGroupCommands();
        MoveSelectedToGroupCommand.RaiseCanExecuteChanged();
    }

    /// <summary>Returns the current direct group of a canvas node.</summary>
    public int GroupOf(DiagramNodeViewModel node) =>
        _placements.TryGetValue(node.Id.Value, out int target) ? target : _membership.GroupOf(node.Id.Value);

    private void Place(DiagramNodeViewModel node, int group)
    {
        if (group == _membership.GroupOf(node.Id.Value)) _placements.Remove(node.Id.Value);
        else _placements[node.Id.Value] = group;
    }

    /// <summary>Moves an existing node as one edit. A rejected or cancelled drop leaves its previous state intact.</summary>
    public bool MoveNodeToGroup(DiagramNodeViewModel node, int group)
    {
        if (!CanEditGroups || !_groupRows.ContainsKey(group) || !Nodes.Contains(node)) return false;
        int previous = GroupOf(node);
        if (previous != group)
        {
            Place(node, group);
            RaiseSource(recordHistory: false);
            if (!_canApply)
            {
                Place(node, previous);
                RaiseSource(recordHistory: false);
                GroupMessage = "Перенос отменён. Конструктор не смог сохранить все связи и оформление этого блока.";
                return false;
            }
            _groupRows[previous].Children.Remove(node);
            _groupRows[group].Children.Add(node);
        }
        GroupMessage = "";
        SelectNode(node);
        SelectGroup(group);
        if (previous != group) RecordEdit(BuildGraph(), previous);
        return true;
    }

    private static bool ValidGroupTitle(string title) => !string.IsNullOrWhiteSpace(title) && !title.Any(char.IsControl);
    private bool CanAddGroup() => CanEditGroups && ValidGroupTitle(NewGroupTitle);

    private void AddGroup()
    {
        if (!CanAddGroup()) return;
        int number = _newGroups.Count + 1;
        string id;
        do { id = "group" + number++; }
        while (_flowchart?.ContainsIdentifier(id) == true || Nodes.Any(n => n.Id.Value == id) || _newGroups.Any(g => g.MermaidId == id));
        var group = new FlowchartGroup(_membership.Map.Groups.Count + _newGroups.Count, _selectedGroup, NewGroupTitle.Trim(), id);
        _newGroups.Add(group);
        RaiseSource(recordHistory: false);
        if (!_canApply)
        {
            _newGroups.RemoveAt(_newGroups.Count - 1);
            RaiseSource(recordHistory: false);
            GroupMessage = "Не удалось создать группу в этой схеме.";
            return;
        }
        AddGroupRow(group);
        SelectGroup(group.Index);
        RecordEdit(BuildGraph(), group.ParentIndex);
        NewGroupTitle = "";
        GroupMessage = "";
    }
}
