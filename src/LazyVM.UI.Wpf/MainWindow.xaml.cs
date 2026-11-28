using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace LazyVM.UI.Wpf;

/// <summary>The main window: the list of VMs. Its behavior is in <see cref="ViewModels.MainViewModel"/>.</summary>
public partial class MainWindow : Window
{
    /// <summary>The column that says what needs attention, where a jump to such a VM puts focus.</summary>
    private const int _STATE_COLUMN = 1;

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

    /// <summary>The Close button.</summary>
    private void CloseWindow(object sender, ExecutedRoutedEventArgs e)
    {
        Close();
    }

    /// <summary>Puts keyboard focus on the State cell of the VM jumped to, so Narrator reads what needs attention.</summary>
    private void FocusRow(VMRowViewModel row)
    {
        var column = List.Columns[_STATE_COLUMN];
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
