namespace NotyStream.Models;

/// <summary>
/// EN: Live streams of the followed channels at the last successful check.
///     It includes muted channels too: muting only affects notifications.
/// ES: Directos de los canales seguidos en la última consulta correcta.
///     Incluye también los canales silenciados: silenciar solo afecta a los avisos.
/// </summary>
public record LiveSnapshot(IReadOnlyList<StreamInfo> Streams, DateTime UpdatedAt);
