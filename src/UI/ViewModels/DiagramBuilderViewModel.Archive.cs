using System.IO;
using Domain;

namespace UI.ViewModels;

// Each state and source text is stored once. Steps keep their two group selections because
// the same numeric index can denote different groups before and after a structural edit.
internal sealed record DiagramTimeline(string? OriginalSource, string[] Texts, DiagramFrame[] Frames,
    GroupStep[] Steps, int Cursor, int SelectedGroup);
internal sealed record GroupStep(int Before, int After);
internal sealed record CanvasPosition(double X, double Y);
internal sealed record DiagramFrame(int Text, int? FlowchartBase, int MembershipBase, DiagramKind Kind,
    FlowDirection Direction, DiagramNode[] Nodes, DiagramEdge[] Edges, FlowchartGroup[] NewGroups,
    KeyValuePair<string, int>[] Placements, int?[] EdgeOrigins, CanvasPosition[] Positions, int Placed, bool CanApply);

public sealed partial class DiagramBuilderViewModel
{
    internal DiagramTimeline? ExportTimeline()
    {
        if (_history.Count == 0) return null;
        var texts = new List<string>();
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        int Intern(string text)
        {
            if (indices.TryGetValue(text, out int index)) return index;
            indices.Add(text, texts.Count);
            texts.Add(text);
            return texts.Count - 1;
        }

        DiagramFrame Frame(DiagramState state)
        {
            var graph = state.Graph;
            var positions = graph.Nodes.Select(n => state.Positions[n.Id]).Select(p => new CanvasPosition(p.X, p.Y));
            return new(Intern(state.Source), state.Flowchart is null ? null : Intern(state.Flowchart.Source),
                Intern(state.Membership.Source), graph.Kind, graph.Direction, [.. graph.Nodes], [.. graph.Edges],
                state.NewGroups, state.Placements, state.EdgeOrigins, [.. positions], state.Placed, state.CanApply);
        }

        DiagramFrame[] frames = [Frame(_history[0].Before), .. _history.Select(e => Frame(e.After))];
        return new(_originalSource, [.. texts], frames, [.. _history.Select(e => new GroupStep(e.PreviousGroup, e.SelectedGroup))],
            _historyCursor, _selectedGroup);
    }

    // A resumed dialog gets independent graph and layout state. Cancel can therefore discard its
    // draft, including a fork of the redo stack, without touching the previously accepted timeline.
    internal static DiagramBuilderViewModel Resume(string source, bool dark, DiagramTimeline data)
    {
        if (data.Steps.Length is 0 or > HistoryLimit || data.Frames.Length != data.Steps.Length + 1 ||
            data.Cursor < 0 || data.Cursor > data.Steps.Length) throw new InvalidDataException();
        var current = data.Frames[data.Cursor];
        if (!current.CanApply || !DiagramEditSession.SameSource(source, data.Texts[current.Text])) throw new InvalidDataException();
        var flows = new Dictionary<int, FlowchartSource>();
        var maps = new Dictionary<int, FlowchartMembership>();
        DiagramState ReadFrame(DiagramFrame frame)
        {
            var graph = DiagramGraph.Create(frame.Kind, frame.Direction, frame.Nodes, frame.Edges);
            if (data.Texts[frame.Text] is null || !Enum.IsDefined(frame.Kind) || !Enum.IsDefined(frame.Direction) || frame.Placed < 0 ||
                frame.EdgeOrigins.Length != graph.Edges.Count || frame.Positions.Length != graph.Nodes.Count ||
                frame.Positions.Any(p => !double.IsFinite(p.X) || !double.IsFinite(p.Y))) throw new InvalidDataException();
            FlowchartSource? flow = null;
            if (frame.FlowchartBase is int f && !flows.TryGetValue(f, out flow))
                flows[f] = flow = FlowchartSource.Read(data.Texts[f]) ?? throw new InvalidDataException();
            if (!maps.TryGetValue(frame.MembershipBase, out var map))
                maps[frame.MembershipBase] = map = FlowchartMembership.Read(data.Texts[frame.MembershipBase]);
            int count = map.Map.Groups.Count;
            foreach (var g in frame.NewGroups)
            {
                if (g.Index != count || g.ParentIndex < FlowchartGroup.Root || g.ParentIndex >= count ||
                    string.IsNullOrWhiteSpace(g.Title) || string.IsNullOrEmpty(g.MermaidId)) throw new InvalidDataException();
                count++;
            }
            if (frame.Placements.Any(p => string.IsNullOrEmpty(p.Key) || p.Value < FlowchartGroup.Root || p.Value >= count) ||
                frame.Placements.Select(p => p.Key).Distinct(StringComparer.Ordinal).Count() != frame.Placements.Length ||
                frame.EdgeOrigins.Any(i => i < 0 || (flow is not null && i >= flow.Graph.Edges.Count)))
                throw new InvalidDataException();
            var positions = graph.Nodes.Select((n, i) => (n.Id, frame.Positions[i]))
                .ToDictionary(p => p.Id, p => (p.Item2.X, p.Item2.Y));
            return new(data.Texts[frame.Text], graph, flow, map, frame.NewGroups, frame.Placements,
                frame.EdgeOrigins, positions, frame.Placed, frame.CanApply);
        }

        var states = data.Frames.Select(ReadFrame).ToArray();
        static bool HasGroup(DiagramState s, int index) =>
            index >= FlowchartGroup.Root && index < s.Membership.Map.Groups.Count + s.NewGroups.Length;
        var vm = new DiagramBuilderViewModel(data.OriginalSource, dark);
        for (int i = 0; i < data.Steps.Length; i++)
        {
            var step = data.Steps[i];
            if (!HasGroup(states[i], step.Before) || !HasGroup(states[i + 1], step.After)) throw new InvalidDataException();
            vm._history.Add(new(states[i], step.Before, states[i + 1], step.After));
        }
        if (!HasGroup(states[data.Cursor], data.SelectedGroup)) throw new InvalidDataException();
        vm._openedSource = states[data.Cursor].Source;
        vm._historyCursor = data.Cursor;
        vm.RestoreState(states[data.Cursor], data.SelectedGroup, reopening: true);
        return vm;
    }
}
