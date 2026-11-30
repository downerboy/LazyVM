using LazyVM.UI.ViewModels;

using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace LazyVM.UI.Wpf.Tests;

/// <summary>
/// The main window's list in a narrow window (#574): words stay whole, because
/// a list too narrow for four columns shows one, which stacks each VM's values
/// (WCAG 1.4.10). The window is laid out without showing it.
/// </summary>
public sealed class NarrowListTests
{
    /// <summary>A VM with the long words of the list, and one that needs attention and could not be read in full.</summary>
    private static LazyVMDashboard[] VMs =>
    [
        new() { Name = "TestBox", State = "Not built", MaintenanceTask = "None" },
        Sample.VM("LAZYVM-DEVBOX01") with { LastMaintenanceResult = "Failed (0x1)", Problems = ["Disks: access denied"] },
    ];

    private static TResult Layout<TResult>(Size size, LazyVMDashboard[] vms, Func<MainWindow, DataGrid, TResult> read)
    {
        return WpfThread.Dispatcher.Invoke(() =>
        {
            var runners = new FakeRunners();
            var tools = new FakeToolWindows(runners);
            var model = new MainViewModel(runners.Dashboard, runners.Checks, runners.Help, tools, tools.Changes, TimeProvider.System);
            foreach (var vm in vms)
            {
                model.VMs.Add(new VMRowViewModel(vm));
            }
            var window = new MainWindow { DataContext = model };
            Resize(window, size);
            return read(window, (DataGrid)window.FindName("List"));
        });
    }

    private static void Resize(Window window, Size size)
    {
        var root = (FrameworkElement)window.Content;
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        // The list works out its column widths later, on the dispatcher.
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        root.UpdateLayout();
    }

    private static IEnumerable<T> Visuals<T>(DependencyObject parent) where T : DependencyObject
    {
        return Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent))
            .Select(i => VisualTreeHelper.GetChild(parent, i))
            .SelectMany(child => (child is T match ? [match] : Enumerable.Empty<T>()).Concat(Visuals<T>(child)));
    }

    private static DataGridColumn[] Shown(DataGrid list)
    {
        return list.Columns.Where(column => column.Visibility == Visibility.Visible).ToArray();
    }

    private static IEnumerable<DataGridCell> ShownCells(DataGrid list)
    {
        return Visuals<DataGridCell>(list).Where(cell => cell.Column.Visibility == Visibility.Visible);
    }

    private static string TextOf(TextBlock block)
    {
        return new TextRange(block.ContentStart, block.ContentEnd).Text;
    }

    private static bool IsShown(DependencyObject element, DependencyObject container)
    {
        return element == container
            || (element is not UIElement { Visibility: not Visibility.Visible } && IsShown(VisualTreeHelper.GetParent(element), container));
    }

    /// <summary>The words wider than the text block they are in, or in a text block that sticks out of its cell or heading.</summary>
    private static IEnumerable<string> BrokenWords(FrameworkElement container)
    {
        return Visuals<TextBlock>(container)
            .Where(block => IsShown(block, container))
            .SelectMany(block =>
            {
                var right = block.TranslatePoint(new Point(), container).X + block.ActualWidth;
                var face = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
                return TextOf(block).Split([' ', '-', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                    .Where(word => right > container.ActualWidth + 0.5
                        || new FormattedText(word, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face,
                            block.FontSize, Brushes.Black, 1.0).Width > block.ActualWidth + 0.5);
            });
    }

    [Theory]
    [InlineData(320, 225)]
    [InlineData(367, 300)]
    [InlineData(640, 450)]
    [InlineData(720, 620)]
    [InlineData(780, 620)]
    [InlineData(1280, 720)]
    public void EveryWordInTheListAndItsHeadings_StaysWhole(double width, double height)
    {
        var (cells, broken) = Layout(new Size(width, height), VMs, (_, list) =>
        {
            var headings = Visuals<DataGridColumnHeader>(list).Where(heading => heading.Column?.Visibility == Visibility.Visible);
            var cells = ShownCells(list).ToList();
            return (cells.Count, cells.Concat<FrameworkElement>(headings).SelectMany(BrokenWords).ToList());
        });

        Assert.True(cells > 0, "The list showed no cells, so nothing was checked.");
        Assert.Empty(broken);
    }

    [Theory]
    [InlineData(320, 225)]
    [InlineData(367, 300)]
    public void ANarrowList_StacksEachVMsValuesInOneColumn(double width, double height)
    {
        var (columns, text) = Layout(new Size(width, height), VMs, (_, list) =>
            (Shown(list).Length, ShownCells(list)
                .SelectMany(cell => Visuals<TextBlock>(cell).Where(block => IsShown(block, cell)))
                .Select(TextOf).ToList()));

        Assert.Equal(1, columns);
        Assert.Contains("TestBox", text);
        Assert.Contains("State: Not built", text);
        Assert.Contains("Open findings: Not scanned yet", text);
        Assert.Contains("Last maintenance: No maintenance task", text);
        Assert.Contains("Could not read: Disks: access denied", text);
        Assert.Contains(text, line => line.Contains("Needs attention: last maintenance failed", StringComparison.Ordinal));
    }

    [Fact]
    public void AWideList_HasItsFourColumns_AlsoAfterBeingNarrow()
    {
        var headings = Layout(new Size(367, 300), VMs, (window, list) =>
        {
            Resize(window, new Size(1280, 720));
            return Shown(list).Select(column => column.Header).ToList();
        });

        Assert.Equal(["Name", "State", "Open findings", "Last maintenance"], headings);
    }

    /// <summary>A window is maximized first and made smaller later, so the columns shown must take the width over.</summary>
    [Theory]
    [InlineData(1280, 367)]
    [InlineData(367, 1280)]
    [InlineData(1280, 320)]
    public void AResizedList_IsFilledByTheColumnsItShows(double from, double to)
    {
        var (shown, room) = Layout(new Size(from, 620), VMs, (window, list) =>
        {
            Resize(window, new Size(to, 620));
            return (Shown(list).Sum(column => column.ActualWidth), Visuals<ScrollViewer>(list).First().ViewportWidth);
        });

        // The list keeps up to a scroll bar's width free.
        Assert.InRange(shown, room - 20, room);
    }

    [Fact]
    public void ANarrowRowsCell_ReadsEveryValue_AndHintsEveryKey()
    {
        var cells = Layout(new Size(367, 300), VMs, (_, list) => ShownCells(list)
            .Select(cell => (Row: (VMRowViewModel)cell.DataContext, Name: AutomationProperties.GetName(cell), Hint: AutomationProperties.GetHelpText(cell)))
            .ToList());

        Assert.NotEmpty(cells);
        Assert.All(cells, cell =>
        {
            Assert.Equal(cell.Row.CompactCellText, cell.Name);
            Assert.All(new[] { "Enter", "Alt+S", "Alt+L", "Page Down" }, key => Assert.Contains(key, cell.Hint));
            Assert.Equal(cell.Row.NeedsAttention, cell.Hint.Contains("F8", StringComparison.Ordinal));
        });
    }

    /// <summary>F8 and Shift+F8 put focus on the cell that says what needs attention.</summary>
    [Theory]
    [InlineData(367, 300)]
    [InlineData(1280, 720)]
    public void AJumpToAttention_GoesToAColumnThatIsShown_AndSaysWhy(double width, double height)
    {
        var shown = Layout(new Size(width, height), VMs, (window, _) =>
            (window.AttentionColumn.Visibility, window.AttentionColumn.Header));

        Assert.Equal(Visibility.Visible, shown.Visibility);
        Assert.Equal(width < 600 ? "VM" : "State", shown.Header);
    }

    [Fact]
    public void Copy_GivesTheSameValuesFromANarrowListAsFromAWideOne()
    {
        var wide = Copied(new Size(1280, 720));

        Assert.Equal(wide, Copied(new Size(367, 300)));
        Assert.Equal(4, wide[0].Count);
        Assert.Contains("Not scanned yet", wide[0]);
    }

    /// <summary>
    /// The values Ctrl+C copies for each row, a cell each. The list puts a tab
    /// between cells; the rows are asked of it as it asks itself, so the
    /// clipboard of whoever runs the tests is left alone.
    /// </summary>
    private static List<List<object>> Copied(Size size)
    {
        var raise = typeof(DataGrid).GetMethod("OnCopyingRowClipboardContent", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return Layout(size, VMs, (_, list) => list.Items.Cast<object>().Select(row =>
        {
            var args = new DataGridRowClipboardEventArgs(row, 0, list.Columns.Count - 1, false);
            args.ClipboardRowContent.AddRange(Shown(list)
                .Select(column => new DataGridClipboardCellContent(row, column, column.OnCopyingCellClipboardContent(row))));
            raise.Invoke(list, [args]);
            return args.ClipboardRowContent.Select(cell => cell.Content).ToList();
        }).ToList());
    }

    /// <summary>A stacked row can be taller than the list, so the list scrolls within a row, not only from row to row.</summary>
    [Fact]
    public void ARowTallerThanTheList_CanBeScrolledThrough()
    {
        var tall = VMs[1] with { Problems = [string.Join(' ', Enumerable.Repeat("Disks: access denied", 30))] };

        var scrollable = Layout(new Size(320, 225), [tall], (_, list) => Visuals<ScrollViewer>(list).First().ScrollableHeight);

        Assert.True(scrollable > 0, "The end of the row is out of reach.");
    }

    /// <summary>The top and bottom of the part of a row on screen, in the row's own units, after layout.</summary>
    private static (double Top, double Bottom) OnScreen(MainWindow window, DataGridRow row)
    {
        Resize(window, new Size(((FrameworkElement)window.Content).ActualWidth, ((FrameworkElement)window.Content).ActualHeight));
        // On screen is within both the window's scrolled view and the list's, under its column headings.
        var page = (ScrollViewer)window.FindName("Page");
        var list = Visuals<ScrollContentPresenter>((DependencyObject)window.FindName("List")).First();
        var listTop = list.TransformToAncestor(page).Transform(new Point()).Y;
        var top = row.TransformToAncestor(page).Transform(new Point()).Y;
        return (Math.Max(Math.Max(0, listTop) - top, 0),
            Math.Min(Math.Min(page.ViewportHeight, listTop + list.ActualHeight) - top, row.ActualHeight));
    }

    /// <summary>
    /// Page Down scrolls through a row taller than the list, a screenful at a
    /// time, until its end is on screen; only then does it go to the next
    /// row. Page Up goes back to its start (#579). The arrow keys still go
    /// from row to row, so Narrator reads a row on each press.
    /// </summary>
    [Theory]
    [InlineData(320, 225)]
    [InlineData(320, 900)]
    public void PageKeys_ScrollThroughARowTallerThanTheList(double width, double height)
    {
        var tall = VMs[1] with { Problems = [string.Join(' ', Enumerable.Repeat("Disks: access denied", 80))] };

        var (rowHeight, shown, back) =Layout(new Size(width, height), [tall, VMs[0]], (window, list) =>
        {
            var row = (DataGridRow)list.ItemContainerGenerator.ContainerFromIndex(0);
            row.BringIntoView(new Rect(0, 0, row.ActualWidth, 1));
            var shown = new List<(double Top, double Bottom)> { OnScreen(window, row) };
            for (var press = 0; press < 100 && window.PageThroughRow(row, down: true); press++)
            {
                shown.Add(OnScreen(window, row));
            }
            var back = new List<(double Top, double Bottom)> { OnScreen(window, row) };
            for (var press = 0; press < 100 && window.PageThroughRow(row, down: false); press++)
            {
                back.Add(OnScreen(window, row));
            }
            return (row.ActualHeight, shown, back);
        });

        Assert.True(shown.Count > 1, "Page Down did not scroll within the row.");
        Assert.All(shown.Zip(shown.Skip(1)), pair =>
        {
            Assert.True(pair.Second.Bottom > pair.First.Bottom, "Page Down did not move on through the row.");
            Assert.True(pair.Second.Top <= pair.First.Bottom + 0.5, "Page Down skipped part of the row.");
        });
        Assert.InRange(shown[^1].Bottom, rowHeight - 0.5, rowHeight);
        Assert.All(back.Zip(back.Skip(1)), pair =>
        {
            Assert.True(pair.Second.Top < pair.First.Top, "Page Up did not move back through the row.");
            Assert.True(pair.Second.Bottom >= pair.First.Top - 0.5, "Page Up skipped part of the row.");
        });
        Assert.InRange(back[^1].Top, 0, 0.5);
    }

    [Fact]
    public void PageKeys_GoFromRowToRow_WhenARowFits()
    {
        var scrolled = Layout(new Size(367, 900), VMs, (window, list) =>
            window.PageThroughRow((DataGridRow)list.ItemContainerGenerator.ContainerFromIndex(0), down: true));

        Assert.False(scrolled);
    }
}
