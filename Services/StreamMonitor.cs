using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class StreamMonitor
{
    private readonly Func<Task<List<StreamInfo>>> _fetchLive;
    private readonly StreamTracker _tracker;
    private readonly NotificationService _notifier;
    private TimeSpan _interval;
    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private bool _hadError;
    private bool _silentFirstCheck;

    public event Action<string>? OnError;
    public event Action? OnRecovered;

    /// <summary>
    /// Si devuelve true, la app sigue vigilando y registrando directos, pero no avisa.
    /// </summary>
    public Func<bool>? PauseCheck { get; set; }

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

            var newStreams = _tracker.GetNewStreams(live);

            if (_silentFirstCheck)
            {
                _silentFirstCheck = false;
                LogService.Info($"Primer arranque silencioso: {newStreams.Count} directos registrados sin avisar.");
                return;
            }

            if (PauseCheck?.Invoke() == true)
            {
                if (newStreams.Count > 0)
                    LogService.Info($"En pausa: {newStreams.Count} directos registrados sin avisar.");
                return;
            }

            if (newStreams.Count > 0)
            {
                // Espera (unos segundos como máximo) a que estén los avatares para el toast
                await _notifier.PrepareAsync(newStreams);
                if (ct.IsCancellationRequested) return;
            }

            foreach (var stream in newStreams)
            {
                _notifier.ShowLive(stream);
                LogService.Info($"Aviso: {stream.UserLogin} - {stream.GameName}");
            }

            if (newStreams.Count > 0)
                _notifier.PlayCustomSound();
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;

            if (!_hadError) // solo el primer error de la racha
                LogService.Error("Fallo al consultar Twitch", ex);

            _hadError = true;
            OnError?.Invoke(ex.Message);
        }
    }
}