using System.IO;
using Application;
using Shouldly;
using UI.Tests.TestDoubles;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

public sealed class EditorSessionDiagramHistoryTests
{
    private const string Source = "flowchart TB\nsubgraph G [Смена]\nA[Кириллица: Ёжик, нефть, пласт, скважина]\nend";
    private const string First = @"C:\Документы\Схема.md";
    private const string Copy = @"C:\Проекты\Схема.md";
    private readonly FakeDocumentStore _documents = new();
    private readonly MemoryHistory _history = new();

    private sealed class MemoryHistory : IDiagramHistoryStore
    {
        internal readonly Dictionary<string, string> Files = new();
        public Task<string?> LoadAsync(string path, CancellationToken token = default) =>
            Task.FromResult(Files.GetValueOrDefault(path));
        public Task SaveAsync(string path, string history, CancellationToken token = default)
        {
            Files[path] = history;
            return Task.CompletedTask;
        }
    }

    private EditorSessionViewModel Session() => new(_documents, new FakeDocumentWatcher(),
        new InlineUiDispatcher(), new FakeMarkdownRoundTrip(), diagramHistoryStore: _history);
    private static string Fence(string source) => "```mermaid\n" + source + "\n```";

    private static DiagramEditSession Open(EditorSessionViewModel session, string source)
    {
        session.DiagramHistory.Synchronize([new(null, source)]);
        return session.DiagramHistory.Open(0);
    }

    private static string Rename(EditorSessionViewModel session, string title, bool undo = false)
    {
        var edit = Open(session, Source);
        var vm = edit.Open(Source);
        vm.RenameGroup(0, title).ShouldBeTrue();
        if (undo) vm.UndoCommand.Execute(null);
        vm.InsertCommand.Execute(null);
        edit.Accept(vm);
        session.Markdown = Fence(vm.MermaidSource);
        session.DiagramHistory.Accept(0, 0, new(new object(), vm.MermaidSource), edit);
        return vm.MermaidSource;
    }

    [Fact]
    public async Task CleanRedoPersistsAndSaveAsMakesAnIndependentCopy()
    {
        _documents.Seed(First, Fence(Source));
        using var session = Session();
        await session.LoadAsync(First);
        Rename(session, "Первая ветвь", undo: true);
        session.HasUnsavedEdits.ShouldBeFalse();
        await session.FlushDiagramHistoryAsync();
        _documents.SavedText(First).ShouldBe(Fence(Source));
        await session.SaveAsync(Copy, saveAsUtf8: true);
        string copy = Rename(session, "Новая копия");
        await session.SaveAsync(Copy);

        using var restarted = Session();
        await restarted.LoadAsync(First);
        var first = Open(restarted, Source).Open(Source);
        first.RedoCommand.CanExecute(null).ShouldBeTrue();
        first.RedoCommand.Execute(null);
        first.MermaidSource.ShouldContain("Первая ветвь");

        await restarted.LoadAsync(Copy);
        var second = Open(restarted, copy).Open(copy);
        second.UndoCommand.CanExecute(null).ShouldBeTrue();
        second.RedoCommand.CanExecute(null).ShouldBeFalse();
        second.UndoCommand.Execute(null);
        second.MermaidSource.ShouldBe(Source);
    }

    [Fact]
    public async Task DiscardAndFailedSaveKeepThePreviouslySavedHistory()
    {
        _documents.Seed(First, Fence(Source));
        using var session = Session();
        await session.LoadAsync(First);
        Rename(session, "На диске", undo: true);
        await session.FlushDiagramHistoryAsync();
        string saved = _history.Files[First];
        Rename(session, "Несохранённая ветвь");
        _documents.BeforeWrite = Task.FromException(new IOException("Failed document write"));
        await Should.ThrowAsync<IOException>(() => session.SaveAsync(First));
        await session.FlushDiagramHistoryAsync();
        _history.Files[First].ShouldBe(saved);
        session.Dispose();

        using var reopened = Session();
        await reopened.LoadAsync(First);
        var vm = Open(reopened, Source).Open(Source);
        vm.RedoCommand.Execute(null);
        vm.MermaidSource.ShouldContain("На диске");
    }

    [Fact]
    public async Task DamagedCacheDoesNotPreventOpeningTheSavedDiagram()
    {
        _documents.Seed(First, Fence(Source));
        _history.Files[First] = "{truncated";
        using var session = Session();
        (await session.LoadAsync(First)).ShouldBeTrue();
        var vm = Open(session, Source).Open(Source);
        vm.MermaidSource.ShouldBe(Source);
        vm.UndoCommand.CanExecute(null).ShouldBeFalse();
        vm.RedoCommand.CanExecute(null).ShouldBeFalse();
    }
}
