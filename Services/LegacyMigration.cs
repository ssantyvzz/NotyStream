using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace NotyStream.Services;

/// <summary>
/// MigraciÃ³n desde la versiÃ³n anterior de la app, que se llamaba TwitchNotifier: traslada la
/// configuraciÃ³n, la sesiÃ³n y la cachÃ© a la carpeta nueva y mueve la entrada de "Iniciar con
/// Windows". Puedes borrar este archivo (y su llamada en Program.cs) cuando nadie venga de esa versiÃ³n.
/// </summary>
public static class LegacyMigration
{
    private const string OldName = "TwitchNotifier";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string MarkerFile = "migrated_from_legacy.txt";

    /// <returns>false si hay que detener el arranque porque la versiÃ³n anterior sigue abierta.</returns>
    public static bool Run()
    {
        try
        {
            var newName = Assembly.GetEntryAssembly()?.GetName().Name ?? "NotyStream";
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var oldDir = Path.Combine(appData, OldName);
            var newDir = Path.Combine(appData, newName);

            bool hasOldData = Directory.Exists(oldDir) && !File.Exists(Path.Combine(newDir, MarkerFile));
            bool hasOldRunEntry = HasRunEntry(OldName);

            if (!hasOldData && !hasOldRunEntry) return true; // nada que migrar

            if (LegacyAppIsRunning())
            {
                MessageBox.Show(
                    $"La versiÃ³n anterior de la app ({OldName}) estÃ¡ abierta.\n\n" +
                    $"CiÃ©rrala desde su Ã­cono de la bandeja (clic derecho â†’ Salir) y vuelve a abrir {newName}. " +
                    "Tus datos se migrarÃ¡n automÃ¡ticamente.",
                    newName);
                return false;
            }

            if (hasOldData) MigrateData(oldDir, newDir);
            if (hasOldRunEntry) MigrateRunEntry(newName);
        }
        catch (Exception ex)
        {
            LogService.Error("Error al migrar desde la versiÃ³n anterior", ex);
        }

        return true;
    }

    private static bool LegacyAppIsRunning()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(OldName))
            {
                p.Dispose();
                return true;
            }
        }
        catch { /* si no se puede comprobar, se sigue */ }

        return false;
    }

    // ----- Datos de %AppData% -----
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
                // AlgÃºn archivo en uso: se copia en su lugar
            }
        }

        if (!moved) CopyMissing(oldDir, newDir);

        FixSoundPath(oldDir, newDir);

        // La marca evita volver a copiar (y resucitar archivos que borres a propÃ³sito, como el token)
        File.WriteAllText(Path.Combine(newDir, MarkerFile),
            $"Migrado desde {oldDir} el {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}");

        LogService.Info(moved
            ? $"Datos migrados: la carpeta {oldDir} pasÃ³ a ser {newDir}."
            : $"Datos copiados desde {oldDir}. La carpeta anterior se conserva; puedes borrarla.");
    }

    private static void CopyMissing(string from, string to)
    {
        Directory.CreateDirectory(to);

        foreach (var file in Directory.EnumerateFiles(from))
        {
            var dest = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(dest)) File.Copy(file, dest);
        }

        foreach (var dir in Directory.EnumerateDirectories(from))
            CopyMissing(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    /// <summary>La ruta del sonido personalizado es absoluta y apuntaba a la carpeta anterior.</summary>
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
            LogService.Error("No se pudo actualizar la ruta del sonido", ex);
        }
    }

    // ----- "Iniciar con Windows" -----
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

    private static void MigrateRunEntry(string newName)
    {
        var exe = Environment.ProcessPath;

        // Solo se traslada si se ejecuta el programa instalado, no desde dotnet run ni desde bin\Debug
        if (string.IsNullOrEmpty(exe)
            || !Path.GetFileNameWithoutExtension(exe).Equals(newName, StringComparison.OrdinalIgnoreCase)
            || exe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase)
            || exe.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase))
            return;

        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key == null || key.GetValue(OldName) == null) return;

        key.SetValue(newName, $"\"{exe}\"");
        key.DeleteValue(OldName, throwOnMissingValue: false);
        LogService.Info("La entrada de inicio con Windows pasÃ³ a la versiÃ³n nueva.");
    }
}