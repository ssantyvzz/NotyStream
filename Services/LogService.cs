namespace TwitchNotifier.Services;

public static class LogService
{
    private const long MaxBytes = 512 * 1024;
    private static readonly object Lock = new();

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "TwitchNotifier");

    public static string FilePath => Path.Combine(Folder, "log.txt");

    public static void Info(string message) => Write("INFO ", message);
    public static void Error(string message) => Write("ERROR", message);

    public static void Error(string context, Exception ex) =>
        Write("ERROR", $"{context}: {ex}");

    private static void Write(string level, string message)
    {
        try
        {
            lock (Lock)
            {
                Directory.CreateDirectory(Folder);

                var file = new FileInfo(FilePath);
                if (file.Exists && file.Length > MaxBytes)
                {
                    var old = Path.Combine(Folder, "log.old.txt");
                    File.Move(FilePath, old, overwrite: true);
                }

                File.AppendAllText(FilePath,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // El log nunca debe romper la app
        }
    }
}