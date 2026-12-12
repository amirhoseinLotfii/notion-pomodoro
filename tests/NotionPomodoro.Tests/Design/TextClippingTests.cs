using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Regression tests for text clipping observed at 125 percent scaling.
/// Windows accessibility text scaling (125 percent) enlarges text metrics while
/// leaving layout DIP sizes unchanged, which is what cut off the sidebar brand
/// ("Notion Pomodc") and the Settings subtitle. Each test measures the real text
/// width at that scale against the width its container grants, parsed from the
/// actual XAML source, and requires a clipping guard (wrapping, or ellipsis plus
/// a tooltip) whenever the text does not fit.
/// </summary>
public sealed class TextClippingTests
{
    private const double TextScaleFactor = 1.25;

    [Fact]
    public void Simulated_SidebarBrandText_DoesNotClipAt125PercentScaling()
    {
        var xaml = ReadXaml("MainWindow.xaml");
        var brand = RequireElement(xaml, "shell.brand");

        var availableDip = SidebarBrandAvailableWidthDip(xaml);
        var textWidthDipAtScale = MeasureTextDipAtScale(
            text: Literal(brand, "Text"),
            fontSizeDip: OptionalNumber(brand, "FontSize") ?? 14,
            bold: HasAttribute(brand, "FontWeight", "Bold"));

        Assert.True(
            textWidthDipAtScale <= availableDip || HasClippingGuard(brand, "shell.brand"),
            $"'Notion Pomodoro' brand text measures {textWidthDipAtScale:F1} DIP at 125% text scaling " +
            $"but its sidebar column grants only {availableDip:F1} DIP, " +
            "and the shell.brand TextBlock has no TextWrapping/TextTrimming+ToolTip guard (observed as 'Notion Pomodc' clipping).");
    }

    [Fact]
    public void Simulated_SettingsSubtitleText_DoesNotClipAt125PercentScaling()
    {
        var xaml = ReadXaml("SettingsWindow.xaml");
        var subtitle = RequireElement(xaml, "settings.subtitle");

        var availableDip = SettingsSubtitleAvailableWidthDip(xaml);
        var textWidthDipAtScale = MeasureTextDipAtScale(
            text: Literal(subtitle, "Text"),
            fontSizeDip: OptionalNumber(subtitle, "FontSize") ?? 14,
            bold: HasAttribute(subtitle, "FontWeight", "Bold"));

        Assert.True(
            textWidthDipAtScale <= availableDip || HasClippingGuard(subtitle, "settings.subtitle"),
            $"Settings subtitle measures {textWidthDipAtScale:F1} DIP at 125% text scaling " +
            $"but the header row grants only {availableDip:F1} DIP next to the Language picker, " +
            "and the settings.subtitle TextBlock has no TextWrapping/TextTrimming+ToolTip guard.");
    }

    // --- helpers ---------------------------------------------------------

    private static string ReadXaml(string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "NotionPomodoro.csproj")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var path = Path.Combine(directory!.FullName, fileName);
        Assert.True(File.Exists(path), $"XAML source not found: {path}");
        return File.ReadAllText(path);
    }

    private static string RequireElement(string xaml, string uid)
    {
        // Captures the full element tag containing Uid="<uid>" (self-closing or not).
        var match = Regex.Match(
            xaml,
            $@"<[A-Za-z]+\b[^>]*\bUid=""{Regex.Escape(uid)}""[^>]*?/?>",
            RegexOptions.Singleline);
        Assert.True(match.Success, $"Element with Uid '{uid}' was not found in the XAML source.");
        return match.Value;
    }

    private static string Literal(string element, string attribute) =>
        Regex.Match(element, $@"\b{attribute}=""(?<value>[^""]*)""").Groups["value"].Value;

    private static double? OptionalNumber(string element, string attribute)
    {
        var raw = Literal(element, attribute);
        return double.TryParse(raw, out var value) ? value : null;
    }

    private static bool HasAttribute(string element, string attribute, string value) =>
        Regex.IsMatch(element, $@"\b{attribute}=""{Regex.Escape(value)}""");

    /// <summary>Wrapping always prevents clipping; otherwise ellipsis plus a tooltip is required.</summary>
    private static bool HasClippingGuard(string element, string uid)
    {
        if (HasAttribute(element, "TextWrapping", "Wrap")) return true;
        if (HasAttribute(element, "TextTrimming", "Ellipsis"))
        {
            var tooltip = Regex.Match(element, @"ToolTip=""(?<value>[^""]+)""");
            if (tooltip.Success && !string.IsNullOrWhiteSpace(tooltip.Groups["value"].Value)) return true;
        }

        return false;
    }

    /// <summary>
    /// Available width for the brand copy, parsed from the sidebar layout:
    /// sidebar column width minus sidebar padding, logo, brand margin and the toggle button.
    /// </summary>
    private static double SidebarBrandAvailableWidthDip(string xaml)
    {
        var sidebarWidth = RequireNumber(xaml, @"ShellSidebarColumn"" Width=""(\d+)");
        var sidebarPadding = RequireNumber(xaml, @"ShellSidebar""[^>]*Padding=""(\d+),\d+");
        var logoWidth = RequireNumber(xaml, @"ShellLogo""[^>]*Width=""(\d+)");
        var brandMargin = RequireNumber(xaml, @"ShellBrandCopy""[^>]*Margin=""(\d+),\d+,\d+,\d+");
        var toggleWidth = RequireNumber(xaml, @"SidebarToggleButton""[^>]*Width=""(\d+)");
        var toggleMargin = RequireNumber(xaml, @"SidebarToggleButton""[^>]*Margin=""(\d+),\d+,\d+,\d+");
        return sidebarWidth - 2 * sidebarPadding - logoWidth - brandMargin - toggleWidth - toggleMargin;
    }

    /// <summary>
    /// Available width for the settings subtitle: window width minus the outer grid margin,
    /// the header row margin, and the language column (picker width, its label and gaps).
    /// </summary>
    private static double SettingsSubtitleAvailableWidthDip(string xaml)
    {
        var windowWidth = RequireNumber(xaml, @"Width=""(\d+)"" Height=""");
        var outerMargin = RequireNumber(xaml, @"<Grid Margin=""(\d+)"">");
        var headerMargin = RequireNumber(xaml, @"<Grid Grid.Row=""0"" Margin=""(\d+),\d+,\d+,\d+""");
        var languageLabelWidth = MeasureTextDipAtScale("Language", 14, semiBold: true);
        var pickerWidth = RequireNumber(xaml, @"LanguagePicker""[^>]*Width=""(\d+)");
        // StackPanel Margin left=12, label right margin=8.
        return windowWidth - 2 * outerMargin - 2 * headerMargin - 12 - languageLabelWidth - 8 - pickerWidth;
    }

    private static double RequireNumber(string xaml, string pattern)
    {
        var match = Regex.Match(xaml, pattern);
        Assert.True(match.Success, $"XAML layout pattern '{pattern}' not found; the sidebar/header layout changed and this test needs updating.");
        Assert.True(double.TryParse(match.Groups[1].Value, out var value),
            $"XAML layout value for pattern '{pattern}' is not a number.");
        return value;
    }

    /// <summary>
    /// Text width in DIP under 125 percent text scaling: text metrics grow by the
    /// scale factor while the layout DIP size of containers does not.
    /// </summary>
    private static double MeasureTextDipAtScale(string text, double fontSizeDip, bool bold = false, bool semiBold = false)
    {
        return RunSta(() =>
        {
            var typeface = new Typeface(new FontFamily("Segoe UI"),
                FontStyles.Normal,
                bold ? FontWeights.Bold : semiBold ? FontWeights.SemiBold : FontWeights.Normal,
                FontStretches.Normal);
            var formatted = new FormattedText(
                text,
                System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSizeDip * TextScaleFactor,
                Brushes.Black,
                null,
                1.0);
            return Math.Ceiling(formatted.Width);
        });
    }

    private static T RunSta<T>(Func<T> func)
    {
        var result = default(T)!;
        var thread = new Thread(() => result = func());
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }
}
