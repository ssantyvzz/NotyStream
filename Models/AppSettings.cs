namespace NotyStream.Models;

/// <summary>
/// EN: User settings, persisted as settings.json in the data folder.
/// ES: Ajustes del usuario, guardados como settings.json en la carpeta de datos.
/// </summary>
public class AppSettings
{
    // EN: Own Twitch application (optional). Empty = use the Client ID built into the app.
    // ES: Aplicación de Twitch propia (opcional). Vacío = usar el Client ID incorporado en la app.
    public string ClientId { get; set; } = "";

    // EN: Client Secret of the own application (Confidential apps only). Stored encrypted (DPAPI).
    // ES: Client Secret de la aplicación propia (solo apps Confidential). Se guarda cifrado (DPAPI).
    public string ClientSecret { get; set; } = "";

    // EN: Seconds between checks (minimum 15).
    // ES: Segundos entre consultas (mínimo 15).
    public int IntervalSeconds { get; set; } = 30;

    // EN: Logins of the channels that must not trigger notifications.
    // ES: Logins de los canales que no deben generar avisos.
    public List<string> MutedChannels { get; set; } = new();

    // EN: Master switch for the notification sound.
    // ES: Interruptor general del sonido de los avisos.
    public bool SoundEnabled { get; set; } = true;

    // EN: Path of the user's own .wav (copied into the data folder).
    // ES: Ruta del .wav propio del usuario (copiado a la carpeta de datos).
    public string CustomSoundPath { get; set; } = "";

    // EN: "windows", "custom" or the id of a bundled sound ("chime", "ping", ...).
    //     null = settings saved before this option existed: keep what the user already had.
    // ES: "windows", "custom" o el id de un sonido incluido ("chime", "ping", ...).
    //     null = ajustes anteriores a esta opción: se respeta lo que la persona ya usaba.
    public string? SoundChoice { get; set; }

    // EN: When resuming from a pause, notify about streams that started in the meantime.
    // ES: Al reanudar una pausa, avisar de los directos que empezaron mientras tanto.
    public bool NotifyAfterPause { get; set; } = true;

    // EN: Check GitHub for new versions (once a day).
    // ES: Buscar versiones nuevas en GitHub (una vez al día).
    public bool CheckUpdates { get; set; } = true;

    // EN: Last version announced with a toast, so each version is announced only once.
    // ES: Última versión anunciada con un aviso, para avisar una sola vez por versión.
    public string LastUpdateNotified { get; set; } = "";

    // EN: UI language: "auto" (follow Windows), "en" or "es".
    // ES: Idioma de la interfaz: "auto" (el de Windows), "en" o "es".
    public string Language { get; set; } = "auto";
}
