using System.Xml.Linq;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// WCAG 2.1 contrast for the token palette, computed here with the WCAG
/// relative-luminance formula (never hard-coded). Text pairs need at least
/// 4.5:1; UI component and focus-ring pairs need at least 3.0:1.
/// </summary>
public sealed class ContrastTests
{
    private const double TextMinimum = 4.5;
    private const double UiMinimum = 3.0;

    private static (Dictionary<string, string> Light, Dictionary<string, string> Dark) ReadTokenColors()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "NotionPomodoro.csproj")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        var tokens = Path.Combine(directory!.FullName, "src", "Design", "Tokens");

        var light = ReadBrushes(Path.Combine(tokens, "Color.Light.xaml"));
        var dark = ReadBrushes(Path.Combine(tokens, "Color.Dark.xaml"));
        return (light, dark);
    }

    private static Dictionary<string, string> ReadBrushes(string path)
    {
        Assert.True(File.Exists(path), $"Token file not found: {path}");
        var document = XDocument.Load(path);
        return document.Descendants()
            .Where(e => e.Name.LocalName == "SolidColorBrush")
            .Select(e => new
            {
                Key = e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value,
                Color = e.Attribute("Color")?.Value
            })
            .Where(x => x.Key is not null && x.Color is not null)
            .ToDictionary(x => x.Key!, x => x.Color!);
    }

    private static double RelativeLuminance(string hex)
    {
        var value = hex.TrimStart('#');
        if (value.Length == 8) value = value[2..]; // ignore alpha
        double Channel(int i)
        {
            var component = Convert.ToInt32(value.Substring(i, 2), 16) / 255.0;
            return component <= 0.03928 ? component / 12.92 : Math.Pow((component + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(0) + 0.7152 * Channel(2) + 0.0722 * Channel(4);
    }

    private static double ContrastRatio(string foreground, string background)
    {
        var l1 = RelativeLuminance(foreground);
        var l2 = RelativeLuminance(background);
        var (hi, lo) = l1 >= l2 ? (l1, l2) : (l2, l1);
        return (hi + 0.05) / (lo + 0.05);
    }

    private static void AssertPairs(
        Dictionary<string, string> brushes,
        (string Foreground, string Background, double Minimum, string Label)[] pairs,
        string theme)
    {
        var failures = new List<string>();
        foreach (var (foreground, background, minimum, label) in pairs)
        {
            if (!brushes.TryGetValue(foreground, out var fg) || !brushes.TryGetValue(background, out var bg))
            {
                failures.Add($"{label}: missing token ({foreground} / {background})");
                continue;
            }

            var ratio = ContrastRatio(fg, bg);
            if (ratio < minimum)
            {
                failures.Add($"{label}: {ratio:F2}:1 < {minimum}:1 ({fg} on {bg})");
            }
        }

        Assert.True(failures.Count == 0,
            $"Contrast failures in the {theme} theme: " + string.Join("; ", failures));
    }

    [Fact]
    public void LightTheme_MeetsWcagContrast()
    {
        var (light, _) = ReadTokenColors();
        AssertPairs(light, new[]
        {
            ("Brush.Text.Primary", "Brush.Surface.Canvas", TextMinimum, "Text.Primary on Canvas"),
            ("Brush.Text.Primary", "Brush.Surface.Default", TextMinimum, "Text.Primary on Default"),
            ("Brush.Text.Primary", "Brush.Surface.Muted", TextMinimum, "Text.Primary on Muted"),
            ("Brush.Text.Secondary", "Brush.Surface.Canvas", TextMinimum, "Text.Secondary on Canvas"),
            ("Brush.Text.Secondary", "Brush.Surface.Default", TextMinimum, "Text.Secondary on Default"),
            ("Brush.Text.Secondary", "Brush.Surface.Muted", TextMinimum, "Text.Secondary on Muted"),
            ("Brush.Text.OnAction", "Brush.Action.Primary", TextMinimum, "Text.OnAction on Action.Primary"),
            ("Brush.Warning.Text", "Brush.Warning.Surface", TextMinimum, "Warning.Text on Warning.Surface"),
            ("Brush.Action.Primary", "Brush.Surface.Default", UiMinimum, "Action.Primary on Default"),
            ("Brush.Focus.Ring", "Brush.Surface.Default", UiMinimum, "Focus.Ring on Default"),
            ("Brush.Status.Success", "Brush.Surface.Default", UiMinimum, "Status.Success on Default"),
            ("Brush.Status.Warning", "Brush.Surface.Default", UiMinimum, "Status.Warning on Default"),
            ("Brush.Status.Error", "Brush.Surface.Default", UiMinimum, "Status.Error on Default"),
            ("Brush.Status.Info", "Brush.Surface.Default", UiMinimum, "Status.Info on Default")
        }, "light");
    }

    [Fact]
    public void DarkTheme_MeetsWcagContrast()
    {
        var (_, dark) = ReadTokenColors();
        AssertPairs(dark, new[]
        {
            ("Brush.Text.Primary", "Brush.Surface.Canvas", TextMinimum, "Text.Primary on Canvas"),
            ("Brush.Text.Primary", "Brush.Surface.Default", TextMinimum, "Text.Primary on Default"),
            ("Brush.Text.Primary", "Brush.Surface.Muted", TextMinimum, "Text.Primary on Muted"),
            ("Brush.Text.Secondary", "Brush.Surface.Canvas", TextMinimum, "Text.Secondary on Canvas"),
            ("Brush.Text.Secondary", "Brush.Surface.Default", TextMinimum, "Text.Secondary on Default"),
            ("Brush.Text.Secondary", "Brush.Surface.Muted", TextMinimum, "Text.Secondary on Muted"),
            ("Brush.Text.OnAction", "Brush.Action.Primary", TextMinimum, "Text.OnAction on Action.Primary"),
            ("Brush.Warning.Text", "Brush.Warning.Surface", TextMinimum, "Warning.Text on Warning.Surface"),
            ("Brush.Action.Primary", "Brush.Surface.Default", UiMinimum, "Action.Primary on Default"),
            ("Brush.Focus.Ring", "Brush.Surface.Default", UiMinimum, "Focus.Ring on Default"),
            ("Brush.Status.Success", "Brush.Surface.Default", UiMinimum, "Status.Success on Default"),
            ("Brush.Status.Warning", "Brush.Surface.Default", UiMinimum, "Status.Warning on Default"),
            ("Brush.Status.Error", "Brush.Surface.Default", UiMinimum, "Status.Error on Default"),
            ("Brush.Status.Info", "Brush.Surface.Default", UiMinimum, "Status.Info on Default")
        }, "dark");
    }

    [Fact]
    public void HexParsing_UsesWcagFormula()
    {
        // Known reference: pure black on pure white is exactly 21:1.
        Assert.Equal(21.0, ContrastRatio("#000000", "#FFFFFF"), precision: 1);
        // White on #4F6BED must be at or above the 4.5:1 text minimum.
        Assert.True(ContrastRatio("#FFFFFF", "#4F6BED") >= 4.5,
            $"White on #4F6BED is {ContrastRatio("#FFFFFF", "#4F6BED"):F2}:1");
    }
}
