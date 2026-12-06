using NotyStream.Models;

namespace NotyStream.Services;

/// <summary>
/// EN: Polling loop: asks Twitch for the live streams every interval, detects the new ones and notifies.
///     It also handles pauses, the silent first check and an expired session.
/// ES: Bucle de consulta: pide a Twitch los directos en cada intervalo, detecta los nuevos y avisa.
///     También gestiona las pausas, la primera consulta silenciosa y la sesión caducada.
/// </summary>
public class StreamMonitor
{
    // EN: After a pause at most this many streams are announced one by one; the rest get a summary.
    // ES: Tras una pausa se avisan como máximo estos directos uno a uno; del resto se muestra un resumen.
    private const int MaxAfterPause = 5;

    private readonly Func<Task<List<StreamInfo>>> _fetchLive;
    private readonly StreamTracker _tracker;
    private readonly NotificationService _notifier;
    private TimeSpan _interval;
    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private bool _hadError;
    private bool _silentFirstCheck;
    private bool _pausedLastCheck;

    public event Action<string>? OnError;
    public event Action? OnRecovered;

    // EN: The Twitch session expired: the monitor stops until the user signs in again.
    // ES: La sesión de Twitch caducó: el monitor se detiene hasta que se inicie sesión de nuevo.
    public event Action? OnSessionExpired;

    // EN: When it returns true the app keeps watching but does not notify.
    // ES: Si devuelve true, la app sigue vigilando pero no avisa.
    public Func<bool>? PauseCheck { get; set; }

    // EN: When it returns true, nothing is registered during a pause, so streams that started
    //     meanwhile are announced when the pause ends.
    // ES: Si devuelve true, durante la pausa no se registra ningún directo, para avisar
    //     al reanudar de los que empezaron mientras tanto.
    public Func<bool>? NotifyAfterPause { get; set; }

    public StreamMonitor(
        Func<Task<List<StreamInfo>>> fetchLive,
        StreamTracker tracker,
        NotificationService notifier,
        TimeSpan interval,
        bool silentFirstCheck = false)
    {
        _fetchLive = fetchLive;
        _tracker = tracker;
        _notifier = notifier;
        _interval = interval;
        _silentFirstCheck = silentFirstCheck;
    }

    public void Start()
    {
        if (_cts != null) return; // EN: already running / ES: ya está corriendo
        _cts = new CancellationTokenSource();
        _ = RunAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }

    /// <summary>
    /// EN: Treats the next check as a resume (e.g. after signing in again): if many streams are new,
    ///     the main ones are announced and the rest summarized.
    /// ES: La próxima consulta se trata como una reanudación (por ejemplo, tras volver a iniciar sesión):
    ///     si hay muchos directos nuevos, se avisan los principales y se resume el resto.
    /// </summary>
    public void TreatNextCheckAsResume() => _pausedLastCheck = true;

    /// <summary>
    /// EN: Changes the interval without restarting the monitor.
    /// ES: Cambia el intervalo sin reiniciar el monitor.
    /// </summary>
    public void SetInterval(TimeSpan interval)
    {
        _interval = interval;
        try
        {
            if (_timer != null) _timer.Period = interval;
        }
        catch (ObjectDisposedException)
        {
            // EN: The monitor was stopping. / ES: El monitor se estaba deteniendo.
        }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        _timer = timer;

        try
        {
            // EN: First check immediately, then every interval.
            // ES: Primera revisión inmediata, luego cada intervalo.
            do
            {
                await CheckOnceAsync(ct);
            }
            while (await WaitNextTickAsync(timer, ct));
        }
        finally
        {
            if (_timer == timer) _timer = null;
        }
    }

    private static async Task<bool> WaitNextTickAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private async Task CheckOnceAsync(CancellationToken ct)
    {
        try
        {
            var live = await _fetchLive();

            // EN: If we were stopped during the request (e.g. on sign-out), do not notify.
            // ES: Si te detuvieron (por ejemplo al cerrar sesión) durante la consulta, no se avisa.
            if (ct.IsCancellationRequested) return;

            if (_hadError)
            {
                _hadError = false;
                LogService.Info("Check recovered.");
                OnRecovered?.Invoke();
            }

            bool paused = PauseCheck?.Invoke() == true;
            bool resuming = _pausedLastCheck && !paused;
            _pausedLastCheck = paused;

            // EN: Paused with "notify after pause": leave the tracker untouched.
            // ES: En pausa y con «avisar al reanudar»: no se toca el registro de directos.
            if (paused && NotifyAfterPause?.Invoke() == true) return;

            var newStreams = _tracker.GetNewStreams(live);

            if (_silentFirstCheck)
            {
                _silentFirstCheck = false;
                LogService.Info($"Silent first run: {newStreams.Count} live streams registered without notifying.");
                return;
            }

            if (paused)
            {
                if (newStreams.Count > 0)
                    LogService.Info($"Paused: {newStreams.Count} live streams registered without notifying.");
                return;
            }

            if (newStreams.Count == 0) return;

            // EN: After a resume there may be many: announce the most watched ones and summarize the rest.
            // ES: Al reanudar puede haber muchos: se avisan los de más espectadores y un resumen del resto.
            var toShow = newStreams;
            int overflow = 0;
            if (resuming && newStreams.Count > MaxAfterPause)
            {
                toShow = newStreams.OrderByDescending(s => s.ViewerCount).Take(MaxAfterPause).ToList();
                overflow = newStreams.Count - MaxAfterPause;
                LogService.Info($"Pause ended: {newStreams.Count} new streams; announcing {MaxAfterPause} and summarizing the rest.");
            }
            else if (resuming)
            {
                LogService.Info($"Pause ended: {newStreams.Count} new streams.");
            }

            // EN: Wait (a few seconds at most) for the avatars so they appear in the toast.
            // ES: Espera (unos segundos como máximo) a que estén los avatares para el toast.
            await _notifier.PrepareAsync(toShow);
            if (ct.IsCancellationRequested) return;

            foreach (var stream in toShow)
            {
                _notifier.ShowLive(stream);
                LogService.Info($"Notified: {stream.UserLogin} - {stream.GameName}");
            }

            if (overflow > 0)
                _notifier.ShowMore(overflow);

            _notifier.PlaySelectedSound();
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // EN: Stopped during the request (e.g. on sign-out): not an error.
            // ES: Te detuvieron durante la consulta (por ejemplo, al cerrar sesión): no es un error.
        }
        catch (SessionExpiredException ex)
        {
            // EN: Without a session there is no point in polling every few seconds.
            // ES: Sin sesión no tiene sentido seguir consultando cada pocos segundos.
            LogService.Info($"The Twitch session expired; monitoring stopped. ({ex.Message})");
            _hadError = false;
            Stop();
            OnSessionExpired?.Invoke();
        }
        catch (Exception ex)
        {
            if (!_hadError) // EN: log only the first error of a streak / ES: solo el primer error de la racha
                LogService.Error("Failed to query Twitch", ex);

            _hadError = true;
            OnError?.Invoke(ex.Message);
        }
    }
}
