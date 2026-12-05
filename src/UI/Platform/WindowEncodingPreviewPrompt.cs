using Application;
using UI.Core;
using UI.ViewModels;
using UI.Views;

namespace UI.Platform;

/// <summary>Shows the Encoding Preview on the editor's dispatcher.</summary>
public sealed class WindowEncodingPreviewPrompt : IEncodingPreviewPrompt
{
    /// <inheritdoc />
    public LegacyEncoding? Choose(string path, LegacyEncodingPreview preview)
    {
        var viewModel = new EncodingPreviewViewModel(path, preview);
        var window = new EncodingPreviewWindow { DataContext = viewModel, Owner = System.Windows.Application.Current?.MainWindow };
        return window.ShowDialog() == true ? viewModel.Choice : null;
    }
}
