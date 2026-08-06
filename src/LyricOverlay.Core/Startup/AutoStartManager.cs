namespace LyricOverlay.Core.Startup;

/// <summary>
/// Where the auto-start Run entry lives. The WPF layer provides the real
/// HKCU registry implementation; tests inject a fake.
/// </summary>
public interface IAutoStartStore
{
    /// <summary>Reads the command stored under <paramref name="name"/>, or null when absent.</summary>
    string? Read(string name);

    /// <summary>Writes (creating if needed) the Run value <paramref name="name"/> = <paramref name="command"/>.</summary>
    void Write(string name, string command);

    /// <summary>Removes the Run value; missing values are tolerated.</summary>
    void Remove(string name);
}

/// <summary>
/// Manages the per-user "Run at logon" registry entry (default off). Enabling writes
/// the current executable path under the given value name; disabling removes it.
/// </summary>
public sealed class AutoStartManager
{
    private readonly IAutoStartStore _store;
    private readonly Func<string> _commandProvider;

    public AutoStartManager(IAutoStartStore store, Func<string> commandProvider)
    {
        _store = store;
        _commandProvider = commandProvider;
    }

    /// <summary>Whether a Run entry currently exists under the given name.</summary>
    public bool IsEnabled(string name) => _store.Read(name) is not null;

    /// <summary>Writes or removes the Run entry according to <paramref name="enabled"/>.</summary>
    public void Apply(string name, bool enabled)
    {
        if (enabled)
        {
            _store.Write(name, _commandProvider());
        }
        else
        {
            _store.Remove(name);
        }
    }
}
