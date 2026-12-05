using System.Windows.Documents;
using Shouldly;
using UI.Controls;
using UI.Tests.Wysiwyg;
using Xunit;

namespace UI.Tests.Controls;

public sealed class SourcePanelSaveTests
{
    [Fact]
    public void SourceEditsAreAvailableImmediatelyAndProjectTogetherWhenTheSourceLosesFocus()
    {
        StaThread.Run(() =>
        {
            var editor = new MarkdownRichEditor { Markdown = "Исходный текст" };
            var previousView = editor.Document;
            editor.IsSourceEditing = true;
            editor.Markdown = "Первая правка";
            editor.Markdown = "Последняя правка";
            editor.Markdown.ShouldBe("Последняя правка");
            editor.Document.ShouldBeSameAs(previousView);

            editor.IsSourceEditing = false;
            new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text.TrimEnd()
                .ShouldBe("Последняя правка");
        });
    }
}
