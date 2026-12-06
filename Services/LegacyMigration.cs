using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace NotyStream.Services;

/// <summary>
/// EN: Migration from the app's previous name (see <see cref="AppInfo.LegacyName"/>): moves the settings,
///     session and cache to the new data folder and moves the "Start with Windows" entry.
///     You can delete this file (and its call in Program.cs) once nobody comes from that version.
/// ES: Migración desde el nombre anterior de la app (ver <see cref="AppInfo.LegacyName"/>): traslada la
///     configuración, la sesión y la caché a la carpeta nueva y mueve la entrada de «Iniciar con Windows».
///     Puedes borrar este archivo (y su llamada en Program.cs) cuando nadie venga de esa versión.
/// </summary>
public static class LegacyMigration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string MarkerFile = "migrated_from_legacy.txt";

    /// <returns>
    /// EN: false when startup must stop because the previous version is still running.
    /// ES: false si hay que detener el arranque porque la versión anterior sigue abierta.
    /// </returns>
    public static bool Run()
    {
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var oldDir = Path.Combine(appData, AppInfo.LegacyName);
            var newDir = AppPaths.DataFolder;

            bool hasOldData = Directory.Exists(oldDir) && !File.Exists(Path.Combine(newDir, MarkerFile));
            bool hasOldRunEntry = HasRunEntry(AppInfo.LegacyName);

            if (!hasOldData && !hasOldRunEntry) return true; // EN: nothing to migrate / ES: nada que migrar

            if (LegacyAppIsRunning())
            {
                MessageBox.Show(Loc.T("migration.legacyRunning", AppInfo.LegacyName, AppInfo.Name), AppInfo.Name);
                return false;
            }

            if (hasOldData) MigrateData(oldDir, newDir);
            if (hasOldRunEntry) MigrateRunEntry();
        }
        catch (Exception ex)
        {
            LogService.Error("Error while migrating from the previous version", ex);
        }

        return true;
    }

    private static bool LegacyAppIsRunning()
    {
        try
        {
            foreach (var process in Process.GetProcessesByName(AppInfo.LegacyName))
            {
                process.Dispose();
                return true;
            }
        }
        catch
        {
            // EN: If it cannot be checked, carry on. / ES: Si no se puede comprobar, se sigue.
        }

        return false;
    }

    // ===== Data in %AppData% / Datos de %AppData% =====
    private static void MigrateData(string oldDir, string newDir)
    {
        bool moved = false;

        if (!Directory.Exists(newDir))
        {
            try
            {
                Directory.Move(oldDir, newDir);
                moved = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // EN: A file is in use: copy instead. / ES: Algún archivo en uso: se copia en su lugar.
            }
        }

        if (!moved) CopyMissing(oldDir, newDir);

        FixSoundPath(oldDir, newDir);

        // EN: The marker prevents copying again (and resurrecting files the user deleted on purpose, like the token).
        // ES: La marca evita volver a copiar (y resucitar archivos que borres a propósito, como el token).
        File.WriteAllText(Path.Combine(newDir, MarkerFile),
            $"Migrated from {oldDir} on {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}");

        LogService.Info(moved
            ? $"Data migrated: the folder {oldDir} became {newDir}."
            : $"Data copied from {oldDir}. The old folder was kept; you can delete it.");
    }

    private static void CopyMissing(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (var file in Directory.EnumerateFiles(from))
        {
            var destination = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(destination)) File.Copy(file, destination);
        }

        foreach (var directory in Directory.EnumerateDirectories(from))
            CopyMissing(directory, Path.Combine(to, Path.GetFileName(directory)));
    }

    /// <summary>
    /// EN: The custom sound path is absolute and pointed into the old folder.
    /// ES: La ruta del sonido personalizado es absoluta y apuntaba a la carpeta anterior.
    /// </summary>
    private static void FixSoundPath(string oldDir, string newDir)
    {
        try
        {
            var settingsPath = Path.Combine(newDir, "settings.json");
            if (!File.Exists(settingsPath)) return;
            if (JsonNode.Parse(File.ReadAllText(settingsPath)) is not JsonObject node) return;

            var sound = node["CustomSoundPath"]?.GetValue<string>();
            if (string.IsNullOrWhiteSpace(sound)) return;
            if (!sound.StartsWith(oldDir, StringComparison.OrdinalIgnoreCase)) return;

            var relative = sound[oldDir.Length..].TrimStart('\\', '/');
            node["CustomSoundPath"] = Path.Combine(newDir, relative);

            File.WriteAllText(settingsPath, node.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            LogService.Error("Could not update the custom sound path", ex);
        }
    }

    // ===== "Start with Windows" / «Iniciar con Windows» =====
    private static bool HasRunEntry(string name)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(name) != null;
        }
        catch
        {
            return false;
        }
    }

    private static void MigrateRunEntry()
    {
        var exe = Environment.ProcessPath;

        // EN: Only move it when running the installed program, not via dotnet run or from bin\Debug.
        // ES: Solo se traslada si se ejecuta el programa instalado, no desde dotnet run ni desde bin\Debug.
        if (string.IsNullOrEmpty(exe)
            || !Path.GetFileNameWithoutExtension(exe).Equals(AppInfo.Name, StringComparison.OrdinalIgnoreCase)
            || exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase)
            || exe.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase))
            return;

        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key == null || key.GetValue(AppInfo.LegacyName) == null) return;

        key.SetValue(AppInfo.Name, $"\"{exe}\"");
        key.DeleteValue(AppInfo.LegacyName, throwOnMissingValue: false);
        LogService.Info("The Windows startup entry was moved to the new version.");
    }
}
