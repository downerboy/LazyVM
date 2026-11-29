using LazyVM.UI.ViewModels;

using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace LazyVM.UI.Wpf.Tests;

/// <summary>
/// A screen-reader name bound to text there is nothing of yet is empty, not a
/// binding error, which would hide real ones in the Debug output (#560).
/// </summary>
public sealed class ScreenReaderNameTests
{
    private sealed class Errors : TraceListener
    {
        public List<string> Messages { get; } = [];

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
            Messages.Add(message ?? string.Empty);
        }
    }

    /// <summary>The binding errors about a name while the window is built and laid out with nothing going on.</summary>
    private static List<string> NameErrors(Func<Window> create, Size size)
    {
        return WpfThread.Dispatcher.Invoke(() =>
        {
            var errors = new Errors();
            PresentationTraceSources.Refresh();
            var source = PresentationTraceSources.DataBindingSource;
            var level = source.Switch.Level;
            source.Switch.Level = SourceLevels.Error;
            source.Listeners.Add(errors);
            try
            {
                var window = create();
                var root = (FrameworkElement)window.Content;
                root.Measure(size);
                root.Arrange(new Rect(size));
                root.UpdateLayout();
                // Some bindings and the list's columns are done later, on the dispatcher.
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                root.UpdateLayout();
            }
            finally
            {
                source.Listeners.Remove(errors);
                source.Switch.Level = level;
            }
            return errors.Messages.Where(message => message.Contains("target property is 'Name'", StringComparison.Ordinal)).ToList();
        });
    }

    [Theory]
    [InlineData(367)]
    [InlineData(1280)]
    public void TheMainWindow_WithAVMThatNeedsNothing_HasNoNameErrors(double width)
    {
        var errors = NameErrors(() =>
        {
            var runners = new FakeRunners();
            var tools = new FakeToolWindows(runners);
            var model = new MainViewModel(runners.Dashboard, runners.Checks, runners.Help, tools, tools.Changes, TimeProvider.System);
            model.VMs.Add(new VMRowViewModel(Sample.VM()));
            return new MainWindow { DataContext = model };
        }, new Size(width, 720));

        Assert.Empty(errors);
    }

    [Fact]
    public void TheChecksWindow_WhileNothingRuns_HasNoNameErrors()
    {
        var errors = NameErrors(
            () => new ChecksWindow { DataContext = new ChecksViewModel(new FakeRunners().Checks, null, null, hostOnly: true) },
            new Size(720, 620));

        Assert.Empty(errors);
    }

    [Fact]
    public void TheBuildProgressWindow_BeforeThereIsAnythingToShow_HasNoNameErrors()
    {
        var errors = NameErrors(() =>
        {
            var runners = new FakeRunners();
            return new BuildProgressWindow
            {
                DataContext = new BuildProgressViewModel(runners.Dashboard, runners.Build, null, "DevBox", started: null, TimeProvider.System),
            };
        }, new Size(720, 620));

        Assert.Empty(errors);
    }
}
