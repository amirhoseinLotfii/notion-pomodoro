using System.Text.RegularExpressions;
using Xunit;

namespace NotionPomodoro.Tests.Architecture;

/// <summary>
/// Plain-text scan of using directives: Domain must not reference Infrastructure or
/// Presentation namespaces, and Application must not reference Infrastructure or
/// Presentation namespaces. Infrastructure implements Application abstractions;
/// Presentation depends on Application.
/// </summary>
public class DependencyDirectionTests
{
    private static readonly string[] ForbiddenForDomain =
    {
        "NotionPomodoro.Infrastructure",
        "NotionPomodoro.Presentation",
        "NotionPomodoro.Application"
    };

    private static readonly string[] ForbiddenForApplication =
    {
        "NotionPomodoro.Infrastructure",
        "NotionPomodoro.Presentation"
    };

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NotionPomodoro.csproj")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static List<string> UsingsOf(string folder)
    {
        var root = FindRepoRoot();
        var dir = Path.Combine(root, folder);
        Assert.True(Directory.Exists(dir), $"Expected folder to exist: {dir}");
        var usings = new List<string>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            foreach (var line in File.ReadLines(file))
            {
                var match = Regex.Match(line, @"^\s*using\s+([A-Za-z_][A-Za-z0-9_.]*)\s*;");
                if (match.Success)
                {
                    usings.Add($"{Path.GetFileName(file)}: {match.Groups[1].Value}");
                }
            }
        }
        return usings;
    }

    [Fact]
    public void Domain_DoesNotReferenceInfrastructurePresentationOrApplication()
    {
        var violations = UsingsOf("Domain")
            .Where(u => ForbiddenForDomain.Any(ns => u.Contains(ns, StringComparison.Ordinal)))
            .ToList();
        Assert.True(violations.Count == 0,
            "Domain must depend on nothing else in the repository. Violations: " + string.Join("; ", violations));
    }

    [Fact]
    public void Application_DoesNotReferenceInfrastructureOrPresentation()
    {
        var violations = UsingsOf("Application")
            .Where(u => ForbiddenForApplication.Any(ns => u.Contains(ns, StringComparison.Ordinal)))
            .ToList();
        Assert.True(violations.Count == 0,
            "Application must not reference Infrastructure or Presentation. Violations: " + string.Join("; ", violations));
    }
}
