using Microsoft.Win32;

namespace NotyStream.Services;

/// <summary>
/// EN: Manages the "Start with Windows" entry (HKCU\...\Run). Needs no administrator rights.
/// ES: Gestiona la entrada «Iniciar con Windows» (HKCU\...\Run). No necesita permisos de administrador.
/// </summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(AppInfo.Name) is string;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);

        if (enabled)
        {
            var exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
                key.SetValue(AppInfo.Name, $"\"{exePath}\""); // EN: quotes protect paths with spaces / ES: las comillas protegen rutas con espacios
        }
        else
        {
            key.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
        }
    }
}
