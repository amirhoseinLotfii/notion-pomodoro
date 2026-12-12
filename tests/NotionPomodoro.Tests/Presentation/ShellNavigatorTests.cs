using NotionPomodoro.Presentation.Navigation;
using Xunit;

namespace NotionPomodoro.Tests.Presentation;

/// <summary>
/// The shell route state machine must be owned by Presentation/Navigation,
/// independent of MainWindow code-behind, so route changes preserve timer
/// state (the navigator carries no timer data at all).
/// </summary>
public sealed class ShellNavigatorTests
{
    [Fact]
    public void Navigate_NewRoute_ChangesCurrentAndRaisesRouteChanged()
    {
        var navigator = new ShellNavigator();
        var raised = new List<ShellRoute>();
        navigator.RouteChanged += raised.Add;

        var changed = navigator.Navigate(ShellRoute.Timer);

        Assert.True(changed);
        Assert.Equal(ShellRoute.Timer, navigator.Current);
        Assert.Equal(new[] { ShellRoute.Timer }, raised);
    }

    [Fact]
    public void Navigate_SameRoute_ReturnsFalseAndDoesNotRaise()
    {
        var navigator = new ShellNavigator();
        var raised = new List<ShellRoute>();
        navigator.RouteChanged += raised.Add;

        var changed = navigator.Navigate(navigator.Current);

        Assert.False(changed);
        Assert.Empty(raised);
    }

    [Fact]
    public void RouteForShortcut_MapsAltNumberRoutes()
    {
        Assert.Equal(ShellRoute.Today, ShellNavigator.RouteForShortcut(1));
        Assert.Equal(ShellRoute.Tasks, ShellNavigator.RouteForShortcut(2));
        Assert.Equal(ShellRoute.Timer, ShellNavigator.RouteForShortcut(3));
        Assert.Equal(ShellRoute.History, ShellNavigator.RouteForShortcut(4));
        Assert.Equal(ShellRoute.Setup, ShellNavigator.RouteForShortcut(5));
        Assert.Null(ShellNavigator.RouteForShortcut(6));
        Assert.Null(ShellNavigator.RouteForShortcut(0));
    }

    [Theory]
    [InlineData("Today", true)]
    [InlineData("Tasks", true)]
    [InlineData("History", true)]
    [InlineData("Timer", false)]
    [InlineData("Setup", false)]
    [InlineData("Settings", false)]
    public void IsWorkspaceDataRoute_CoversOnlyWorkspaceRoutes(string routeName, bool expected)
    {
        var route = Enum.Parse<ShellRoute>(routeName);
        Assert.Equal(expected, ShellNavigator.IsWorkspaceDataRoute(route));
    }
}
