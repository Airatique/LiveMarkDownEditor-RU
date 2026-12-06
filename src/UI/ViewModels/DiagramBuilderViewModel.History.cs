using Domain;
using UI.Core;

namespace UI.ViewModels;

public sealed partial class DiagramBuilderViewModel
{
    // Keep the text verbatim, including syntax not represented on the canvas. A draft can also
    // contain new groups and edges relative to an earlier source map. Keeping that map and its
    // indices lets the next edit patch the right Mermaid declarations after undo or redo.
    private sealed record DiagramState(string Source, DiagramGraph Graph, FlowchartSource? Flowchart,
        FlowchartMembership Membership, FlowchartGroup[] NewGroups, KeyValuePair<string, int>[] Placements,
        int?[] EdgeOrigins, Dictionary<NodeId, (double X, double Y)> Positions, int Placed, bool CanApply);

    private sealed record HistoryEntry(DiagramState Before, int PreviousGroup, DiagramState After, int SelectedGroup);
    private const int HistoryLimit = 100;
    private readonly List<HistoryEntry> _history = [];
    private int _historyCursor;
    private DiagramState _historyState;

    /// <summary>Restores the preceding edit in this builder session.</summary>
    public RelayCommand UndoCommand { get; }
    /// <summary>Reapplies the last undone edit in this builder session.</summary>
    public RelayCommand RedoCommand { get; }

    private DiagramState CaptureDiagram(DiagramGraph graph) => new(_currentSource, graph, _flowchart, _membership,
        [.. _newGroups], [.. _placements], Edges.Select(e => _edgeOrigins.TryGetValue(e, out int i) ? (int?)i : null).ToArray(),
        Nodes.ToDictionary(n => n.Id, n => (n.X, n.Y)), _placed, _canApply);

    private void RecordEdit(DiagramGraph graph, int? previousGroup = null)
    {
        var before = _historyState;
        if (before.Source == _currentSource && before.CanApply == _canApply &&
            before.Graph.Kind == graph.Kind && before.Graph.Direction == graph.Direction &&
            before.Graph.Nodes.SequenceEqual(graph.Nodes) && before.Graph.Edges.SequenceEqual(graph.Edges)) return;

        var after = CaptureDiagram(graph);
        if (_historyCursor < _history.Count) _history.RemoveRange(_historyCursor, _history.Count - _historyCursor);
        if (_history.Count == HistoryLimit) _history.RemoveAt(0);
        _history.Add(new(before, previousGroup ?? _selectedGroup, after, _selectedGroup));
        _historyCursor = _history.Count;
        _historyState = after;
        NotifyHistoryChanged();
    }

    private void StepHistory(bool redo)
    {
        if (!(redo ? RedoCommand : UndoCommand).CanExecute(null)) return;
        var entry = redo ? _history[_historyCursor] : _history[_historyCursor - 1];
        var state = redo ? entry.After : entry.Before;
        int selected = redo ? entry.SelectedGroup : entry.PreviousGroup;
        _historyCursor += redo ? 1 : -1;
        RestoreState(state, selected);
    }

    private void RestoreState(DiagramState state, int selected, bool reopening = false)
    {
        _refreshingGroups = _coercing = true;
        try
        {
            bool kindChanged = _kind != state.Graph.Kind;
            _kind = state.Graph.Kind;
            _direction = state.Graph.Direction;
            _flowchart = state.Flowchart;
            _membership = state.Membership;
            _newGroups.Clear();
            _newGroups.AddRange(state.NewGroups);
            _placements.Clear();
            foreach (var (node, group) in state.Placements) _placements.Add(node, group);
            if (reopening)
            {
                foreach (var node in Nodes)
                {
                    if (state.Positions.TryGetValue(node.Id, out var saved)) (node.X, node.Y) = saved;
                }
            }
            RefreshCanvas(state.Graph, state);
            _placed = state.Placed;
            _currentSource = state.Source;
            _canApply = state.CanApply;
            GroupMessage = "";
            RebuildGroupTree();
            if (kindChanged)
            {
                AllowConversion = false;
                Raise(nameof(Kind));
                NotifyKindChanged();
            }
            Raise(nameof(Direction));
        }
        finally { _refreshingGroups = _coercing = false; }

        _historyState = state;
        IsRenamingGroup = false;
        SelectGroup(selected);
        if (ShowsGroups) _groupRows[selected].RequestTreeFocus();
        NotifySourceChanged();
        NotifyHistoryChanged();
    }

    private void NotifyHistoryChanged()
    {
        UndoCommand.RaiseCanExecuteChanged();
        RedoCommand.RaiseCanExecuteChanged();
    }
}
