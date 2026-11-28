using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Xml.Linq;

namespace LazyVM.UI.Wpf.Tests;

/// <summary>
/// The Close and Back buttons, the main window's button places, the keyboard
/// shortcuts, the hints and the icon (#555).
/// </summary>
public sealed class HeaderAndShortcutTests
{
    private static readonly XNamespace _Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static string WpfFolder
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "LazyVM.UI.Wpf", "Themes")))
            {
                folder = folder.Parent;
            }
            return Path.Combine(folder?.FullName ?? throw new DirectoryNotFoundException("LazyVM.UI.Wpf"), "LazyVM.UI.Wpf");
        }
    }

    private static XDocument Load(string file) => XDocument.Load(Path.Combine(WpfFolder, file));

    private static XDocument Main => Load("MainWindow.xaml");

    /// <summary>The windows that are not pop-ups asking a question: each has its own way back.</summary>
    public static TheoryData<string> ChildWindows => new(
        "VMWindow.xaml", "ChecksWindow.xaml", "LogWindow.xaml", "BuildWindow.xaml", "BuildProgressWindow.xaml",
        "RestoreWindow.xaml", "RecoveryKeysWindow.xaml", "PasswordWindow.xaml", "SecurityFindingsWindow.xaml");

    private static string? Content(XElement button) => (string?)button.Attribute("Content");

    private static List<string?> ButtonsOf(XDocument window) =>
        window.Descendants(_Presentation + "Button").Select(Content).ToList();

    private static XElement Button(XDocument window, string content) =>
        window.Descendants(_Presentation + "Button").Single(button => Content(button) == content);

    private static string? Hint(XElement element) =>
        element.Attributes().FirstOrDefault(a => a.Name.LocalName == "Hint.Text")?.Value;

    [Theory]
    [MemberData(nameof(ChildWindows))]
    public void AChildWindow_StartsWithABackButtonThatClosesIt(string file)
    {
        var first = Load(file).Descendants(_Presentation + "Button").First();

        Assert.Equal("Back", Content(first));
        Assert.Equal("Close", (string?)first.Attribute("Command"));
        Assert.Contains("(Escape)", Hint(first));
    }

    [Theory]
    [MemberData(nameof(ChildWindows))]
    public void AChildWindow_HasNoSecondCloseButton(string file)
    {
        Assert.DoesNotContain("Close", ButtonsOf(Load(file)));
    }

    [Fact]
    public void TheMainWindow_StartsWithACloseButton()
    {
        var first = Main.Descendants(_Presentation + "Button").First();

        Assert.Equal("Close", Content(first));
        Assert.Equal("Close", (string?)first.Attribute("Command"));
        Assert.Contains("(Alt+F4)", Hint(first));
    }

    /// <summary>Tab order is the order in the XAML: the header, the list, then the buttons under the list.</summary>
    [Fact]
    public void TheMainWindow_TabsThroughTheHeader_TheList_ThenTheButtonsUnderIt()
    {
        var order = Main.Descendants()
            .Where(e => e.Name == _Presentation + "Button" || e.Name == _Presentation + "DataGrid")
            .Select(e => Content(e) ?? e.Name.LocalName)
            .ToList();

        Assert.Equal(["Close", "Refresh", "Cancel refresh", "_Checks", "Help", "DataGrid", "Build progress", "Build _new VM"], order);
    }

    [Theory]
    [InlineData("F5", null, "RefreshCommand")]
    [InlineData("F1", null, "HelpCommand")]
    [InlineData("F8", null, "NextAttentionCommand")]
    [InlineData("F8", "Shift", "PreviousAttentionCommand")]
    [InlineData("S", "Alt", "SecurityFindingsCommand")]
    [InlineData("L", "Alt", "LogCommand")]
    public void TheMainWindow_HasItsShortcut(string key, string? modifiers, string command)
    {
        var binding = Assert.Single(Main.Descendants(_Presentation + "KeyBinding"),
            k => (string?)k.Attribute("Key") == key && (string?)k.Attribute("Modifiers") == modifiers);

        Assert.Equal($"{{Binding {command}}}", (string?)binding.Attribute("Command"));
    }

    [Theory]
    [InlineData("Build _new VM", "(Alt+N)")]
    [InlineData("Refresh", "(F5)")]
    [InlineData("_Checks", "(Alt+C)")]
    [InlineData("Help", "(F1)")]
    public void AMainWindowButton_HasAHintNamingItsShortcut(string button, string shortcut)
    {
        Assert.Contains(shortcut, Hint(Button(Main, button)));
    }

    [Theory]
    [InlineData("Enter ")]
    [InlineData("F8 and Shift+F8")]
    [InlineData("Alt+S ")]
    [InlineData("Alt+L ")]
    public void TheListOfVMs_HasAHintNamingItsShortcut(string shortcut)
    {
        var hints = Main.Descendants(_Presentation + "Setter")
            .Where(setter => ((string?)setter.Attribute("Property"))?.EndsWith("Hint.Text", StringComparison.Ordinal) == true)
            .Select(setter => (string?)setter.Attribute("Value") ?? "");

        Assert.Contains(hints, hint => hint.Contains(shortcut, StringComparison.Ordinal));
    }

    /// <summary>One text serves the pointer, as a tooltip, and a screen reader, as help text.</summary>
    [Fact]
    public void AHint_IsTheToolTipAndTheHelpText()
    {
        var (tip, help, cleared) = WpfThread.Dispatcher.Invoke(() =>
        {
            var button = new Button();
            LazyVM.UI.Wpf.Hint.SetText(button, "Opens it (F1)");
            var shown = (button.ToolTip as TextBlock)?.Text;
            var read = AutomationProperties.GetHelpText(button);
            LazyVM.UI.Wpf.Hint.SetText(button, null);
            return (shown, read, button.ToolTip is null && AutomationProperties.GetHelpText(button) == "");
        });

        Assert.Equal("Opens it (F1)", tip);
        Assert.Equal("Opens it (F1)", help);
        Assert.True(cleared, "A hint taken away leaves its tooltip or help text behind.");
    }

    /// <summary>Windows' own tooltip is small, light text on white in every theme.</summary>
    [Fact]
    public void AToolTip_IsBoldFullSizeTextInTheThemesColors()
    {
        var (weight, size, ink, card) = WpfThread.Dispatcher.Invoke(() =>
        {
            var tip = new ToolTip { Style = Application.Current.TryFindResource(typeof(ToolTip)) as Style };
            return (tip.FontWeight, tip.FontSize,
                    ReferenceEquals(tip.Foreground, Application.Current.FindResource("LvInk")),
                    ReferenceEquals(tip.Background, Application.Current.FindResource("LvCard")));
        });

        Assert.Equal(FontWeights.Bold, weight);
        Assert.True(size >= 16, $"The tooltip's text is {size}, smaller than the windows' text.");
        Assert.True(ink, "The tooltip's text is not the theme's ink.");
        Assert.True(card, "The tooltip is not on the theme's card color.");
    }

    [Fact]
    public void TheApp_HasAnIcon()
    {
        var icon = XDocument.Load(Path.Combine(WpfFolder, "LazyVM.UI.Wpf.csproj"))
            .Descendants("ApplicationIcon").SingleOrDefault()?.Value;

        Assert.NotNull(icon);
        Assert.True(File.Exists(Path.Combine(WpfFolder, icon)), icon + " is missing.");
    }
}
