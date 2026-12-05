using System.IO;
using System.Windows.Input;
using Application;
using UI.Core;

namespace UI.ViewModels;

/// <summary>The two readings shown side by side before opening a legacy Markdown file.</summary>
public sealed class EncodingPreviewViewModel : ObservableObject
{
    private bool? _dialogResult;

    /// <summary>Builds both previews from the same file snapshot.</summary>
    public EncodingPreviewViewModel(string path, LegacyEncodingPreview preview)
    {
        FileName = Path.GetFileName(path);
        WindowsPreview = preview.Preview(LegacyEncoding.Windows1251);
        DosPreview = preview.Preview(LegacyEncoding.Cp866);
        ChooseWindowsCommand = new RelayCommand(() => Accept(LegacyEncoding.Windows1251));
        ChooseDosCommand = new RelayCommand(() => Accept(LegacyEncoding.Cp866));
        CancelCommand = new RelayCommand(() => DialogResult = false);
    }

    /// <summary>The name of the file being opened.</summary>
    public string FileName { get; }
    /// <summary>The Windows-1251 preview text.</summary>
    public string WindowsPreview { get; }
    /// <summary>The CP866 preview text.</summary>
    public string DosPreview { get; }
    /// <summary>Selects Windows-1251 and opens the document.</summary>
    public ICommand ChooseWindowsCommand { get; }
    /// <summary>Selects CP866 and opens the document.</summary>
    public ICommand ChooseDosCommand { get; }
    /// <summary>Closes the preview without selecting an encoding.</summary>
    public ICommand CancelCommand { get; }
    /// <summary>The choice, or null when the user has not selected a reading.</summary>
    public LegacyEncoding? Choice { get; private set; }
    /// <summary>The modal window result.</summary>
    public bool? DialogResult { get => _dialogResult; private set => Set(ref _dialogResult, value); }

    private void Accept(LegacyEncoding choice)
    {
        Choice = choice;
        DialogResult = true;
    }
}
