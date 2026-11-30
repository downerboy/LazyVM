using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace LazyVM.UI.Wpf;

/// <summary>The main window: the list of VMs. Its behavior is in <see cref="ViewModels.MainViewModel"/>.</summary>
public partial class MainWindow : Window
{
    /// <summary>
    /// A list narrower than this shows one column, because four would break
    /// words (#574): each of four gets 150 units, room for "maintenance" and
    /// most VM names.
    /// </summary>
    private const double _NARROW_LIST_WIDTH = 600;

    /// <summary>How far layout's rounding can leave the end of a row from the end of what is on screen.</summary>
    private const double _ROUNDING = 0.5;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainViewModel old)
            {
                old.JumpedTo -= FocusRow;
            }
            if (e.NewValue is MainViewModel now)
            {
                now.JumpedTo += FocusRow;
            }
        };
    }

    /// <summary>The column that says what needs attention, where a jump to such a VM puts focus.</summary>
    internal DataGridColumn AttentionColumn => IsNarrow ? CompactColumn : StateColumn;

    private bool IsNarrow => CompactColumn.Visibility == Visibility.Visible;

    /// <summary>The Close button.</summary>
    private void CloseWindow(object sender, ExecutedRoutedEventArgs e)
    {
        Close();
    }

    /// <summary>Shows the one column of a narrow list, or the four of a wide one, keeping keyboard focus on its row.</summary>
    private void FitColumns(object sender, SizeChangedEventArgs e)
    {
        // After this layout pass: a column shown during it is left 20 units wide.
        List.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ShowColumns(narrow: List.ActualWidth < _NARROW_LIST_WIDTH));
    }

    private void ShowColumns(bool narrow)
    {
        if (narrow == IsNarrow)
        {
            return;
        }
        var focused = List.IsKeyboardFocusWithin ? (Keyboard.FocusedElement as DataGridCell)?.DataContext as VMRowViewModel : null;
        foreach (var column in List.Columns)
        {
            column.Visibility = (column == CompactColumn) == narrow ? Visibility.Visible : Visibility.Collapsed;
        }
        if (focused is not null)
        {
            FocusCell(focused, narrow ? CompactColumn : List.Columns[0]);
        }
    }

    /// <summary>A narrow list's one cell copies as the four cells of a wide one, so a copied row is the same at any size.</summary>
    private void CopyAllValues(object? sender, DataGridRowClipboardEventArgs e)
    {
        if (!IsNarrow)
        {
            return;
        }
        e.ClipboardRowContent.Clear();
        e.ClipboardRowContent.AddRange(List.Columns.Where(column => column != CompactColumn)
            .Select(column => new DataGridClipboardCellContent(e.Item, column, column.OnCopyingCellClipboardContent(e.Item))));
    }

    /// <summary>Puts keyboard focus on the VM jumped to, where Narrator reads what needs attention.</summary>
    private void FocusRow(VMRowViewModel row)
    {
        FocusCell(row, AttentionColumn);
    }

    private void FocusCell(VMRowViewModel row, DataGridColumn column)
    {
        List.ScrollIntoView(row, column);
        // The cell may not exist until the list has scrolled to it.
        List.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (column.GetCellContent(row)?.Parent is DataGridCell cell)
            {
                cell.Focus();
            }
        });
    }

    /// <summary>Page Down and Page Up scroll through a focused row taller than the list before going to the next row (#579).</summary>
    private void PageThroughFocusedRow(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.PageDown or Key.PageUp && Keyboard.Modifiers == ModifierKeys.None
            && DataGridRow.GetRowContainingElement(e.OriginalSource as FrameworkElement) is { } row)
        {
            e.Handled = PageThroughRow(row, down: e.Key == Key.PageDown);
        }
    }

    /// <summary>
    /// Brings the next screenful of a row taller than the part of the list on
    /// screen into view. The window itself may scroll too (#502), so the
    /// screenful is what both leave on screen.
    /// </summary>
    /// <returns><see langword="false"/> when the row fits, or its end (or start) is already on screen.</returns>
    internal bool PageThroughRow(DataGridRow row, bool down)
    {
        if (List.Template.FindName("DG_ScrollViewer", List) is not ScrollViewer { Template: { } template } list
            || template.FindName("PART_ScrollContentPresenter", list) is not FrameworkElement viewport)
        {
            return false;
        }
        var listTop = viewport.TransformToAncestor(Page).Transform(new Point()).Y;
        var rowTop = row.TransformToAncestor(Page).Transform(new Point()).Y;
        // The part of the row on screen, in the row's own units.
        var top = Math.Max(Math.Max(listTop, 0), rowTop) - rowTop;
        var bottom = Math.Min(Math.Min(listTop + viewport.ActualHeight, Page.ViewportHeight), rowTop + row.ActualHeight) - rowTop;
        // The most of the list that can be on screen at once.
        var screenful = Math.Min(viewport.ActualHeight, Page.ViewportHeight);
        if (bottom <= top || screenful >= row.ActualHeight || (down ? bottom >= row.ActualHeight - _ROUNDING : top <= _ROUNDING))
        {
            return false;
        }
        var next = down ? Math.Min(bottom, row.ActualHeight - screenful) : Math.Max(top - screenful, 0);
        row.BringIntoView(new Rect(0, next, row.ActualWidth, screenful));
        return true;
    }

    /// <summary>
    /// Selects the row that has keyboard focus. Tab into the list focuses a
    /// cell without selecting its row, and with one VM the arrow keys cannot
    /// select it either, so Enter would open nothing.
    /// </summary>
    private void SelectFocusedRow(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is DependencyObject focused && DataGridRow.GetRowContainingElement(focused as FrameworkElement) is { IsSelected: false } row)
        {
            row.IsSelected = true;
        }
    }
}
