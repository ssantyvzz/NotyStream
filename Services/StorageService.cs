using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class StorageService
{
    private const string SecretPrefix = "dpapi:";
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TwitchNotifier");

    private string SettingsPath => Path.Combine(_folder, "settings.json");
    private string NotifiedPath => Path.Combine(_folder, "notified.json");
    private string TokenPath => Path.Combine(_folder, "user_token.dat");
    private string OldTokenPath => Path.Combine(_folder, "user_token.json"); // formato anterior

    public string Folder => _folder;

    public StorageService()
    {
        Directory.CreateDirectory(_folder);
    }

    // ---------- Cifrado ----------
    private static string Protect(string plain) =>
        SecretPrefix + Convert.ToBase64String(
            ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser));

    private static string? Unprotect(string base64)
    {
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(base64), null,
                DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return null;
        }
    }

    // ---------- Configuración ----------
    public bool SettingsExist() => File.Exists(SettingsPath);
    public bool NotifiedExists() => File.Exists(NotifiedPath);

    public AppSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return new AppSettings();

            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath))
                    ?? new AppSettings();

            if (s.ClientSecret.StartsWith(SecretPrefix))
            {
                var plain = Unprotect(s.ClientSecret[SecretPrefix.Length..]);
                if (plain == null)
                    LogService.Error("No se pudo descifrar el Client Secret (¿otro usuario o equipo?). " +
                                     "Escríbelo de nuevo en settings.json.");
                s.ClientSecret = plain ?? "";
            }
            else if (!string.IsNullOrWhiteSpace(s.ClientSecret))
            {
                // Secret en texto plano: se guarda de nuevo, ya cifrado
                SaveSettings(s);
            }

            return s;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        // Trabaja sobre una copia para no alterar el secret que la app usa en memoria
        var copy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        copy.ClientSecret = string.IsNullOrEmpty(settings.ClientSecret)
            ? ""
            : Protect(settings.ClientSecret);

        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(copy, JsonOpts));
    }

    // ---------- Directos ya notificados ----------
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

    // ---------- Token de usuario (cifrado) ----------
    public UserToken? LoadToken()
    {
        try
        {
            // Migración desde el formato anterior en texto plano
            if (File.Exists(OldTokenPath))
            {
                var old = JsonSerializer.Deserialize<UserToken>(File.ReadAllText(OldTokenPath));
                if (old != null) SaveToken(old);
                File.Delete(OldTokenPath);
                LogService.Info("Token migrado al formato cifrado.");
                return old;
            }

            if (!File.Exists(TokenPath)) return null;

            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(TokenPath), null,
                DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<UserToken>(bytes);
        }
        catch (Exception ex)
        {
            LogService.Error("No se pudo leer el token guardado; hará falta iniciar sesión.", ex);
            return null;
        }
    }

    public void SaveToken(UserToken? token)
    {
        if (token == null)
        {
            if (File.Exists(TokenPath)) File.Delete(TokenPath);
            if (File.Exists(OldTokenPath)) File.Delete(OldTokenPath);
            return;
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(token);
        var encrypted = ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(TokenPath, encrypted);
    }
}