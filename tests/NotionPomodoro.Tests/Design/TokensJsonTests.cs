using System.Text.Json;
using System.Xml.Linq;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// docs/design/tokens.json is the machine-readable export of the XAML token
/// files. This test regenerates the color section from the XAML in a helper
/// and compares it with the committed file, so the two can never drift.
/// </summary>
public sealed class TokensJsonTests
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

    /// <summary>Generates the color tokens (light+dark) from the XAML files.</summary>
    public static Dictionary<string, Dictionary<string, string>> GenerateColorTokensFromXaml()
    {
        var tokens = Path.Combine(RepoRoot(), "src", "Design", "Tokens");
        var result = new Dictionary<string, Dictionary<string, string>>();
        foreach (var (theme, file) in new[] { ("light", "Color.Light.xaml"), ("dark", "Color.Dark.xaml") })
        {
            var document = XDocument.Load(Path.Combine(tokens, file));
            var brushes = document.Descendants()
                .Where(e => e.Name.LocalName == "SolidColorBrush")
                .Select(e => new
                {
                    Key = e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value,
                    Color = e.Attribute("Color")?.Value
                })
                .Where(x => x.Key is not null && x.Color is not null)
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .ToDictionary(x => x.Key!, x => x.Color!);
            result[theme] = brushes;
        }

        return result;
    }

    [Fact]
    public void CommittedTokensJson_MatchesTheXamlTokenFiles()
    {
        var path = Path.Combine(RepoRoot(), "docs", "design", "tokens.json");
        Assert.True(File.Exists(path), $"tokens.json not found: {path}");

        using var committed = JsonDocument.Parse(File.ReadAllText(path));
        var committedColors = committed.RootElement.GetProperty("colors").EnumerateObject()
            .ToDictionary(t => t.Name, t => t.Value.EnumerateObject()
                .ToDictionary(b => b.Name, b => b.Value.GetString()!, StringComparer.Ordinal));

        var generated = GenerateColorTokensFromXaml();

        foreach (var theme in new[] { "light", "dark" })
        {
            Assert.True(committedColors.ContainsKey(theme), $"tokens.json is missing the '{theme}' theme");
            Assert.Equal(generated[theme], committedColors[theme]);
        }
    }
}
