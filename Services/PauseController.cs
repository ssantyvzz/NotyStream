namespace NotyStream.Services;

/// <summary>
/// EN: Keeps track of the "pause notifications" state. Thread-safe: the monitor thread reads it while the UI changes it.
/// ES: Lleva el estado de «pausar avisos». Seguro entre hilos: el hilo del monitor lo lee mientras la interfaz lo cambia.
/// </summary>
public sealed class PauseController
{
    // EN: Moment (in ticks) the pause ends; 0 = not paused; DateTime.MaxValue.Ticks = until resumed.
    // ES: Momento (en ticks) en que termina la pausa; 0 = sin pausa; DateTime.MaxValue.Ticks = hasta reanudar.
    private long _pausedUntilTicks;

    public bool IsPaused
    {
        get
        {
            var until = Interlocked.Read(ref _pausedUntilTicks);
            return until != 0 && DateTime.Now.Ticks < until;
        }
    }

    /// <summary>
    /// EN: Applies a pause request: 0 = resume, negative = until resumed, positive = that many minutes.
    /// ES: Aplica una petición de pausa: 0 = reanudar, negativo = hasta reanudar, positivo = esos minutos.
    /// </summary>
    public void Set(int minutes)
    {
        long ticks = minutes switch
        {
            0 => 0L,
            < 0 => DateTime.MaxValue.Ticks,
            _ => DateTime.Now.AddMinutes(minutes).Ticks
        };
        Interlocked.Exchange(ref _pausedUntilTicks, ticks);

        LogService.Info(minutes == 0 ? "Notifications resumed."
            : minutes < 0 ? "Notifications paused until resumed."
            : $"Notifications paused for {minutes} minutes.");
    }

    /// <summary>
    /// EN: Human-readable state in the current language.
    /// ES: Estado legible en el idioma actual.
    /// </summary>
    public string Describe()
    {
        if (!IsPaused) return Loc.T("pause.active");

        var until = Interlocked.Read(ref _pausedUntilTicks);
        return until == DateTime.MaxValue.Ticks
            ? Loc.T("pause.indefinite")
            : Loc.T("pause.until", new DateTime(until));
    }
}
