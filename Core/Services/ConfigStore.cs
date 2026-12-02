using System.Text.Json;
using Kokiri_Save_Manager.Core.Logging;
using Kokiri_Save_Manager.Core.Models;

namespace Kokiri_Save_Manager.Core.Services;

/// <summary>Loads and saves the configuration (instances, settings) as JSON.</summary>
public sealed class ConfigStore
{
    private readonly string _path;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public ConfigStore(string? path = null)
    {
        _path = path ?? AppPaths.ConfigFile;
        Config = Load();
    }

    public AppConfig Config { get; private set; }

    public string BackupDirectory =>
        string.IsNullOrWhiteSpace(Config.BackupDirectory) ? AppPaths.DefaultBackupDirectory : Config.BackupDirectory;

    private AppConfig Load()
    {
        if (!File.Exists(_path))
        {
            Log.Debug("Config", $"No configuration at {_path} yet - starting with the defaults");
            return new AppConfig();
        }

        try
        {
            using var stream = File.OpenRead(_path);
            var config = JsonSerializer.Deserialize(stream, KokiriJsonContext.Default.AppConfig) ?? new AppConfig();
            Log.Debug("Config", $"Loaded {_path} ({stream.Length} bytes, version {config.Version})");
            return config;
        }
        catch (JsonException ex)
        {
            // Don't silently overwrite a broken config – move it aside instead.
            var aside = _path + $".broken-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Copy(_path, aside, overwrite: true);
            Log.Warning("Config", $"The configuration could not be read and was set aside as {aside}; starting with an empty one", ex);
            return new AppConfig();
        }
    }

    public async Task SaveAsync()
    {
        await _lock.WaitAsync();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // Write atomically: temp file first, then replace.
            var tmp = _path + ".tmp";
            await using (var stream = File.Create(tmp))
                await JsonSerializer.SerializeAsync(stream, Config, KokiriJsonContext.Default.AppConfig);
            File.Move(tmp, _path, overwrite: true);
            Log.Debug("Config", $"Saved {_path}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("Config", $"The configuration could not be saved to {_path}", ex);
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Restores every setting to its default; the instances are kept. Call <see cref="SaveAsync"/> afterwards.</summary>
    public void ResetSettings() => Config = new AppConfig { Instances = Config.Instances };

    public Task AddOrUpdateInstanceAsync(GameInstance instance)
    {
        var index = Config.Instances.FindIndex(i => i.Id == instance.Id);
        if (index >= 0)
            Config.Instances[index] = instance;
        else
            Config.Instances.Add(instance);
        return SaveAsync();
    }

    public Task RemoveInstancesAsync(IEnumerable<Guid> ids)
    {
        var set = ids.ToHashSet();
        Config.Instances.RemoveAll(i => set.Contains(i.Id));
        return SaveAsync();
    }
}
