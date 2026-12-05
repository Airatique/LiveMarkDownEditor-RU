using System.IO;
using Domain;
using Microsoft.Win32;
using UI.Core;

namespace UI.Platform;

/// <summary>
/// <see cref="IFilePicker"/> implementation backed by the Windows common file dialogs.
/// </summary>
public sealed class Win32FilePicker : IFilePicker
{
    private const string MarkdownFilter =
        "Файлы Markdown (*.md;*.markdown)|*.md;*.markdown|Все файлы (*.*)|*.*";

    /// <summary>
    /// The Export Shapes, as the save dialog's file types. The order is the dialog's order, and
    /// <see cref="SaveFileDialog.FilterIndex"/> is 1-based — hence the index arithmetic below.
    /// </summary>
    private static readonly ExportShape[] ExportShapes =
        [ExportShape.StandalonePage, ExportShape.HtmlFragment];

    private const string HtmlExportFilter =
        "Документ HTML (*.html)|*.html|Фрагмент HTML (*.html)|*.html";

    private const string PdfExportFilter = "Документ PDF (*.pdf)|*.pdf";

    /// <inheritdoc />
    public string? PickOpen()
    {
        var dialog = new OpenFileDialog
        {
            Filter = MarkdownFilter,
            CheckFileExists = true,
            Title = "Открыть файл Markdown",
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public string? PickSave(string? suggestedFileName, string? folder)
    {
        var dialog = new SaveFileDialog
        {
            Filter = MarkdownFilter,
            FileName = suggestedFileName ?? "Без названия.md",
            DefaultExt = ".md",
            AddExtension = true,
            Title = "Сохранить файл Markdown",
        };

        // A folder that has gone since it was offered would make the dialog fall back to its own last
        // location anyway; checking first keeps that fallback explicit rather than incidental.
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
        {
            dialog.InitialDirectory = folder;
        }

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <inheritdoc />
    public HtmlExportTarget? PickHtmlExport(string? suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Filter = HtmlExportFilter,
            FileName = suggestedFileName ?? "Без названия.html",
            DefaultExt = ".html",
            AddExtension = true,
            Title = "Экспорт в HTML",
        };

        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        var index = Math.Clamp(dialog.FilterIndex - 1, 0, ExportShapes.Length - 1);
        return new HtmlExportTarget(dialog.FileName, ExportShapes[index]);
    }

    /// <inheritdoc />
    public string? PickPdfExport(string? suggestedFileName)
    {
        var dialog = new SaveFileDialog
        {
            Filter = PdfExportFilter,
            FileName = suggestedFileName ?? "Без названия.pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            Title = "Экспорт в PDF",
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
