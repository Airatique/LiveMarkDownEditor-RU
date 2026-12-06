using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using UI.ViewModels;

namespace UI.Controls;

/// <summary>Translates tree selection, keyboard navigation and native WPF drops into builder commands.</summary>
public sealed class DiagramGroupTree : TreeView
{
    private const string ItemFormat = "LiveMarkDownEditor.FlowchartItem";
    private object? _pressed, _dragging, _keyboardItem;
    private DiagramGroupViewModel? _highlight;
    private Point _start;

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.Escape) _keyboardItem = null;
        if (DataContext is not DiagramBuilderViewModel builder) return;
        if (Keyboard.Modifiers == ModifierKeys.None && SelectedItem is DiagramGroupViewModel selected)
        {
            if (e.Key == Key.Delete) { builder.RemoveGroup(selected.Index); e.Handled = true; }
            if (e.Key == Key.F2 && builder.BeginGroupRenameCommand.CanExecute(null))
            {
                builder.BeginGroupRenameCommand.Execute(null);
                e.Handled = true;
            }
        }
        if (Keyboard.Modifiers != ModifierKeys.Control) return;
        if (e.Key == Key.X && IsMovable(SelectedItem))
        {
            _keyboardItem = SelectedItem;
            e.Handled = true;
        }
        if (e.Key == Key.V && _keyboardItem is not null && SelectedItem is DiagramGroupViewModel group)
        {
            if (Move(builder, _keyboardItem, group)) _keyboardItem = null;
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
            builder.SelectGroup(builder.GroupOf(node), selectGroupRow: false);
        }
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        _pressed = null;
        if (FindAncestor<ToggleButton>(e.OriginalSource as DependencyObject) is not null) return;
        var item = FindAncestor<TreeViewItem>(e.OriginalSource as DependencyObject);
        SelectRow(item?.Header);
        if (IsMovable(item?.Header)) _pressed = item!.Header;
        _start = e.GetPosition(this);
    }

    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (e.LeftButton != MouseButtonState.Pressed) { _pressed = null; return; }
        var delta = e.GetPosition(this) - _start;
        if (_pressed is { } item && (Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                                    Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance))
        {
            _pressed = null;
            DragItem(item);
            e.Handled = true;
        }
    }

    private static bool IsMovable(object? item) =>
        item is DiagramNodeViewModel or DiagramGroupViewModel { Index: >= 0 };

    internal void DragNode(DiagramNodeViewModel node) => DragItem(node);

    private void DragItem(object item)
    {
        if (DataContext is not DiagramBuilderViewModel { CanEditGroups: true }) return;
        _dragging = item;
        try { DragDrop.DoDragDrop(this, new DataObject(ItemFormat, string.Empty), DragDropEffects.Move); }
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
        e.Effects = _dragging is { } item && group is not null && DataContext is DiagramBuilderViewModel builder &&
            Move(builder, item, group) ? DragDropEffects.Move : DragDropEffects.None;
        Highlight(null);
        e.Handled = true;
    }

    private static bool Move(DiagramBuilderViewModel builder, object item, DiagramGroupViewModel target) =>
        builder.IsCurrentGroup(target) && (item switch
        {
            DiagramNodeViewModel node => builder.MoveNodeToGroup(node, target.Index),
            DiagramGroupViewModel group when builder.IsCurrentGroup(group) => builder.MoveGroup(group.Index, target.Index),
            _ => false,
        });

    private DiagramGroupViewModel? Target(DragEventArgs e)
    {
        if (_dragging is null || !e.Data.GetDataPresent(ItemFormat, false) || DataContext is not DiagramBuilderViewModel builder)
            return null;
        var target = FindAncestor<TreeViewItem>(InputHitTest(e.GetPosition(this)) as DependencyObject)?.Header as DiagramGroupViewModel;
        if (target is null || (_dragging is DiagramGroupViewModel group && !builder.CanMoveGroup(group.Index, target.Index))) return null;
        return target;
    }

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
