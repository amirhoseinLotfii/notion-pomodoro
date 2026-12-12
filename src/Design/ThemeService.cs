using System.Windows;

namespace NotionPomodoro.Design;

public enum AppTheme
{
    System,
    Light,
    Dark
}

public enum EffectiveTheme
{
    Light,
    Dark
}

/// <summary>
/// Switches the merged theme dictionaries at runtime and raises ThemeChanged.
/// The System preference resolves through the injected OS dark-mode probe.
/// The target dictionary is injected so the service is testable without
/// touching Application.Current.
/// </summary>
public sealed class ThemeService
{
    private const string ThemeSourcePrefix = "pack://application:,,,/NotionPomodoro;component/src/Design/Themes/";

    private readonly ResourceDictionary _target;
    private readonly Func<bool> _isSystemDark;

    public ThemeService(ResourceDictionary target, Func<bool> isSystemDark)
    {
        _target = target;
        _isSystemDark = isSystemDark;
        Preference = AppTheme.System;
        Current = Resolve(Preference, _isSystemDark());
    }

    public AppTheme Preference { get; set; }

    public EffectiveTheme Current { get; private set; }

    public event Action<EffectiveTheme>? ThemeChanged;

    public static EffectiveTheme Resolve(AppTheme preference, bool isSystemDark) => preference switch
    {
        AppTheme.Light => EffectiveTheme.Light,
        AppTheme.Dark => EffectiveTheme.Dark,
        _ => isSystemDark ? EffectiveTheme.Dark : EffectiveTheme.Light
    };

    /// <summary>Applies the current preference, swapping the merged theme dictionary.</summary>
    public void Apply()
    {
        var effective = Resolve(Preference, _isSystemDark());
        var previous = Current;
        Current = effective;

        for (var i = _target.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            var source = _target.MergedDictionaries[i].Source?.OriginalString;
            if (source is not null && source.Contains("/src/Design/Themes/Theme.", StringComparison.Ordinal))
            {
                _target.MergedDictionaries.RemoveAt(i);
            }
        }

        var themeFile = effective == EffectiveTheme.Dark ? "Theme.Dark.xaml" : "Theme.Light.xaml";
        _target.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri(ThemeSourcePrefix + themeFile, UriKind.Absolute)
        });

        if (previous != effective)
        {
            ThemeChanged?.Invoke(effective);
        }
    }
}
