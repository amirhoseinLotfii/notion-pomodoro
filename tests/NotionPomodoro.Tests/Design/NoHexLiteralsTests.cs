using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Components must never reference a hex color directly: no #RGB, #RRGGBB or
/// #AARRGGBB literal may appear in any .xaml or .cs file under src/ except
/// inside src/Design/Tokens (where the values are defined).
/// </summary>
public sealed partial class NoHexLiteralsTests
{
    private static string SrcRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "NotionPomodoro.csproj")))
        {
            directory = directory.Parent;
        }
        Assert.NotNull(directory);
        return Path.Combine(directory!.FullName, "src");
    }

    [Fact]
    public void NoHexColorLiterals_OutsideTokenDefinitions()
    {
        Assert.True(Directory.Exists(SrcRoot()), $"src/ directory not found: {SrcRoot()}");

        var tokensRoot = Path.Combine(SrcRoot(), "Design", "Tokens");
        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(SrcRoot(), "*", SearchOption.AllDirectories))
        {
            if (!file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) &&
                !file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (file.StartsWith(tokensRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (HexLiteralRegex().IsMatch(lines[i]))
                {
                    offenders.Add($"{Path.GetRelativePath(SrcRoot(), file)}:{i + 1}");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "Hex color literals outside src/Design/Tokens: " + string.Join(", ", offenders));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"#[0-9a-fA-F]{3}\b|#[0-9a-fA-F]{6}\b|#[0-9a-fA-F]{8}\b")]
    private static partial System.Text.RegularExpressions.Regex HexLiteralRegex();
}
