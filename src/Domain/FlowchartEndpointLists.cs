using System.Collections;
using System.Text;

namespace Domain;

// Each adjacent pair of endpoint lists produces a Cartesian product in Mermaid's written order.
internal sealed record FlowchartEndpointLists(List<List<FlowchartNodeToken>> Stages, List<FlowchartLinkToken> Links)
{
    internal string WithoutGroup(string source, string id)
    {
        var result = new StringBuilder(source.Length);
        bool previousSurvived = false;
        for (int i = 0; i < Stages.Count; i++)
        {
            var stage = Stages[i];
            var kept = stage.Where(n => n.Id != id).ToList();
            if (kept.Count > 0)
            {
                if (previousSurvived)
                {
                    int start = Stages[i - 1][^1].End;
                    string arrow = source[start..stage[0].Start];
                    var link = Links[i - 1];
                    // A named parallel link belongs to the last source and first destination.
                    if (link.Id is { } name && RemovesNamedEdge(i - 1, id))
                        arrow = arrow.Remove(link.Start - start - name.Length - 1, name.Length + 1);
                    result.Append(arrow);
                }
                else if (result.Length > 0) result.Append("; ");
                FlowchartNodeToken? previous = null;
                foreach (var node in kept)
                {
                    if (previous is not null)
                    {
                        var separator = source.AsSpan(previous.End, node.Start - previous.End);
                        if (separator.Count('&') == 1) result.Append(separator);
                        else result.Append(" & ");
                    }
                    result.Append(source, node.Start, node.End - node.Start);
                    previous = node;
                }
            }
            previousSurvived = kept.Count > 0;
        }
        return result.ToString();
    }

    internal bool RemovesNamedEdge(int link, string group) => Stages[link][^1].Id == group || Stages[link + 1][0].Id == group;
}

// Map a linkStyle ordinal without allocating an array proportional to a Cartesian product's area.
internal sealed class FlowchartGroupEdgeIndexes : IReadOnlyList<int?>
{
    private sealed record Stage(int[] Positions, int Kept)
    {
        internal static Stage Read(List<FlowchartNodeToken> nodes, string group)
        {
            int kept = 0;
            return new(nodes.Select(n => n.Id == group ? -1 : kept++).ToArray(), kept);
        }
    }

    private readonly List<int> _starts = [];
    private readonly List<(int KeptStart, Stage From, Stage To)> _ranges = [];
    private int _kept;
    /// <summary>The number of links in the original diagram, including parallel links.</summary>
    public int Count { get; private set; }
    internal bool Changed => Count != _kept;

    internal bool TryAdd(FlowchartEndpointLists chain, string group)
    {
        if (chain.Links.Count == 0) return true;
        var from = Stage.Read(chain.Stages[0], group);
        for (int i = 1; i < chain.Stages.Count; i++)
        {
            var to = Stage.Read(chain.Stages[i], group);
            long length = (long)from.Positions.Length * to.Positions.Length;
            if (length > int.MaxValue - Count) return false;
            _starts.Add(Count);
            _ranges.Add((_kept, from, to));
            Count += (int)length;
            _kept += from.Kept * to.Kept;
            from = to;
        }
        return true;
    }

    /// <summary>The surviving link's new ordinal, or null when the group edit removes it.</summary>
    public int? this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
            int range = _starts.BinarySearch(index);
            if (range < 0) range = ~range - 1;
            var (keptStart, from, to) = _ranges[range];
            int offset = index - _starts[range];
            int left = from.Positions[offset / to.Positions.Length], right = to.Positions[offset % to.Positions.Length];
            return left < 0 || right < 0 ? null : keptStart + left * to.Kept + right;
        }
    }

    /// <inheritdoc />
    public IEnumerator<int?> GetEnumerator()
    {
        for (int i = 0; i < Count; i++) yield return this[i];
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
