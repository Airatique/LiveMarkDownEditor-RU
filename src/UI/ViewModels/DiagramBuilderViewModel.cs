using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using Domain;
using UI.Core;

namespace UI.ViewModels;

/// <summary>
/// The Diagram Builder's state and behaviour: the Diagram Kind it is authoring, the Diagram Nodes and
/// Diagram Edges on the canvas, the Flow Direction, and the commands that add, connect, reshape, and
/// delete them. It edits a Diagram Graph and exposes its updated Mermaid source
/// (<see cref="MermaidSource"/>), but touches no Markdown Document — it only yields a
/// <see cref="Result"/> when the user Inserts, and <see langword="null"/> when they Cancel (INV-053).
/// The heart of the builder lives here, kept free of WPF so it is unit-testable (the
/// <see cref="LinkPromptViewModel"/> pattern).
/// </summary>
public sealed partial class DiagramBuilderViewModel : ObservableObject
{
    private const double Margin = 40;
    private const double Gap = 44;

    private readonly RelayCommand _deleteSelectedCommand;
    private readonly RelayCommand _insertCommand;
    private readonly string? _originalSource;
    private string? _openedSource;
    private readonly string _initialGraphSource;
    private FlowchartSource? _flowchart;
    private readonly FlowchartSource? _originalFlowchart;
    private readonly Dictionary<DiagramEdgeViewModel, int> _edgeOrigins = [];
    private readonly bool _hasHandAuthoredSource;
    private string _currentSource;
    private bool _canApply = true;
    private bool _coercing;
    private bool _allowConversion;
    private DiagramKind _kind;
    private FlowDirection _direction;
    private bool? _dialogResult;
    private int _placed;

    /// <summary>Creates the Diagram Builder, seeded from an existing Mermaid Diagram or empty.</summary>
    /// <param name="existingSource">The Mermaid source to edit graphically, or null to start empty (INV-053).</param>
    /// <param name="isDark">Whether the app is in dark theme, so the live Diagram Preview matches it.</param>
    public DiagramBuilderViewModel(string? existingSource, bool isDark = false)
    {
        IsDark = isDark;
        _originalSource = string.IsNullOrWhiteSpace(existingSource) ? null : existingSource;
        _openedSource = _originalSource;
        bool parsed = DiagramGraph.TryParse(existingSource, out var graph, out _flowchart);
        _originalFlowchart = _flowchart;
        _membership = FlowchartMembership.Read(_flowchart is null ? "flowchart TB" : existingSource!);
        CanEditGraph = _originalSource is null || parsed;
        _initialGraphSource = graph.ToMermaidSource();
        _currentSource = _originalSource ?? _initialGraphSource;
        _hasHandAuthoredSource = parsed && _originalSource is not null &&
            !string.Equals(_originalSource.ReplaceLineEndings("\n").Trim(), _initialGraphSource, StringComparison.Ordinal);
        _insertCommand = new RelayCommand(() =>
        {
            if (CanInsert())
            {
                DialogResult = true;
            }
        }, CanInsert);
        CancelCommand = new RelayCommand(() => DialogResult = false);
        AddNodeCommand = new RelayCommand(AddNode);
        _deleteSelectedCommand = new RelayCommand(DeleteSelected, () => HasSelection);
        AddGroupCommand = new RelayCommand(AddGroup, CanAddGroup);
        BeginGroupRenameCommand = new RelayCommand(BeginGroupRename, CanChangeSelectedGroup);
        ApplyGroupRenameCommand = new RelayCommand(ApplyGroupRename, () => IsRenamingGroup && ValidGroupTitle(EditedGroupTitle));
        CancelGroupRenameCommand = new RelayCommand(() => IsRenamingGroup = false);
        RemoveGroupCommand = new RelayCommand(() => { if (CanChangeSelectedGroup()) RemoveGroup(_selectedGroup); }, CanChangeSelectedGroup);
        UndoCommand = new RelayCommand(() => StepHistory(redo: false), () => CanEditGraph && _historyCursor > 0);
        RedoCommand = new RelayCommand(() => StepHistory(redo: true), () => CanEditGraph && _historyCursor < _history.Count);
        MoveSelectedToGroupCommand = new RelayCommand(
            () => { if (SelectedNode is { } node) MoveNodeToGroup(node, _selectedGroup); },
            () => CanEditGroups && SelectedNode is { } node && GroupOf(node) != _selectedGroup);

        _kind = graph.Kind;
        _direction = graph.Direction;
        Seed(graph);
        SeedGroups();
        _historyState = CaptureDiagram(graph);
    }

    /// <summary>Whether the app is in dark theme, so the live Diagram Preview follows the editor palette.</summary>
    public bool IsDark { get; }

    /// <summary>The Diagram Nodes on the canvas, in order.</summary>
    public ObservableCollection<DiagramNodeViewModel> Nodes { get; } = [];

    /// <summary>The Diagram Edges on the canvas, in order.</summary>
    public ObservableCollection<DiagramEdgeViewModel> Edges { get; } = [];

    /// <summary>The Diagram Kinds the kind picker offers — every node/arrow diagram the builder authors.</summary>
    public IReadOnlyList<DiagramKind> Kinds { get; } = Enum.GetValues<DiagramKind>();

    /// <summary>The Flow Directions the direction picker offers.</summary>
    public IReadOnlyList<FlowDirection> Directions { get; } = Enum.GetValues<FlowDirection>();

    /// <summary>The Node Shapes the shape picker offers — the current Diagram Kind's Shape Set (INV-070).</summary>
    public IReadOnlyList<NodeShape> NodeShapes => Kind.ShapeSet();

    /// <summary>The Edge Kinds the edge kind picker offers — the current Diagram Kind's Edge Set (INV-070).</summary>
    public IReadOnlyList<EdgeKind> EdgeKinds => Kind.EdgeSet();

    /// <summary>
    /// Which node/arrow diagram is being authored. Changing it keeps every Diagram Node and Diagram
    /// Edge, coercing any Node Shape or Edge Kind the new kind does not allow to that kind's default,
    /// and re-emits the source in the new kind's syntax (INV-070). It writes no Markdown Document
    /// (INV-053).
    /// </summary>
    public DiagramKind Kind
    {
        get => _kind;
        set
        {
            if (!Set(ref _kind, value))
            {
                return;
            }

            _coercing = true;
            try { CoerceToKind(); }
            finally { _coercing = false; }
            AllowConversion = false;
            IsRenamingGroup = false;
            NotifyKindChanged();
            RaiseSource();
        }
    }

    /// <summary>
    /// Whether the current Diagram Kind's Mermaid carries a Flow Direction at all — enables the
    /// direction picker. An Entity Relationship Diagram's does not; Mermaid lays it out itself
    /// (INV-051). The chosen <see cref="Direction"/> is kept regardless, so it returns when the kind
    /// changes back.
    /// </summary>
    public bool HasFlowDirection => Kind.CarriesFlowDirection();

    private void NotifyKindChanged()
    {
        Raise(nameof(NodeShapes));
        Raise(nameof(EdgeKinds));
        Raise(nameof(HasFlowDirection));
        Raise(nameof(ShowsGroups));
        Raise(nameof(CanEditGroups));
        RefreshGroupCommands();
        AddGroupCommand.RaiseCanExecuteChanged();
        MoveSelectedToGroupCommand.RaiseCanExecuteChanged();
        Raise(nameof(SelectedNodeShape));
        Raise(nameof(SelectedEdgeKind));
    }

    /// <summary>The direction the diagram flows. Changing it re-emits the source.</summary>
    public FlowDirection Direction
    {
        get => _direction;
        set
        {
            if (Set(ref _direction, value))
            {
                RaiseSource();
            }
        }
    }

    /// <summary>
    /// The Mermaid source of the current Diagram Graph, retaining authored Flowchart text (INV-101), bound to the live Diagram Preview
    /// and returned on Insert. Recomputed on every structural or attribute change (INV-051).
    /// </summary>
    public string MermaidSource => _currentSource;

    /// <summary>Whether the current diagram kind has a visual editor.</summary>
    public bool CanEditGraph { get; }

    /// <summary>Whether to direct the user to the source panel for an unsupported diagram.</summary>
    public bool IsSourceOnly => !CanEditGraph;

    /// <summary>Whether changing the graph could replace text that was not generated by this editor.</summary>
    public bool NeedsConversionConsent => (_hasHandAuthoredSource && (_originalFlowchart is null || Kind != DiagramKind.Flowchart)) ||
        ((_newGroups.Count > 0 || _membership.Map.Groups.Count > 0) && Kind != DiagramKind.Flowchart);

    /// <summary>Whether this particular edit affects Mermaid syntax the builder cannot safely rewrite.</summary>
    public bool HasSourceConflict => !_canApply;

    /// <summary>Allows conversion of a hand-authored diagram after the user has read the warning.</summary>
    public bool AllowConversion
    {
        get => _allowConversion;
        set
        {
            if (Set(ref _allowConversion, value))
            {
                _insertCommand.RaiseCanExecuteChanged();
            }
        }
    }

    private bool CanInsert() => CanEditGraph && _canApply &&
        (!NeedsConversionConsent || AllowConversion || MermaidSource == _openedSource);

    /// <summary>
    /// The Mermaid source the user chose to write, or <see langword="null"/> when the builder was
    /// cancelled or is still open. It is non-null only once Insert has been chosen (INV-053).
    /// </summary>
    public string? Result => DialogResult is true ? MermaidSource : null;

    /// <summary>
    /// The builder's outcome: <see langword="true"/> once Inserted, <see langword="false"/> once
    /// Cancelled, and <see langword="null"/> while still open. The window closes itself when this is set.
    /// </summary>
    public bool? DialogResult
    {
        get => _dialogResult;
        private set => Set(ref _dialogResult, value);
    }

    /// <summary>Writes the current Diagram Graph back as the Mermaid Diagram's source (INV-053).</summary>
    public ICommand InsertCommand => _insertCommand;

    /// <summary>Dismisses the builder, making no edit (INV-053).</summary>
    public ICommand CancelCommand { get; }

    /// <summary>Adds a new Diagram Node to the canvas and selects it.</summary>
    public ICommand AddNodeCommand { get; }

    /// <summary>Removes the selected Diagram Node (with its incident edges) or the selected Diagram Edge.</summary>
    public ICommand DeleteSelectedCommand => _deleteSelectedCommand;

    /// <summary>Moves a node to a new canvas position. View-only — it never changes the source (INV-051).</summary>
    /// <param name="node">The node to move.</param>
    /// <param name="x">The node box's new left edge.</param>
    /// <param name="y">The node box's new top edge.</param>
    public void MoveNode(DiagramNodeViewModel node, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.X = x;
        node.Y = y;
        if (_historyState.Positions.ContainsKey(node.Id)) _historyState.Positions[node.Id] = (x, y);
    }

    /// <summary>
    /// Connects two nodes with a new Diagram Edge of the current Diagram Kind's default Edge Kind, and
    /// re-emits the source (INV-070).
    /// </summary>
    /// <param name="from">The node the edge runs from.</param>
    /// <param name="to">The node the edge runs to.</param>
    /// <returns>The new edge presenter.</returns>
    public DiagramEdgeViewModel Connect(DiagramNodeViewModel from, DiagramNodeViewModel to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);

        var edge = new DiagramEdgeViewModel(from, to, label: null, Kind.DefaultEdgeKind());
        edge.PropertyChanged += OnEdgeChanged;
        Edges.Add(edge);
        RaiseSource();
        return edge;
    }

    private void AddNode()
    {
        var (x, y) = NextSpot();
        var node = new DiagramNodeViewModel(NextId(), NewNodeLabel(), Kind.DefaultShape(), x, y);
        node.PropertyChanged += OnNodeChanged;
        Nodes.Add(node);
        int group = CanEditGroups ? _selectedGroup : FlowchartGroup.Root;
        Place(node, group);
        _groupRows[group].Children.Add(node);
        SelectNode(node);
        RaiseSource();
    }

    // What the current Diagram Kind calls a node, so a new one reads as what it is on the canvas.
    private string NewNodeLabel() => Kind switch
    {
        DiagramKind.StateDiagram => "Состояние",
        DiagramKind.ClassDiagram => "Класс",
        DiagramKind.EntityRelationshipDiagram => "Сущность",
        _ => "Блок",
    };

    // Fits every node and edge to the new Diagram Kind's Shape Set and Edge Set, so the graph stays
    // valid across the change (INV-052/INV-070). Each setter raises, which re-emits the source.
    private void CoerceToKind()
    {
        foreach (var node in Nodes)
        {
            node.Shape = Kind.Coerce(node.Shape);
        }

        foreach (var edge in Edges)
        {
            edge.Kind = Kind.Coerce(edge.Kind);
        }
    }

    private void DeleteSelected()
    {
        if (SelectedNode is { } node)
        {
            foreach (var edge in Edges.Where(e => e.From == node || e.To == node).ToList())
            {
                RemoveEdge(edge);
            }

            node.PropertyChanged -= OnNodeChanged;
            _groupRows[GroupOf(node)].Children.Remove(node);
            _placements.Remove(node.Id.Value);
            Nodes.Remove(node);
            SelectedNode = null;
            RaiseSource();
        }
        else if (SelectedEdge is { } selected)
        {
            RemoveEdge(selected);
            SelectedEdge = null;
            RaiseSource();
        }
    }

    private void RemoveEdge(DiagramEdgeViewModel edge)
    {
        edge.Detach();
        edge.PropertyChanged -= OnEdgeChanged;
        Edges.Remove(edge);
        _edgeOrigins.Remove(edge);
    }

    private void Seed(DiagramGraph graph)
    {
        var byId = new Dictionary<NodeId, DiagramNodeViewModel>();
        for (var i = 0; i < graph.Nodes.Count; i++)
        {
            var node = graph.Nodes[i];
            var (x, y) = LayOut(i, graph.Nodes.Count);
            var presenter = new DiagramNodeViewModel(node.Id, node.Label, node.Shape, x, y);
            presenter.PropertyChanged += OnNodeChanged;
            Nodes.Add(presenter);
            byId[node.Id] = presenter;
        }

        SeedEdges(graph, byId);
        _placed = graph.Nodes.Count;
    }

    private void SeedEdges(DiagramGraph graph, Dictionary<NodeId, DiagramNodeViewModel> byId)
    {
        foreach (var edge in graph.Edges)
        {
            var presenter = new DiagramEdgeViewModel(byId[edge.FromId], byId[edge.ToId], edge.Label, edge.Kind);
            presenter.PropertyChanged += OnEdgeChanged;
            _edgeOrigins.Add(presenter, Edges.Count);
            Edges.Add(presenter);
        }

    }

    // Builds the domain Diagram Graph from the current presenters — the one place structure becomes a
    // DiagramGraph, validated by Create (INV-052) and emitted canonically (INV-051).
    private DiagramGraph BuildGraph() => DiagramGraph.Create(
        Kind, Direction, Nodes.Select(node => node.ToDomain()), Edges.Select(edge => edge.ToDomain()));

    private void OnNodeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(DiagramNodeViewModel.Label) or nameof(DiagramNodeViewModel.Shape)))
        {
            return; // a move (X/Y) is view-only and never re-emits (INV-051)
        }

        RaiseSource();
        if (ReferenceEquals(sender, SelectedNode) && e.PropertyName == nameof(DiagramNodeViewModel.Shape))
        {
            Raise(nameof(SelectedNodeShape));
        }
    }

    private void OnEdgeChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(DiagramEdgeViewModel.Label) or nameof(DiagramEdgeViewModel.Kind)))
        {
            return;
        }

        RaiseSource();
        if (!ReferenceEquals(sender, SelectedEdge))
        {
            return;
        }

        Raise(e.PropertyName == nameof(DiagramEdgeViewModel.Kind) ? nameof(SelectedEdgeKind) : nameof(SelectedEdgeLabel));
    }

    private void RaiseSource(bool recordHistory = true)
    {
        if (_coercing) return;
        var graph = BuildGraph();
        _canApply = true;
        if (_flowchart is not null && Kind == DiagramKind.Flowchart)
        {
            var origins = Edges.Select(e => _edgeOrigins.TryGetValue(e, out int index) ? (int?)index : null).ToArray();
            _canApply = _flowchart.TryApply(graph, origins, out _currentSource);
        }
        else
        {
            string generated = graph.ToMermaidSource();
            _currentSource = _originalSource is not null && generated == _initialGraphSource ? _originalSource : generated;
        }
        if (_canApply && Kind == DiagramKind.Flowchart && (_newGroups.Count > 0 || _placements.Count > 0))
        {
            var membership = FlowchartMembership.Read(_currentSource);
            _canApply = membership.TryApply(_newGroups, _placements, out _currentSource);
        }
        if (recordHistory) RecordEdit(graph);
        NotifySourceChanged();
    }

    private void NotifySourceChanged()
    {
        Raise(nameof(MermaidSource));
        Raise(nameof(HasSourceConflict));
        Raise(nameof(NeedsConversionConsent));
        RefreshGroupCommands();
        _insertCommand.RaiseCanExecuteChanged();
    }

    private NodeId NextId()
    {
        var used = new HashSet<string>(Nodes.Select(node => node.Id.Value), StringComparer.Ordinal);
        for (var i = 1; ; i++)
        {
            var candidate = $"n{i}";
            if (!used.Contains(candidate) && _flowchart?.ContainsIdentifier(candidate) != true && _originalFlowchart?.ContainsIdentifier(candidate) != true)
            {
                return new NodeId(candidate);
            }
        }
    }

    private (double X, double Y) NextSpot()
    {
        var spot = LayOut(_placed, Math.Max(_placed + 1, 4));
        _placed++;
        return spot;
    }

    // A simple grid placement so seeded or added nodes do not stack; the user drags them into shape.
    private static (double X, double Y) LayOut(int i, int total)
    {
        var columns = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(total)));
        var column = i % columns;
        var row = i / columns;
        return (Margin + (column * (DiagramNodeViewModel.Width + Gap)),
            Margin + (row * (DiagramNodeViewModel.Height + Gap)));
    }
}
