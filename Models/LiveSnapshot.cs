namespace TwitchNotifier.Models;

/// <summary>
/// Foto de los directos de tus seguidos en la última consulta exitosa.
/// Incluye también los canales silenciados: silenciar solo afecta a los avisos.
/// </summary>
public record LiveSnapshot(IReadOnlyList<StreamInfo> Streams, DateTime UpdatedAt);