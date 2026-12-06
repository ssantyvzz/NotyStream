namespace NotyStream.Services;

/// <summary>
/// EN: Tiny thread-safe file logger. Messages are always in English so logs are easy to share for support.
///     It rotates the file at 512 KB and never throws.
/// ES: Registro en archivo, pequeño y seguro entre hilos. Los mensajes van siempre en inglés para poder
///     compartir los logs al pedir ayuda. Rota el archivo a los 512 KB y nunca lanza excepciones.
/// </summary>
public static class LogService
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Lock = new();

    public static string FilePath => AppPaths.Log;

    public static void Info(string message) => Write("INFO ", message);

    public static void Error(string message) => Write("ERROR", message);

    public static void Error(string context, Exception ex) => Write("ERROR", $"{context}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(AppPaths.DataFolder);

                var file = new FileInfo(AppPaths.Log);
                if (file.Exists && file.Length > MaxBytes)
                    File.Move(AppPaths.Log, AppPaths.OldLog, overwrite: true);

                File.AppendAllText(AppPaths.Log,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // EN: Logging must never break the app.
            // ES: El registro nunca debe romper la app.
        }
    }
}
