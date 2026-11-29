using System;
using System.IO;
using System.Text.Json;
using MagnifyTBR.Models;

namespace MagnifyTBR.Services;

internal sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public string SettingsPath { get; }

    public SettingsService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "MagnifyTBR");
        Directory.CreateDirectory(dir);
        SettingsPath = Path.Combine(dir, "settings.json");

        // Migra configurações antigas de LupaCustom na primeira execução se existir
        if (!File.Exists(SettingsPath))
        {
            var legacyPath = Path.Combine(appData, "LupaCustom", "settings.json");
            if (File.Exists(legacyPath))
            {
                try { File.Copy(legacyPath, SettingsPath, overwrite: false); } catch { }
            }
        }
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings is not null)
                {
                    settings.Clamp();
                    return settings;
                }
            }
        }
        catch
        {
            // Fallback para configurações padrão
        }

        var defaults = new AppSettings();
        defaults.Clamp();
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        try
        {
            settings.Clamp();
            var tmpPath = SettingsPath + ".tmp";
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, SettingsPath, overwrite: true);
        }
        catch
        {
            // Ignora falha transitória de escrita
        }
    }
}
