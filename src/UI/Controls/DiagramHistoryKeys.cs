using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace UI.Controls;

/// <summary>
/// Routes the Diagram Builder's history gestures while leaving native text-box undo and redo intact.
/// </summary>
public static class DiagramHistoryKeys
{
    /// <summary>Identifies the <c>Enabled</c> attached property.</summary>
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled",
        typeof(bool),
        typeof(DiagramHistoryKeys),
        new PropertyMetadata(false, OnEnabledChanged));

    /// <summary>Identifies the <c>UndoCommand</c> attached property.</summary>
    public static readonly DependencyProperty UndoCommandProperty = DependencyProperty.RegisterAttached(
        "UndoCommand",
        typeof(ICommand),
        typeof(DiagramHistoryKeys),
        new PropertyMetadata(defaultValue: null));

    /// <summary>Identifies the <c>RedoCommand</c> attached property.</summary>
    public static readonly DependencyProperty RedoCommandProperty = DependencyProperty.RegisterAttached(
        "RedoCommand",
        typeof(ICommand),
        typeof(DiagramHistoryKeys),
        new PropertyMetadata(defaultValue: null));

    /// <summary>Enables or disables diagram history shortcuts for <paramref name="element"/>.</summary>
    public static void SetEnabled(DependencyObject element, bool value) =>
        element.SetValue(EnabledProperty, value);

    /// <summary>Gets whether diagram history shortcuts are enabled for <paramref name="element"/>.</summary>
    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    /// <summary>Sets the command invoked by Ctrl+Z.</summary>
    public static void SetUndoCommand(DependencyObject element, ICommand? value) =>
        element.SetValue(UndoCommandProperty, value);

    /// <summary>Gets the command invoked by Ctrl+Z.</summary>
    public static ICommand? GetUndoCommand(DependencyObject element) =>
        (ICommand?)element.GetValue(UndoCommandProperty);

    /// <summary>Sets the command invoked by Ctrl+Y.</summary>
    public static void SetRedoCommand(DependencyObject element, ICommand? value) =>
        element.SetValue(RedoCommandProperty, value);

    /// <summary>Gets the command invoked by Ctrl+Y.</summary>
    public static ICommand? GetRedoCommand(DependencyObject element) =>
        (ICommand?)element.GetValue(RedoCommandProperty);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
        {
            return;
        }

        if ((bool)e.NewValue)
        {
            window.PreviewKeyDown += OnPreviewKeyDown;
        }
        else
        {
            window.PreviewKeyDown -= OnPreviewKeyDown;
        }
    }

    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Window window || e.Handled ||
            Keyboard.Modifiers != ModifierKeys.Control ||
            e.Key is not (Key.Z or Key.Y) ||
            Keyboard.FocusedElement is TextBoxBase)
        {
            return;
        }

        var command = e.Key == Key.Z ? GetUndoCommand(window) : GetRedoCommand(window);
        if (command?.CanExecute(null) != true)
        {
            return;
        }

        command.Execute(null);
        e.Handled = true;
    }
}
