namespace NotionPomodoro.Presentation.Navigation;

/// <summary>
/// Owns the current shell route. Carries no timer or workspace data, so a
/// route change never affects timer persistence; MainWindow only swaps panel
/// visibility in response to <see cref="RouteChanged"/>.
/// </summary>
internal sealed class ShellNavigator
{    /// <summary>Routes reachable through the shell nav bar (Alt+number).</summary>
    public static readonly IReadOnlyList<ShellRoute> ShortcutOrder = new[]
    {
        ShellRoute.Today,
        ShellRoute.Tasks,
        ShellRoute.Timer,
        ShellRoute.History,
        ShellRoute.Setup,
    };

    public ShellRoute Current { get; private set; } = ShellRoute.Today;

    public event Action<ShellRoute>? RouteChanged;

    /// <summary>Moves to <paramref name="route"/>. Returns false (no event) when already there.</summary>
    public bool Navigate(ShellRoute route)
    {
        if (route == Current)
        {
            return false;
        }

        Current = route;
        RouteChanged?.Invoke(route);
        return true;
    }

    /// <summary>Alt+1..Alt+5 map to the shortcut routes; anything else is null.</summary>
    public static ShellRoute? RouteForShortcut(int number)
    {
        return number >= 1 && number <= ShortcutOrder.Count ? ShortcutOrder[number - 1] : null;
    }

    /// <summary>Routes that load workspace data and share the loading/error shell.</summary>
    public static bool IsWorkspaceDataRoute(ShellRoute route)
    {
        return route is ShellRoute.Today or ShellRoute.Tasks or ShellRoute.History;
    }
}
