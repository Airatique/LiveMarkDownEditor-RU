using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using UI.ViewModels;

namespace UI.Controls;

/// <summary>Translates tree selection, keyboard navigation and native WPF drops into builder commands.</summary>
public sealed class DiagramGroupTree : TreeView
{
    private const string NodeFormat = "LiveMarkDownEditor.FlowchartNode";
    private DiagramNodeViewModel? _pressed, _dragging;
    private DiagramNodeViewModel? _keyboardNode;
    private DiagramGroupViewModel? _highlight;
    private Point _start;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) _keyboardNode = null;
        if (Keyboard.Modifiers != ModifierKeys.Control || DataContext is not DiagramBuilderViewModel builder) return;
        if (e.Key == Key.X && SelectedItem is DiagramNodeViewModel node)
        {
            _keyboardNode = node;
            e.Handled = true;
        }
        if (e.Key == Key.V && _keyboardNode is not null && SelectedItem is DiagramGroupViewModel group)
        {
            if (builder.MoveNodeToGroup(_keyboardNode, group.Index)) _keyboardNode = null;
            e.Handled = true;
        }
    }

    protected override void OnSelectedItemChanged(RoutedPropertyChangedEventArgs<object> e)
    {
        base.OnSelectedItemChanged(e);
        SelectRow(e.NewValue);
    }

    private void SelectRow(object? row)
    {
        if (DataContext is not DiagramBuilderViewModel builder) return;
        if (row is DiagramGroupViewModel group) builder.SelectGroup(group.Index);
        if (row is DiagramNodeViewModel node)
        {
            builder.SelectNode(node);
            builder.SelectGroup(builder.GroupOf(node));
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        SelectRow(item?.Header);
        _pressed = item?.Header as DiagramNodeViewModel;
        _start = e.GetPosition(this);
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (e.LeftButton != MouseButtonState.Pressed) { _pressed = null; return; }
        var delta = e.GetPosition(this) - _start;
        if (_pressed is { } node && (Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                                    Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance))
        {
            _pressed = null;
            DragNode(node);
            e.Handled = true;
        }
    }

    internal void DragNode(DiagramNodeViewModel node)
    {
        if (DataContext is not DiagramBuilderViewModel { CanEditGroups: true } builder || !builder.Nodes.Contains(node)) return;
        _dragging = node;
        try { DragDrop.DoDragDrop(this, new DataObject(NodeFormat, node.Id.Value), DragDropEffects.Move); }
        finally { _dragging = null; Highlight(null); }
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        var target = Target(e);
        Highlight(target);
        e.Effects = target is null ? DragDropEffects.None : DragDropEffects.Move;
        e.Handled = true;
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        Highlight(null);
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);
        var group = Target(e);
        e.Effects = _dragging is { } node && group is not null && DataContext is DiagramBuilderViewModel builder &&
            builder.MoveNodeToGroup(node, group.Index) ? DragDropEffects.Move : DragDropEffects.None;
        Highlight(null);
        e.Handled = true;
    }

    private DiagramGroupViewModel? Target(DragEventArgs e) =>
        _dragging is not null && e.Data.GetDataPresent(NodeFormat, false)
            ? FindAncestor<TreeViewItem>(InputHitTest(e.GetPosition(this)) as DependencyObject)?.Header as DiagramGroupViewModel
            : null;

    private void Highlight(DiagramGroupViewModel? group)
    {
        if (_highlight == group) return;
        if (_highlight is not null) _highlight.IsDropTarget = false;
        _highlight = group;
        if (group is not null) group.IsDropTarget = true;
    }

    internal static T? FindAncestor<T>(DependencyObject? hit) where T : DependencyObject
    {
        while (hit is not null && hit is not T)
            hit = hit is Visual ? VisualTreeHelper.GetParent(hit) : LogicalTreeHelper.GetParent(hit);
        return hit as T;
    }
}
