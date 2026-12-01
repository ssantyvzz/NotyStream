using System.Reflection;
using NotyStream.Models;

namespace NotyStream.Services;

public record SoundOption(string Id, string Name);

/// <summary>
/// Sonidos de notificación disponibles: el de Windows, los que vienen incluidos en la app
/// (Resources\Sounds\*.wav, incrustados en el ejecutable) y el archivo propio del usuario.
/// </summary>
public static class SoundCatalog
{
    public const string Windows = "windows";
    public const string Custom = "custom";

    /// <summary>Sonido que se propone a quien instala la app por primera vez.</summary>
    public const string DefaultForNewUsers = "chime";

    // El Id de cada sonido incluido es el nombre de su archivo: Resources\Sounds\<id>.wav
    public static IReadOnlyList<SoundOption> Bundled { get; } = new[]
    {
        new SoundOption("chime", "Campanilla"),
        new SoundOption("ping", "Ping"),
        new SoundOption("rise", "Ascenso"),
        new SoundOption("back", "Atrás"),
        new SoundOption("digital", "Digital"),
        new SoundOption("elevator", "Ascensor"),
        new SoundOption("magic", "Magia"),
        new SoundOption("option", "Opción"),
        new SoundOption("positive", "Positivo"),
        new SoundOption("remove", "Quitar"),
        new SoundOption("start", "Inicio"),
    };

    /// <summary>Todas las opciones, en el orden en que se muestran.</summary>
    public static IReadOnlyList<SoundOption> All { get; } = BuildAll();

    private static IReadOnlyList<SoundOption> BuildAll()
    {
        var list = new List<SoundOption> { new(Windows, "Sonido de Windows") };
        list.AddRange(Bundled);
        list.Add(new SoundOption(Custom, "Personalizado"));
        return list;
    }

    /// <summary>
    /// Opción de sonido que corresponde a los ajustes. Con ajustes anteriores a esta función
    /// (sin SoundChoice) se respeta lo que ya usaba la persona: su archivo propio o el de Windows.
    /// </summary>
    public static string Resolve(AppSettings settings)
    {
        var id = settings.SoundChoice;

        if (string.IsNullOrWhiteSpace(id))
            return string.IsNullOrWhiteSpace(settings.CustomSoundPath) ? Windows : Custom;

        if (id == Windows || id == Custom || Bundled.Any(b => b.Id == id))
            return id;

        return Windows; // identificador desconocido (por ejemplo, de una versión futura)
    }

    /// <summary>
    /// Abre un sonido incluido en la app, o null si no existe. Devuelve una copia en memoria,
    /// lista para reproducir; quien la pida es responsable de cerrarla.
    /// </summary>
    public static Stream? OpenBundled(string id)
    {
        if (!Bundled.Any(b => b.Id == id)) return null;

        // El nombre lo fija el .csproj: <EmbeddedResource ... LogicalName="Sounds.%(Filename)%(Extension)" />
        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Sounds.{id}.wav");
        if (resource == null) return null;

        var copy = new MemoryStream();
        resource.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }
}