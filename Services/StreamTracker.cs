using TwitchNotifier.Models;

namespace TwitchNotifier.Services;

public class StreamTracker
{
    private readonly Dictionary<string, string> _notified;

    public event Action<Dictionary<string, string>>? OnStateChanged;

    public StreamTracker(Dictionary<string, string>? initialState = null)
    {
        _notified = initialState ?? new();
    }

    public List<StreamInfo> GetNewStreams(IEnumerable<StreamInfo> currentlyLive)
    {
        var liveList = currentlyLive.ToList();
        var newStreams = new List<StreamInfo>();
        bool changed = false;

        foreach (var stream in liveList)
        {
            var login = stream.UserLogin.ToLower();

            if (!_notified.TryGetValue(login, out var knownId) || knownId != stream.Id)
            {
                _notified[login] = stream.Id;
                newStreams.Add(stream);
                changed = true;
            }
        }

        var liveLogins = liveList.Select(s => s.UserLogin.ToLower()).ToHashSet();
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