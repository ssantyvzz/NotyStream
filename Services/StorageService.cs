using System.Text.Json;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class StorageService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TwitchNotifier");

    private string SettingsPath => Path.Combine(_folder, "settings.json");
    private string NotifiedPath => Path.Combine(_folder, "notified.json");

    public string Folder => _folder;

    public StorageService()
    {
        Directory.CreateDirectory(_folder);
    }

    public bool SettingsExist() => File.Exists(SettingsPath);

    public bool NotifiedExists() => File.Exists(NotifiedPath);

    public AppSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();
            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOpts));
    }

    public Dictionary<string, string> LoadNotified()
    {
        try
        {
            if (!File.Exists(NotifiedPath)) return new();
            var json = File.ReadAllText(NotifiedPath);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
        }
        catch
        {
            return new();
        }
    }

    public void SaveNotified(Dictionary<string, string> notified)
    {
        try
        {
            File.WriteAllText(NotifiedPath, JsonSerializer.Serialize(notified, JsonOpts));
        }
        catch { /* no es crítico: en el peor caso se repite un aviso */ }
    }

    private string TokenPath => Path.Combine(_folder, "user_token.json");

    public UserToken? LoadToken()
    {
        try
        {
            if (!File.Exists(TokenPath)) return null;
            return JsonSerializer.Deserialize<UserToken>(File.ReadAllText(TokenPath));
        }
        catch { return null; }
    }

    public void SaveToken(UserToken? token)
    {
        if (token == null) { if (File.Exists(TokenPath)) File.Delete(TokenPath); return; }
        File.WriteAllText(TokenPath, JsonSerializer.Serialize(token, JsonOpts));
    }

}