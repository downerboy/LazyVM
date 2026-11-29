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
