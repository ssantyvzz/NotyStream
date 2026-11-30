namespace TwitchNotifier.Models;

public class AppSettings
{
    public string ClientId { get; set; } = "";
    public string ClientSecret { get; set; } = "";
    public int IntervalSeconds { get; set; } = 30;
    public List<string> MutedChannels { get; set; } = new();

    public bool SoundEnabled { get; set; } = true;
    public string CustomSoundPath { get; set; } = ""; // vacío = sonido de Windows

    // Al reanudar una pausa, avisar de los directos que empezaron mientras tanto
    public bool NotifyAfterPause { get; set; } = true;

    // Búsqueda de actualizaciones en GitHub (una vez al día)
    public bool CheckUpdates { get; set; } = true;
    public string LastUpdateNotified { get; set; } = ""; // para avisar una sola vez por versión
}
