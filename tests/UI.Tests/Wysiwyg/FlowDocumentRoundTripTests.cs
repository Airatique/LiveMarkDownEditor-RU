using System.IO;
using System.Text;
using Domain;
using Infrastructure.Storage;
using Shouldly;
using UI.Wysiwyg;
using Xunit;

namespace UI.Tests.Wysiwyg;

/// <summary>
/// Tests for <see cref="FlowDocumentRoundTrip"/> — the adapter that realises the Round-Trip port as
/// a Project immediately followed by a Capture, so an Editor Session can obtain the Canonical
/// Markdown of either side of a Conflict (INV-025).
/// </summary>
public sealed class FlowDocumentRoundTripTests
{
    [Theory]
    [InlineData("Title\n=====", "# Title")]
    [InlineData("Sub\n---", "## Sub")]
    [InlineData("Hello _there_", "Hello *there*")]
    [InlineData("Hello __there__", "Hello **there**")]
    [InlineData("* One\n* Two", "- One\n- Two")]
    public void RoundTrip_NormalisesSyntaxStyle_ToCanonicalMarkdown_INV025(string authored, string canonical)
    {
        StaThread.Run(() => new FlowDocumentRoundTrip().RoundTrip(authored).ShouldBe(canonical));
    }

    [Fact]
    public void RoundTrip_LeavesCanonicalMarkdownUnchanged_INV025()
    {
        const string canonical = "# Title\n\nHello *there*\n\n- One\n- Two";

        StaThread.Run(() => new FlowDocumentRoundTrip().RoundTrip(canonical).ShouldBe(canonical));
    }

    [Fact]
    public void RoundTrip_GivenEmptySourceText_IsEmpty_INV025()
    {
        StaThread.Run(() => new FlowDocumentRoundTrip().RoundTrip("").ShouldBe(""));
    }

    [Theory]
    [InlineData(@"нефть \| газ")]
    [InlineData(@"**нефть \| газ**")]
    [InlineData(@"путь \\\| значение")]
    [InlineData(@"`А\|Б`")]
    public void TableCell_WithLiteralPipe_RemainsOneCellAfterTwoSaves(string value)
    {
        var source = $"| Состав | Объём |\n| --- | --- |\n| {value} | 12 |";
        StaThread.Run(() =>
        {
            var editor = new FlowDocumentRoundTrip();
            var firstSave = editor.RoundTrip(source);
            firstSave.ShouldBe(source);
            editor.RoundTrip(firstSave).ShouldBe(firstSave);
        });
    }

    [Fact]
    public async Task RussianDocument_WithTableAndDiagram_ReopensAsUtf8AfterVisualEditing()
    {
        const string source = """
            # Кириллица: Ёжик, нефть, пласт, скважина

            | Этап | Результат |
            | --- | --- |
            | Отбор | нефть \| газ |

            ```mermaid
            flowchart TD
                A[Отбор] --> B[Отчёт]
            ```
            """;
        var path = Path.Combine(Path.GetTempPath(), $"Ёжик-{Guid.NewGuid():N}.md");
        var canonical = source.ReplaceLineEndings("\n");
        var store = new FileDocumentStore();
        try
        {
            string captured = string.Empty;
            StaThread.Run(() => captured = new FlowDocumentRoundTrip().RoundTrip(canonical));
            captured.ShouldBe(canonical);
            await store.SaveAsync(path, new MarkdownDocument(captured));
            var bytes = await File.ReadAllBytesAsync(path);
            new UTF8Encoding(false, true).GetString(bytes).ShouldBe(canonical);
            var reopened = await store.LoadAsync(path);
            StaThread.Run(() => new FlowDocumentRoundTrip().RoundTrip(reopened.Source.Text).ShouldBe(canonical));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
