using System.Xml.Linq;

namespace LazyVM.UI.Wpf.Tests;

/// <summary>
/// The automated part of the accessibility pass (docs/Dashboard.md section 7, issue #502).
/// They read the XAML as text, so they need no window and no screen reader.
/// What a person has to hear or see is checked by hand and recorded in ACCESSIBILITY.md.
/// </summary>
public sealed class AccessibilityXamlTests
{
    private static readonly XNamespace _Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace _Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] _NAME_NEEDED = ["TextBox", "PasswordBox", "ComboBox", "ListBox", "ListView", "DataGrid", "CheckBox", "RadioButton"];

    private static readonly string[] _FOCUS_RINGS = ["LvFocus", "LvFocusContrast"];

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

    private static XDocument Load(string relativePath) => XDocument.Load(Path.Combine(WpfFolder, relativePath));

    public static IEnumerable<object[]> Windows =>
        Directory.GetFiles(WpfFolder, "*Window.xaml").Select(path => new object[] { Path.GetFileName(path) });

    public static IEnumerable<object[]> Themes =>
        Directory.GetFiles(Path.Combine(WpfFolder, "Themes"), "*.xaml")
            .Where(path => !path.EndsWith("Styles.xaml", StringComparison.Ordinal))
            .Select(path => new object[] { Path.GetFileName(path) });

    private static IEnumerable<string> BrushKeys(string theme) =>
        Load(Path.Combine("Themes", theme)).Descendants()
            .Select(element => (string?)element.Attribute(_Xaml + "Key"))
            .OfType<string>()
            .Order(StringComparer.Ordinal);

    private static bool HasName(XElement control, XDocument document) =>
        control.Attributes().Any(a => a.Name.LocalName is "AutomationProperties.Name" or "AutomationProperties.LabeledBy" && a.Value.Length > 0)
        || control.Attribute("Header") is not null
        || IsLabelTarget(control, document);

    private static bool IsLabelTarget(XElement control, XDocument document)
    {
        var name = (string?)control.Attribute(_Xaml + "Name");
        return name is not null && document.Descendants(_Presentation + "Label")
            .Any(label => ((string?)label.Attribute("Target") ?? "").Contains("ElementName=" + name, StringComparison.Ordinal));
    }

    /// <summary>The window style carries what every window needs, such as opening inside the screen (#558).</summary>
    [Theory]
    [MemberData(nameof(Windows))]
    public void EveryWindow_UsesTheWindowStyle(string window)
    {
        var style = (string?)Load(window).Root?.Attribute("Style");

        Assert.Contains(style, new[] { "{StaticResource LvWindow}", "{StaticResource LvPopUp}" });
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void EveryInputControl_HasAName(string window)
    {
        var document = Load(window);

        var unnamed = document.Descendants()
            .Where(e => e.Name.Namespace == _Presentation && _NAME_NEEDED.Contains(e.Name.LocalName))
            .Where(e => !HasName(e, document))
            .Select(e => e.Name.LocalName + " " + e.ToString(SaveOptions.DisableFormatting)[..Math.Min(80, e.ToString(SaveOptions.DisableFormatting).Length)])
            .ToList();

        Assert.Empty(unnamed);
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void EveryButton_HasTextOrAName(string window)
    {
        var document = Load(window);

        var unnamed = document.Descendants(_Presentation + "Button")
            .Where(b => b.Attribute("Content") is null && !b.HasElements && string.IsNullOrWhiteSpace(b.Value))
            .Where(b => !HasName(b, document))
            .Select(b => b.ToString(SaveOptions.DisableFormatting))
            .ToList();

        Assert.Empty(unnamed);
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void TabOrder_FollowsTheLayout(string window)
    {
        // Tab order is the order in the XAML. An explicit TabIndex would move it away from the layout.
        var document = Load(window);

        Assert.DoesNotContain(document.Descendants().SelectMany(e => e.Attributes()), a => a.Name.LocalName == "TabIndex");
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void EveryWindowButTheMainOne_ClosesWithEscape(string window)
    {
        if (window == "MainWindow.xaml")
        {
            return;
        }

        // Either an Escape key binding, or a Cancel button, which Escape presses.
        var document = Load(window);
        var closesWithEscape = document.Descendants(_Presentation + "KeyBinding").Any(k => (string?)k.Attribute("Key") == "Escape")
            || document.Descendants(_Presentation + "Button").Any(b => (string?)b.Attribute("IsCancel") == "True");

        Assert.True(closesWithEscape, window + " does not close with Escape.");
    }

    [Theory]
    [MemberData(nameof(Windows))]
    public void Windows_UseThemeColorsOnly(string window)
    {
        var colored = Load(window).Descendants().SelectMany(e => e.Attributes())
            .Where(a => a.Name.LocalName is "Foreground" or "Background" or "BorderBrush" or "Fill" or "Stroke")
            .Where(a => !a.Value.StartsWith('{') && a.Value != "Transparent")
            .Select(a => a.Name.LocalName + "=" + a.Value)
            .ToList();

        Assert.Empty(colored);
    }

    [Fact]
    public void Styles_TakeTheirColorsFromTheThemeResources()
    {
        var colored = Load(Path.Combine("Themes", "Styles.xaml")).Descendants().SelectMany(e => e.Attributes())
            .Where(a => a.Name.LocalName is "Foreground" or "Background" or "BorderBrush" or "Fill" or "Stroke" or "Color")
            .Where(a => !a.Value.StartsWith('{') && a.Value != "Transparent")
            .Select(a => a.Name.LocalName + "=" + a.Value)
            .ToList();

        Assert.Empty(colored);
    }

    [Fact]
    public void Styles_UseOnlyThemeBrushesThatEveryThemeDefines()
    {
        var used = System.Text.RegularExpressions.Regex
            .Matches(File.ReadAllText(Path.Combine(WpfFolder, "Themes", "Styles.xaml")) + string.Concat(Directory.GetFiles(WpfFolder, "*.xaml").Select(File.ReadAllText)),
                     @"DynamicResource (Lv\w+)")
            .Select(m => m.Groups[1].Value)
            .Distinct();
        var defined = BrushKeys("Light.xaml").ToHashSet();
        var styles = Load(Path.Combine("Themes", "Styles.xaml")).Descendants()
            .Select(e => (string?)e.Attribute(_Xaml + "Key")).OfType<string>().ToHashSet();

        Assert.All(used, key => Assert.True(defined.Contains(key) || styles.Contains(key), key + " is not defined."));
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void EveryTheme_DefinesTheSameTokensAsLight(string theme)
    {
        Assert.Equal(BrushKeys("Light.xaml"), BrushKeys(theme));
    }

    /// <summary>
    /// The focus outline has two rings, so one of them stands out on every
    /// background it can land on, such as the header bar or a selected row:
    /// at least 3 to 1 (WCAG 1.4.11, #572). High Contrast takes the system colors.
    /// </summary>
    [Theory]
    [InlineData("Light.xaml")]
    [InlineData("Dark.xaml")]
    public void FocusOutline_StandsOutOnEveryBackground(string theme)
    {
        var colors = Load(Path.Combine("Themes", theme)).Descendants(_Presentation + "SolidColorBrush")
            .ToDictionary(b => (string)b.Attribute(_Xaml + "Key")!, b => (string)b.Attribute("Color")!);
        var rings = _FOCUS_RINGS.Where(colors.ContainsKey).Select(key => Luminance(colors[key])).ToList();
        string[] backgrounds = ["LvPage", "LvCard", "LvTint", "LvHeader", "LvSelection"];

        var faint = backgrounds
            .Where(background => !rings.Any(ring => Contrast(ring, Luminance(colors[background])) >= 3))
            .ToList();

        Assert.Empty(faint);
    }

    /// <summary>Both the outline around a control and the one on a list item's edge draw both rings (#572).</summary>
    [Theory]
    [InlineData("LvFocusVisual")]
    [InlineData("LvItemFocusVisual")]
    public void FocusOutline_DrawsBothRings(string style)
    {
        var strokes = Load(Path.Combine("Themes", "Styles.xaml")).Descendants(_Presentation + "Style")
            .Single(s => (string?)s.Attribute(_Xaml + "Key") == style)
            .Descendants(_Presentation + "Rectangle")
            .Select(r => (string?)r.Attribute("Stroke"))
            .ToList();

        Assert.All(_FOCUS_RINGS, ring => Assert.Contains($"{{DynamicResource {ring}}}", strokes));
    }

    private static double Contrast(double first, double second) =>
        (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);

    /// <summary>The relative luminance of a color written as #RRGGBB, as WCAG defines it.</summary>
    private static double Luminance(string color)
    {
        var channels = Convert.FromHexString(color[1..])
            .Select(value => value / 255.0)
            .Select(value => value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4))
            .ToArray();
        return (0.2126 * channels[0]) + (0.7152 * channels[1]) + (0.0722 * channels[2]);
    }

    [Fact]
    public void HighContrast_UsesSystemColorsOnly()
    {
        var custom = Load(Path.Combine("Themes", "HighContrast.xaml")).Descendants(_Presentation + "SolidColorBrush")
            .Where(b => !((string?)b.Attribute("Color") ?? "").Contains("SystemColors.", StringComparison.Ordinal))
            .Select(b => (string?)b.Attribute(_Xaml + "Key"))
            .ToList();

        Assert.Empty(custom);
    }
}
