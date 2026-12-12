using System.Xml.Linq;
using Xunit;

namespace NotionPomodoro.Tests.Design;

/// <summary>
/// Component library invariants: the component styles exist as
/// ResourceDictionaries under src/Design/Components, reference only semantic
/// tokens (no hex — enforced globally by NoHexLiteralsTests), keep the focus
/// visual (never FocusVisualStyle={x:Null}) and set the 36 px minimum
/// interactive height on interactive controls.
/// </summary>
public sealed class ComponentLibraryTests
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

    private static string ReadComponentsFile(string fileName)
    {
        var path = Path.Combine(RepoRoot(), "src", "Design", "Components", fileName);
        Assert.True(File.Exists(path), $"Component dictionary not found: {path}");
        return File.ReadAllText(path);
    }

    private static HashSet<string> StyleKeys(string xaml)
    {
        var document = XDocument.Parse(xaml);
        return document.Descendants()
            .Where(e => e.Name.LocalName == "Style")
            .Select(e => e.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value)
            .Where(k => k is not null)
            .Select(k => k!)
            .ToHashSet();
    }

    [Theory]
    [InlineData("Buttons.xaml", new[]
    {
        "Style.Button.Primary", "Style.Button.Secondary", "Style.Button.Subtle", "Style.Button.Danger",
        "Style.IconButton"
    })]
    [InlineData("Inputs.xaml", new[] { "Style.TextInput", "Style.Toggle" })]
    [InlineData("Cards.xaml", new[] { "Style.Card", "Style.SectionHeader" })]
    [InlineData("Badges.xaml", new[]
    {
        "Style.Badge.Interrupted", "Style.Badge.Completed", "Style.Badge.Running",
        "Style.Badge.Verified", "Style.Badge.Warning"
    })]
    [InlineData("Alerts.xaml", new[]
    {
        "Style.Alert.Info", "Style.Alert.Success", "Style.Alert.Warning", "Style.Alert.Error"
    })]
    [InlineData("NavItem.xaml", new[] { "Style.NavItem" })]
    [InlineData("SearchBox.xaml", new[] { "Style.SearchBox" })]
    [InlineData("FilterChip.xaml", new[] { "Style.FilterChip" })]
    [InlineData("EmptyState.xaml", new[]
    {
        "Style.EmptyState", "Style.EmptyState.Title", "Style.EmptyState.Description"
    })]
    [InlineData("SessionRow.xaml", new[]
    {
        "Style.SessionRow", "Style.SessionRow.Error", "Style.SessionRow.Pending",
        "Style.SessionRow.Title", "Style.SessionRow.Details"
    })]
    [InlineData("TaskRow.xaml", new[]
    {
        "Style.TaskRow", "Style.TaskRow.Title", "Style.TaskRow.Details"
    })]
    [InlineData("ProgressRing.xaml", new[] { "Style.ProgressRing" })]
    [InlineData("Dialog.xaml", new[]
    {
        "Style.Dialog.Overlay", "Style.Dialog.Surface", "Style.Dialog.Title",
        "Style.Dialog.Title.Error", "Style.Dialog.Message"
    })]
    [InlineData("ConnectionStatus.xaml", new[]
    {
        "Style.ConnectionStatus", "Style.ConnectionStatus.Warning", "Style.ConnectionStatus.Error",
        "Style.ConnectionStatus.Dot", "Style.ConnectionStatus.Label"
    })]
    public void ComponentStyles_Exist(string fileName, string[] expectedKeys)
    {
        var keys = StyleKeys(ReadComponentsFile(fileName));
        var missing = expectedKeys.Where(k => !keys.Contains(k)).ToList();
        Assert.True(missing.Count == 0, $"Missing styles in {fileName}: " + string.Join(", ", missing));
    }

    [Fact]
    public void InteractiveStyles_NeverRemoveTheFocusVisual()
    {
        foreach (var fileName in new[] { "Buttons.xaml", "Inputs.xaml", "NavItem.xaml", "FilterChip.xaml", "SearchBox.xaml" })
        {
            var xaml = ReadComponentsFile(fileName);
            Assert.DoesNotContain("FocusVisualStyle=\"{x:Null}\"", xaml);
        }
    }

    [Fact]
    public void InteractiveStyles_UseThe36PxMinimumTargetHeight()
    {
        foreach (var fileName in new[] { "Buttons.xaml", "Inputs.xaml", "NavItem.xaml", "FilterChip.xaml", "SearchBox.xaml" })
        {
            var xaml = ReadComponentsFile(fileName);
            Assert.Contains("Space.Target.MinHeight", xaml);
        }
    }
}
