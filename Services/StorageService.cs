using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NotyStream.Models;

namespace NotyStream.Services;

/// <summary>
/// EN: Reads and writes the files in the data folder (settings, notified streams, user token).
///     Secrets (Client Secret, token) are encrypted with Windows DPAPI for the current user.
/// ES: Lee y escribe los archivos de la carpeta de datos (ajustes, directos avisados, token de usuario).
///     Los secretos (Client Secret, token) se cifran con DPAPI de Windows para el usuario actual.
/// </summary>
public class StorageService
{
    private const string SecretPrefix = "dpapi:";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Folder => AppPaths.DataFolder;

    public StorageService()
    {
        Directory.CreateDirectory(AppPaths.DataFolder);
    }

    // ===== Encryption / Cifrado =====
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

    // ===== Settings / Ajustes =====
    public bool SettingsExist() => File.Exists(AppPaths.Settings);

    public bool NotifiedExists() => File.Exists(AppPaths.Notified);

    public AppSettings LoadSettings()
    {
        try
        {
            if (!File.Exists(AppPaths.Settings)) return new AppSettings();

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(AppPaths.Settings))
                           ?? new AppSettings();

            if (settings.ClientSecret.StartsWith(SecretPrefix))
            {
                var plain = Unprotect(settings.ClientSecret[SecretPrefix.Length..]);
                if (plain == null)
                    LogService.Error("The Client Secret could not be decrypted (another user or computer?). " +
                                     "Write it again in settings.json.");
                settings.ClientSecret = plain ?? "";
            }
            else if (!string.IsNullOrWhiteSpace(settings.ClientSecret))
            {
                // EN: Plain-text secret: save the file again, now encrypted.
                // ES: Secret en texto plano: se guarda de nuevo, ya cifrado.
                SaveSettings(settings);
            }

            return settings;
        }
        catch (Exception ex)
        {
            LogService.Error("settings.json could not be read; using defaults", ex);
            return new AppSettings();
        }
    }

    public void SaveSettings(AppSettings settings)
    {
        // EN: Work on a copy so the secret the app keeps in memory stays in plain form.
        // ES: Se trabaja sobre una copia para no alterar el secret que la app usa en memoria.
        var copy = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        copy.ClientSecret = string.IsNullOrEmpty(settings.ClientSecret) ? "" : Protect(settings.ClientSecret);

        File.WriteAllText(AppPaths.Settings, JsonSerializer.Serialize(copy, JsonOptions));
    }

    // ===== Announced streams / Directos ya avisados =====
    public Dictionary<string, string> LoadNotified()
    {
        try
        {
            if (!File.Exists(AppPaths.Notified)) return new Dictionary<string, string>();

            return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(AppPaths.Notified))
                   ?? new Dictionary<string, string>();
        }
        catch
        {
            return new Dictionary<string, string>();
        }
    }

    public void SaveNotified(Dictionary<string, string> notified)
    {
        try
        {
            File.WriteAllText(AppPaths.Notified, JsonSerializer.Serialize(notified, JsonOptions));
        }
        catch
        {
            // EN: Not critical: at worst one notification is repeated.
            // ES: No es crítico: en el peor caso se repite un aviso.
        }
    }

    // ===== User token (encrypted) / Token de usuario (cifrado) =====
    public UserToken? LoadToken()
    {
        try
        {
            // EN: Migrate from the early plain-text format.
            // ES: Migración desde el formato anterior en texto plano.
            if (File.Exists(AppPaths.LegacyToken))
            {
                var old = JsonSerializer.Deserialize<UserToken>(File.ReadAllText(AppPaths.LegacyToken));
                if (old != null) SaveToken(old);
                File.Delete(AppPaths.LegacyToken);
                LogService.Info("Token migrated to the encrypted format.");
                return old;
            }

            if (!File.Exists(AppPaths.Token)) return null;

            var bytes = ProtectedData.Unprotect(File.ReadAllBytes(AppPaths.Token), null,
                DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<UserToken>(bytes);
        }
        catch (Exception ex)
        {
            LogService.Error("The saved token could not be read; signing in again is required", ex);
            return null;
        }
    }

    public void SaveToken(UserToken? token)
    {
        if (token == null)
        {
            if (File.Exists(AppPaths.Token)) File.Delete(AppPaths.Token);
            if (File.Exists(AppPaths.LegacyToken)) File.Delete(AppPaths.LegacyToken);
            return;
        }

        var json = JsonSerializer.SerializeToUtf8Bytes(token);
        var encrypted = ProtectedData.Protect(json, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(AppPaths.Token, encrypted);
    }
}
