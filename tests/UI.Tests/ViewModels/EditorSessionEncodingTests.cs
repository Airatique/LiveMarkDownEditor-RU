using System.IO;
using System.Text;
using Application;
using Infrastructure.Storage;
using Shouldly;
using UI.Core;
using UI.Tests.TestDoubles;
using UI.ViewModels;
using Xunit;

namespace UI.Tests.ViewModels;

public sealed class EditorSessionEncodingTests : IDisposable
{
    private const string Russian = "Кириллица: Ёжик, нефть, пласт, скважина";
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"скважина-{Guid.NewGuid():N}.md");
    private readonly string _copy = Path.Combine(Path.GetTempPath(), $"копия-{Guid.NewGuid():N}.md");

    private sealed class Prompt(LegacyEncoding? answer) : IEncodingPreviewPrompt
    {
        public int Calls { get; private set; }
        public LegacyEncoding? Choose(string path, LegacyEncodingPreview preview)
        {
            Calls++;
            return answer;
        }
    }

    [Theory]
    [InlineData(LegacyEncoding.Windows1251, "Windows-1251")]
    [InlineData(LegacyEncoding.Cp866, "CP866")]
    public async Task ChosenEncoding_SurvivesReloadAndSave_SaveAsMakesIndependentUtf8Copy(LegacyEncoding choice, string label)
    {
        var codec = CodePagesEncodingProvider.Instance.GetEncoding((int)choice)!;
        await File.WriteAllBytesAsync(_path, codec.GetBytes(Russian));
        var prompt = new Prompt(choice);
        using var session = new EditorSessionViewModel(new FileDocumentStore(), new FakeDocumentWatcher(),
            new InlineUiDispatcher(), new FakeMarkdownRoundTrip(), prompt);
        (await session.LoadAsync(_path)).ShouldBeTrue();
        session.Markdown.ShouldBe(Russian);
        session.EncodingName.ShouldBe(label);
        await File.WriteAllBytesAsync(_path, codec.GetBytes("Внешняя правка"));
        await session.HandleExternalChangeAsync(_path);
        session.Markdown.ShouldBe("Внешняя правка");
        prompt.Calls.ShouldBe(1);
        session.Markdown = Russian + " обновлено";
        await session.SaveAsync(_path);
        var saved = await File.ReadAllBytesAsync(_path);
        codec.GetString(saved).ShouldBe(session.Markdown);
        session.Markdown += " 😀";
        await Should.ThrowAsync<DocumentEncodingException>(() => session.SaveAsync(_path));
        session.HasUnsavedEdits.ShouldBeTrue();
        (await File.ReadAllBytesAsync(_path)).ShouldBe(saved);
        await session.SaveAsync(_copy, saveAsUtf8: true);
        session.EncodingName.ShouldBe("UTF-8");
        (await File.ReadAllBytesAsync(_copy)).ShouldBe(Encoding.UTF8.GetBytes(session.Markdown));
        (await File.ReadAllBytesAsync(_path)).ShouldBe(saved);
        session.HasUnsavedEdits.ShouldBeFalse();
    }

    [Fact]
    public async Task TypingDuringSave_StaysDirtyAfterTheWatcherReadsTheSavedSnapshot()
    {
        var store = new FakeDocumentStore();
        store.Seed(_path, "Начало");
        using var session = new EditorSessionViewModel(store, new FakeDocumentWatcher(),
            new InlineUiDispatcher(), new FakeMarkdownRoundTrip(), new Prompt(null));
        (await session.LoadAsync(_path)).ShouldBeTrue();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        store.BeforeWrite = gate.Task;
        session.Markdown = Russian;
        var save = session.SaveAsync(_path);
        session.Markdown += " и новая правка";
        var watcher = session.HandleExternalChangeAsync(_path);
        gate.SetResult();
        await Task.WhenAll(save, watcher);

        store.SavedText(_path).ShouldBe(Russian);
        session.Markdown.ShouldBe(Russian + " и новая правка");
        session.HasUnsavedEdits.ShouldBeTrue();
        session.HasConflict.ShouldBeFalse();
    }

    [Fact]
    public async Task CancelPreview_LeavesCurrentTabAndOriginalBytesUntouched()
    {
        var original = CodePagesEncodingProvider.Instance.GetEncoding(866)!.GetBytes(Russian);
        await File.WriteAllBytesAsync(_path, original);
        using var session = new EditorSessionViewModel(new FileDocumentStore(), new FakeDocumentWatcher(),
            new InlineUiDispatcher(), new FakeMarkdownRoundTrip(), new Prompt(null)) { Markdown = "Мой черновик" };
        (await session.LoadAsync(_path)).ShouldBeFalse();
        session.FilePath.ShouldBeNull();
        session.Markdown.ShouldBe("Мой черновик");
        session.HasUnsavedEdits.ShouldBeTrue();
        (await File.ReadAllBytesAsync(_path)).ShouldBe(original);
    }

    public void Dispose() { File.Delete(_path); File.Delete(_copy); }
}
