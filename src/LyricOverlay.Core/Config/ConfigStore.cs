using System.Text.Json;

namespace LyricOverlay.Core.Config;

/// <summary>Outcome of <see cref="ConfigStore.Load"/>. <see cref="Error"/> is set when the file could not be used.</summary>
public sealed record ConfigLoadResult(AppConfig Config, string? Error = null, string? BackupPath = null);

/// <summary>
/// Loads and saves the v3 config file. Writes go to a temp file that atomically replaces the
/// original. A file that cannot be parsed is renamed to <c>config.corrupt-&lt;time&gt;.json</c>
/// and reported instead of being silently overwritten.
/// </summary>
public sealed class ConfigStore
{
    private readonly Func<DateTime> _clock;

    public ConfigStore(string path, Func<DateTime>? clock = null)
    {
        Path = path;
        _clock = clock ?? (() => DateTime.Now);
    }

    public string Path { get; }

    /// <summary>Loads the config. <paramref name="legacyReader"/> converts older file versions (see ConfigMigrator).</summary>
    public ConfigLoadResult Load(Func<string, AppConfig?>? legacyReader = null)
    {
        if (!File.Exists(Path))
        {
            return new ConfigLoadResult(DefaultConfig.Create());
        }

        string json;
        try
        {
            json = File.ReadAllText(Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Can't read it, so don't move it either; the next save may still fail loudly.
            return new ConfigLoadResult(DefaultConfig.Create(), $"无法读取配置文件：{e.Message}");
        }

        try
        {
            var config = ReadVersion(json) < AppConfig.CurrentVersion && legacyReader is not null
                ? legacyReader(json) ?? throw new JsonException("旧版配置无法转换")
                : ConfigSerializer.Deserialize(json);
            return new ConfigLoadResult(ConfigNormalizer.Normalize(config));
        }
        catch (JsonException e)
        {
            var backup = BackupCorrupt();
            var where = backup is null ? "" : $"，原文件已备份为 {System.IO.Path.GetFileName(backup)}";
            return new ConfigLoadResult(DefaultConfig.Create(), $"配置文件已损坏，已恢复默认配置{where}（{e.Message}）", backup);
        }
    }

    public void Save(AppConfig config) => WriteAtomic(Path, ConfigSerializer.Serialize(config));

    /// <summary>Reads the top-level <c>Version</c>; files without one are treated as v2 (or older).</summary>
    public static int ReadVersion(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("配置文件根节点不是对象");
        }

        foreach (var property in doc.RootElement.EnumerateObject())
        {
            if (string.Equals(property.Name, "Version", StringComparison.OrdinalIgnoreCase)
                && property.Value.TryGetInt32(out var version))
            {
                return version;
            }
        }

        return 2;
    }

    /// <summary>Writes <paramref name="content"/> to a sibling temp file, then swaps it in.</summary>
    public static void WriteAtomic(string path, string content)
    {
        var directory = System.IO.Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(content);
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(path))
        {
            File.Replace(temp, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(temp, path);
        }
    }

    private string? BackupCorrupt()
    {
        var directory = System.IO.Path.GetDirectoryName(Path) ?? ".";
        var stem = System.IO.Path.GetFileNameWithoutExtension(Path);
        var backup = System.IO.Path.Combine(directory, $"{stem}.corrupt-{_clock():yyyyMMdd-HHmmss}.json");
        try
        {
            File.Move(Path, backup, overwrite: true);
            return backup;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
