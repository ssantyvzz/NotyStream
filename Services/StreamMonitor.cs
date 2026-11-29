using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class StreamMonitor
{
    private readonly Func<Task<List<StreamInfo>>> _fetchLive;
    private readonly StreamTracker _tracker;
    private readonly NotificationService _notifier;
    private readonly TimeSpan _interval;
    private CancellationTokenSource? _cts;
    private bool _hadError;

    public event Action<string>? OnError;
    public event Action? OnRecovered;

    private bool _silentFirstCheck;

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

    private async Task RunAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);

        // Primera revisión inmediata, luego cada intervalo
        do
        {
            await CheckOnceAsync();
        }
        while (await WaitNextTickAsync(timer, ct));
    }

    private static async Task<bool> WaitNextTickAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private async Task CheckOnceAsync()
    {
        try
        {
            var live = await _fetchLive();

            if (_hadError)
            {
                _hadError = false;
                OnRecovered?.Invoke();
            }

            var newStreams = _tracker.GetNewStreams(live);

            if (_silentFirstCheck)
            {
                // Solo se registran los directos en curso, sin avisar
                _silentFirstCheck = false;
                return;
            }

            foreach (var stream in newStreams)
                _notifier.ShowLive(stream);

            if (newStreams.Count > 0)
                _notifier.PlayCustomSound();
        }
        catch (Exception ex)
        {
            _hadError = true;
            OnError?.Invoke(ex.Message);
        }
    }
}