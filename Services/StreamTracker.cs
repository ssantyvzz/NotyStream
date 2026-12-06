using NotyStream.Models;

namespace NotyStream.Services;

/// <summary>
/// EN: Remembers which live streams were already announced so each one is notified only once.
///     State: login → stream id of the announced stream.
/// ES: Recuerda qué directos ya se avisaron para notificar cada uno una sola vez.
///     Estado: login → id del directo ya avisado.
/// </summary>
public class StreamTracker
{
    private readonly Dictionary<string, string> _notified;

    // EN: Raised whenever the state changes, so it can be saved to disk.
    // ES: Se dispara cada vez que cambia el estado, para poder guardarlo en disco.
    public event Action<Dictionary<string, string>>? OnStateChanged;

    public StreamTracker(Dictionary<string, string>? initialState = null)
    {
        _notified = initialState ?? new Dictionary<string, string>();
    }

    /// <summary>
    /// EN: Returns the streams that were not announced yet and forgets channels that went offline.
    /// ES: Devuelve los directos que aún no se avisaron y olvida los canales que se desconectaron.
    /// </summary>
    public List<StreamInfo> GetNewStreams(IEnumerable<StreamInfo> currentlyLive)
    {
        var live = currentlyLive.ToList();
        var newStreams = new List<StreamInfo>();
        bool changed = false;

        foreach (var stream in live)
        {
            var login = stream.UserLogin.ToLower();

            if (!_notified.TryGetValue(login, out var knownId) || knownId != stream.Id)
            {
                _notified[login] = stream.Id;
                newStreams.Add(stream);
                changed = true;
            }
        }

        // EN: A channel that is no longer live can be announced again on its next stream.
        // ES: Un canal que ya no está en directo puede volver a avisarse en su próximo directo.
        var liveLogins = live.Select(s => s.UserLogin.ToLower()).ToHashSet();
        var offline = _notified.Keys.Where(k => !liveLogins.Contains(k)).ToList();
        foreach (var login in offline)
        {
            _notified.Remove(login);
            changed = true;
        }

        if (changed)
            OnStateChanged?.Invoke(new Dictionary<string, string>(_notified));

        return newStreams;
    }
}
