namespace Helm.Sdk.Data;

/// <summary>The tool's settings on this device (JSON files Helm keeps for the tool; not synced).</summary>
public interface IToolSettings
{
    /// <summary>The store called <paramref name="name"/> (letters, digits, '-'); the same instance for the same name.</summary>
    IToolSettingsStore<T> Get<T>(string name) where T : class, new();
}

public interface IToolSettingsStore<T> where T : class, new()
{
    /// <summary>The saved value (a new <typeparamref name="T"/> until something is saved).</summary>
    T Current { get; }

    /// <summary>Changes <see cref="Current"/> and saves it.</summary>
    void Update(Action<T> change);

    event EventHandler<T>? Changed;
}
