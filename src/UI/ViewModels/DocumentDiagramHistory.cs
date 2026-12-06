using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Infrastructure.Markdown;
using Markdig.Syntax;
using UI.Wysiwyg;

namespace UI.ViewModels;

/// <summary>Histories belonging to the Mermaid blocks of one document tab.</summary>
public sealed class DocumentDiagramHistory
{
    internal readonly record struct Diagram(object? Block, string Source);
    private sealed record SavedSlot(string Fingerprint, DiagramTimeline? Timeline);
    private sealed record Archive(int Version, SavedSlot[] Diagrams);
    private sealed record Slot(SavedSlot Saved, WeakReference<object>? Block);
    private List<Slot> _slots = [];
    private bool _hasArchive;
    internal bool Changed { get; private set; }
    internal long Revision { get; private set; }
    internal event Action? Accepted;
    internal event Action<string>? SynchronizingForSave;

    internal void Synchronize(IReadOnlyList<Diagram> diagrams) => _slots = Match(diagrams);
    internal DiagramEditSession Open(int index) => new(index < 0 ? null : _slots[index].Saved.Timeline);

    internal void Accept(int previousIndex, int index, Diagram diagram, DiagramEditSession edit)
    {
        var slot = new Slot(new(Fingerprint(diagram.Source), edit.Timeline), new(diagram.Block!));
        if (previousIndex < 0) _slots.Insert(index, slot);
        else _slots[previousIndex] = slot;
        if (edit.Timeline is not null || _hasArchive)
        {
            Changed = true;
            Revision++;
            Accepted?.Invoke();
        }
    }

    // Live blocks identify even byte-identical siblings. A full projection (or a new process)
    // can use the ordinal when the complete sequence matches. After a structural change only
    // a source unique on both sides can be identified without a live block or a Markdown marker.
    private List<Slot> Match(IReadOnlyList<Diagram> diagrams)
    {
        var keys = diagrams.Select(d => Fingerprint(d.Source)).ToArray();
        bool sameOrder = _slots.Select(s => s.Saved.Fingerprint).SequenceEqual(keys);
        var byBlock = new Dictionary<object, Slot>(ReferenceEqualityComparer.Instance);
        foreach (var slot in _slots)
            if (slot.Block?.TryGetTarget(out var block) == true) byBlock[block] = slot;
        var oldKeys = _slots.ToLookup(s => s.Saved.Fingerprint);
        var counts = keys.CountBy(k => k).ToDictionary();
        var reserved = new HashSet<Slot>(ReferenceEqualityComparer.Instance);
        foreach (var d in diagrams)
            if (d.Block is not null && byBlock.TryGetValue(d.Block, out var live)) reserved.Add(live);

        var result = new List<Slot>(diagrams.Count);
        for (int i = 0; i < diagrams.Count; i++)
        {
            var block = diagrams[i].Block;
            string key = keys[i];
            Slot? prior = null;
            if (block is not null && byBlock.TryGetValue(block, out var live))
            {
                if (live.Saved.Fingerprint == key) prior = live;
            }
            else
            {
                var match = sameOrder ? _slots[i] :
                    counts[key] == 1 && oldKeys[key].Count() == 1 ? oldKeys[key].First() : null;
                if (match is not null && !reserved.Contains(match)) prior = match;
            }
            result.Add(new(prior?.Saved ?? new(key, null), block is null ? null : new(block)));
        }
        return result;
    }

    private static string Fingerprint(string source) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.ReplaceLineEndings("\n"))));

    internal void Load(string? json)
    {
        _slots = [];
        _hasArchive = json is not null;
        Changed = false;
        Revision++;
        if (json is null) return;
        try
        {
            var data = JsonSerializer.Deserialize<Archive>(json);
            if (data is { Version: 1, Diagrams: not null } &&
                data.Diagrams.All(s => s?.Fingerprint is { Length: 64 }))
                _slots = data.Diagrams.Select(s => new Slot(s, null)).ToList();
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { }
    }

    // Save only timelines that still describe the saved Markdown, including when a source-panel
    // edit or an external reload has replaced a diagram since the builder last opened.
    internal string? ForSave(string markdown)
    {
        if (!_hasArchive && !_slots.Any(s => s.Saved.Timeline is not null)) return null;
        SynchronizingForSave?.Invoke(markdown);
        var blocks = Markdig.Markdown.Parse(markdown, GfmPipeline.Create()).OfType<FencedCodeBlock>()
            .Where(b => MermaidDiagram.IsMermaidLanguage(b.Info))
            .Select(b => new Diagram(null, MarkdownToFlowDocumentProjector.ExtractCode(b))).ToArray();
        var matched = Match(blocks);
        return JsonSerializer.Serialize(new Archive(1, [.. matched.Select(s => s.Saved)]));
    }

    internal void MarkSaved(long revision)
    {
        _hasArchive = true;
        if (revision == Revision) Changed = false;
    }
}
