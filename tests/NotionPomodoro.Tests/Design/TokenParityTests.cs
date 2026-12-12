using System.Xml.Linq;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Token system invariants: every semantic color key exists in BOTH
/// Color.Light.xaml and Color.Dark.xaml with the same key set, and the
/// theme dictionaries merge exactly the shared token files.
/// </summary>
public sealed class TokenParityTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "NotionPomodoro.csproj")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        return directory!.FullName;
    }

    private static string ReadDesignFile(params string[] parts)
    {
        var path = Path.Combine(new[] { RepoRoot(), "src", "Design" }.Concat(parts).ToArray());
        Assert.True(File.Exists(path), $"Design token file not found: {path}");
        return File.ReadAllText(path);
    }

    private static HashSet<string> ResourceKeys(string xaml)
    {
        var document = XDocument.Parse(xaml);
        return document.Descendants()
            .Where(e => e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml")) is not null)
            .Select(e => e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))!.Value)
            .ToHashSet();
    }

    [Fact]
    public void ColorLight_And_ColorDark_Exist()
    {
        ReadDesignFile("Tokens", "Color.Light.xaml");
        ReadDesignFile("Tokens", "Color.Dark.xaml");
    }

    [Fact]
    public void SemanticColorKeys_AreIdenticalInBothThemes()
    {
        var light = ResourceKeys(ReadDesignFile("Tokens", "Color.Light.xaml"));
        var dark = ResourceKeys(ReadDesignFile("Tokens", "Color.Dark.xaml"));

        var expected = new HashSet<string>
        {
            // Surface
            "Brush.Surface.Canvas", "Brush.Surface.Default", "Brush.Surface.Muted", "Brush.Surface.Overlay",
            // Text
            "Brush.Text.Primary", "Brush.Text.Secondary", "Brush.Text.OnAction", "Brush.Text.Disabled",
            // Border
            "Brush.Border.Subtle", "Brush.Border.Strong",
            // Action
            "Brush.Action.Primary", "Brush.Action.PrimaryHover", "Brush.Action.PrimaryPressed", "Brush.Action.PrimaryDisabled",
            // Focus
            "Brush.Focus.Ring",
            // Status
            "Brush.Status.Success", "Brush.Status.Warning", "Brush.Status.Error", "Brush.Status.Info",
            // Live-mode warning accent
            "Brush.Warning.Surface", "Brush.Warning.Text"
        };

        var missingInLight = expected.Except(light).OrderBy(k => k).ToList();
        var missingInDark = expected.Except(dark).OrderBy(k => k).ToList();
        Assert.True(missingInLight.Count == 0, "Missing in Color.Light.xaml: " + string.Join(", ", missingInLight));
        Assert.True(missingInDark.Count == 0, "Missing in Color.Dark.xaml: " + string.Join(", ", missingInDark));

        var onlyInLight = light.Except(dark).OrderBy(k => k).ToList();
        var onlyInDark = dark.Except(light).OrderBy(k => k).ToList();
        Assert.True(onlyInLight.Count == 0, "Keys only in Color.Light.xaml: " + string.Join(", ", onlyInLight));
        Assert.True(onlyInDark.Count == 0, "Keys only in Color.Dark.xaml: " + string.Join(", ", onlyInDark));
    }

    [Fact]
    public void SharedTokenFiles_Exist()
    {
        ReadDesignFile("Tokens", "Typography.xaml");
        ReadDesignFile("Tokens", "Spacing.xaml");
        ReadDesignFile("Tokens", "Radius.xaml");
        ReadDesignFile("Tokens", "Motion.xaml");
    }

    [Theory]
    [InlineData("Theme.Light.xaml", "Color.Light.xaml")]
    [InlineData("Theme.Dark.xaml", "Color.Dark.xaml")]
    public void ThemeDictionaries_MergeColorAndSharedTokens(string themeFile, string colorFile)
    {
        var xaml = ReadDesignFile("Themes", themeFile);
        Assert.Contains(colorFile, xaml);
        Assert.Contains("Typography.xaml", xaml);
        Assert.Contains("Spacing.xaml", xaml);
        Assert.Contains("Radius.xaml", xaml);
        Assert.Contains("Motion.xaml", xaml);
    }

    [Fact]
    public void RadiusTokens_ExistWithExpectedValues()
    {
        var xaml = ReadDesignFile("Tokens", "Radius.xaml");
        Assert.Contains("Radius4", xaml);
        Assert.Contains("Radius8", xaml);
        Assert.Contains("Radius12", xaml);
        Assert.Contains("Radius999", xaml);
    }

    [Fact]
    public void SpacingTokens_ExistOnFourPointScale()
    {
        var xaml = ReadDesignFile("Tokens", "Spacing.xaml");
        foreach (var key in new[] { "Space2", "Space4", "Space8", "Space12", "Space16", "Space24", "Space32" })
        {
            Assert.Contains(key, xaml);
        }
    }

    [Fact]
    public void TypographyTokens_Exist()
    {
        var xaml = ReadDesignFile("Tokens", "Typography.xaml");
        foreach (var key in new[]
                 {
                     "Typography.Size.Caption", "Typography.Size.Body", "Typography.Size.BodyLarge",
                     "Typography.Size.Title", "Typography.Size.Display"
                 })
        {
            Assert.Contains(key, xaml);
        }
    }
}
