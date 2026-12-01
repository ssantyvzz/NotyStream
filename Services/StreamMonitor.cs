using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class StreamMonitor
{
    // Tras una pausa se avisan como máximo estos directos; del resto se muestra un resumen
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

    /// <summary>La sesión de Twitch caducó: el monitor se detiene hasta que se inicie sesión de nuevo.</summary>
    public event Action? OnSessionExpired;

    /// <summary>Si devuelve true, la app sigue vigilando pero no avisa.</summary>
    public Func<bool>? PauseCheck { get; set; }

    /// <summary>
    /// Si devuelve true, durante la pausa no se registra ningún directo, para avisar
    /// al reanudar de los que empezaron mientras tanto.
    /// </summary>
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
        if (_cts != null) return; // ya está corriendo
        _cts = new CancellationTokenSource();
        _ = RunAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }

    /// <summary>
    /// La próxima consulta se trata como una reanudación (por ejemplo, tras volver a iniciar sesión):
    /// si hay muchos directos nuevos, se avisan los principales y se resume el resto.
    /// </summary>
    public void TreatNextCheckAsResume() => _pausedLastCheck = true;

    /// <summary>Cambia el intervalo sin reiniciar el monitor.</summary>
    public void SetInterval(TimeSpan interval)
    {
        _interval = interval;
        try
        {
            if (_timer != null) _timer.Period = interval;
        }
        catch (ObjectDisposedException) { /* el monitor se estaba deteniendo */ }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        _timer = timer;

        try
        {
            // Primera revisión inmediata, luego cada intervalo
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

            // Si te detuvieron (por ejemplo al cerrar sesión) durante la consulta, no se avisa
            if (ct.IsCancellationRequested) return;

            if (_hadError)
            {
                _hadError = false;
                LogService.Info("Consulta recuperada.");
                OnRecovered?.Invoke();
            }

            bool paused = PauseCheck?.Invoke() == true;
            bool resuming = _pausedLastCheck && !paused;
            _pausedLastCheck = paused;

            // En pausa y con "avisar al reanudar": no se toca el registro de directos,
            // así los que empiecen ahora se avisarán cuando termine la pausa
            if (paused && NotifyAfterPause?.Invoke() == true) return;

            var newStreams = _tracker.GetNewStreams(live);

            if (_silentFirstCheck)
            {
                _silentFirstCheck = false;
                LogService.Info($"Primer arranque silencioso: {newStreams.Count} directos registrados sin avisar.");
                return;
            }

            if (paused)
            {
                if (newStreams.Count > 0)
                    LogService.Info($"En pausa: {newStreams.Count} directos registrados sin avisar.");
                return;
            }

            if (newStreams.Count == 0) return;

            // Al reanudar puede haber muchos: se avisan los de más espectadores y un resumen del resto
            var toShow = newStreams;
            int overflow = 0;
            if (resuming && newStreams.Count > MaxAfterPause)
            {
                toShow = newStreams.OrderByDescending(s => s.ViewerCount).Take(MaxAfterPause).ToList();
                overflow = newStreams.Count - MaxAfterPause;
                LogService.Info($"Pausa terminada: {newStreams.Count} directos nuevos; se avisan {MaxAfterPause} y se resume el resto.");
            }
            else if (resuming)
            {
                LogService.Info($"Pausa terminada: {newStreams.Count} directos nuevos.");
            }

            // Espera (unos segundos como máximo) a que estén los avatares para el toast
            await _notifier.PrepareAsync(toShow);
            if (ct.IsCancellationRequested) return;

            foreach (var stream in toShow)
            {
                _notifier.ShowLive(stream);
                LogService.Info($"Aviso: {stream.UserLogin} - {stream.GameName}");
            }

            if (overflow > 0)
                _notifier.ShowMore(overflow);

            _notifier.PlayCustomSound();
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            // Te detuvieron durante la consulta (por ejemplo, al cerrar sesión): no es un error
        }
        catch (SessionExpiredException ex)
        {
            // Sin sesión no tiene sentido seguir consultando cada pocos segundos
            LogService.Info($"La sesión de Twitch expiró; se detiene la vigilancia. ({ex.Message})");
            _hadError = false;
            Stop();
            OnSessionExpired?.Invoke();
        }
        catch (Exception ex)
        {
            if (!_hadError) // solo el primer error de la racha
                LogService.Error("Fallo al consultar Twitch", ex);

            _hadError = true;
            OnError?.Invoke(ex.Message);
        }
    }
}