using LazyVM.UI.ViewModels;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LazyVM.UI.Wpf.Tests;

/// <summary>
/// The windows at the size a 1280-wide screen leaves at 200% zoom (640 by 450
/// units; 400% leaves 320 by 225): nothing is squeezed out of sight, the title
/// stays on one line and what does not fit scrolls (docs/Dashboard.md section 7,
/// issue #502). They lay the window out without showing it.
/// </summary>
public sealed class ZoomLayoutTests
{
    private static Dispatcher Ui => WpfThread.Dispatcher;

    private static T Layout<T>(Window window, Size size, Func<FrameworkElement, T> read)
    {
        return Ui.Invoke(() =>
        {
            var root = (FrameworkElement)window.Content;
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            return read(root);
        });
    }

    private static IEnumerable<T> Visuals<T>(DependencyObject parent) where T : DependencyObject
    {
        return Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(parent))
            .Select(i => VisualTreeHelper.GetChild(parent, i))
            .SelectMany(child => (child is T match ? [match] : Enumerable.Empty<T>()).Concat(Visuals<T>(child)));
    }

    private static bool OnOneLine(FrameworkElement root, string text)
    {
        var title = Visuals<TextBlock>(root).First(block => block.Text == text);
        return title.ActualHeight < title.FontSize * 1.8;
    }

    private static VMViewModel VMViewModelOf(FakeRunners runners)
    {
        var tools = new FakeToolWindows(runners);
        return new VMViewModel(Sample.VM("Alpha"), tools, tools.Dialogs, runners.Build, runners.Removal, tools.Changes);
    }

    private static MainWindow MainWindowFor(FakeRunners runners)
    {
        return Ui.Invoke(() =>
        {
            var tools = new FakeToolWindows(runners);
            var model = new MainViewModel(runners.Dashboard, runners.Checks, runners.Help, tools, tools.Changes, TimeProvider.System);
            return new MainWindow { DataContext = model };
        });
    }

    [Theory]
    [InlineData(640, 450)]
    [InlineData(320, 225)]
    public void MainWindow_KeepsTitleOnOneLine(double width, double height)
    {
        var window = MainWindowFor(new FakeRunners());

        var oneLine = Layout(window, new Size(width, height), root => OnOneLine(root, "LazyVM"));

        Assert.True(oneLine, "The title breaks across lines because the buttons take its room.");
    }

    [Theory]
    [InlineData(640, 450)]
    [InlineData(320, 225)]
    public void MainWindow_LeavesRoomForTheListOfVMs(double width, double height)
    {
        var window = MainWindowFor(new FakeRunners());

        var listHeight = Layout(window, new Size(width, height),
            root => Visuals<DataGrid>(root).Single().ActualHeight);

        Assert.True(listHeight >= 150, $"The list of VMs is {listHeight:0} units high; the window should scroll instead.");
    }

    /// <summary>A button at the right end of the header, or under the list, is never pushed off the side (#555).</summary>
    [Theory]
    [InlineData(640, 450)]
    [InlineData(320, 225)]
    public void MainWindow_KeepsEveryButtonInsideItsWidth(double width, double height)
    {
        var window = MainWindowFor(new FakeRunners());

        var outside = Layout(window, new Size(width, height), root => Visuals<Button>(root)
            .Where(button => button.Content is string && button.Visibility == Visibility.Visible)
            .Where(button =>
            {
                var left = button.TranslatePoint(new Point(), root).X;
                return button.ActualWidth < 44 || left < 0 || left + button.ActualWidth > width;
            })
            .Select(button => (string)button.Content)
            .ToList());

        Assert.Empty(outside);
    }

    [Theory]
    [InlineData(640, 450)]
    [InlineData(320, 225)]
    public void VMWindow_KeepsTheNameOnOneLine(double width, double height)
    {
        var runner = new FakeRunners();
        var window = Ui.Invoke(() => new VMWindow { DataContext = VMViewModelOf(runner) });

        var oneLine = Layout(window, new Size(width, height), root => OnOneLine(root, "Alpha"));

        Assert.True(oneLine, "The name breaks across lines because the buttons take its room.");
    }

    [Theory]
    [InlineData(640, 450)]
    [InlineData(320, 225)]
    public void VMWindow_ScrollsWhatDoesNotFit(double width, double height)
    {
        var runner = new FakeRunners();
        var window = Ui.Invoke(() => new VMWindow { DataContext = VMViewModelOf(runner) });

        var scrolls = Layout(window, new Size(width, height),
            root => root is ScrollViewer { ScrollableHeight: > 0 });

        Assert.True(scrolls, "Part of the window is cut off and nothing scrolls to it.");
    }

    public static TheoryData<Type, double, double> ListWindows => SizesOf(
        typeof(BuildProgressWindow), typeof(BuildWindow), typeof(ChecksWindow), typeof(LogWindow),
        typeof(RecoveryKeysWindow), typeof(RemovalWindow), typeof(RestoreWindow), typeof(SecurityFindingsWindow));

    public static TheoryData<Type, double, double> Dialogs => SizesOf(
        typeof(PasswordWindow), typeof(QuestionWindow), typeof(ReasonWindow));

    private static TheoryData<Type, double, double> SizesOf(params Type[] windows)
    {
        var data = new TheoryData<Type, double, double>();
        foreach (var window in windows)
        {
            data.Add(window, 640, 450);
            data.Add(window, 320, 225);
        }
        return data;
    }

    private static Window Create(Type window)
    {
        return Ui.Invoke(() => (Window)Activator.CreateInstance(window)!);
    }

    /// <summary>A window made smaller to fit its screen keeps its list usable: the whole window scrolls (#558).</summary>
    [Theory]
    [MemberData(nameof(ListWindows))]
    public void AWindowWithAList_ScrollsInsteadOfSqueezingTheList(Type type, double width, double height)
    {
        var window = Create(type);

        var (scrolls, listHeight) = Layout(window, new Size(width, height), root =>
            (root is ScrollViewer { ScrollableHeight: > 0 }, Visuals<ListBox>(root).First(list => list.Name is "List" or "TemplateList").ActualHeight));

        Assert.True(scrolls, "Part of the window is cut off and nothing scrolls to it.");
        Assert.True(listHeight >= 150, $"The list is {listHeight:0} units high; the window should scroll instead.");
    }

    [Theory]
    [MemberData(nameof(Dialogs))]
    public void ADialog_ScrollsWhatDoesNotFit(Type type, double width, double height)
    {
        var window = Create(type);

        var scrolls = Layout(window, new Size(width, height),
            root => root is ScrollViewer { ComputedVerticalScrollBarVisibility: var bar } page
                && (page.ExtentHeight <= page.ViewportHeight || bar == Visibility.Visible));

        Assert.True(scrolls, "Part of the window can be cut off with nothing to scroll to it.");
    }

}
