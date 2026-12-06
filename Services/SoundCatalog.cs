using System.Reflection;
using NotyStream.Models;

namespace NotyStream.Services;

/// <summary>
/// EN: A selectable notification sound. The id is the .wav file name (Resources\Sounds\&lt;id&gt;.wav);
///     the display name comes from the translations (key "sound.&lt;id&gt;").
/// ES: Un sonido de notificación seleccionable. El id es el nombre del archivo .wav (Resources\Sounds\&lt;id&gt;.wav);
///     el nombre visible sale de las traducciones (clave "sound.&lt;id&gt;").
/// </summary>
public sealed record SoundOption(string Id)
{
    public string DisplayName => Loc.T($"sound.{Id}");
}

/// <summary>
/// EN: Available notification sounds: Windows' own, the ones bundled with the app (embedded in the
///     executable) and the user's own file.
/// ES: Sonidos de notificación disponibles: el de Windows, los que vienen con la app (incrustados en el
///     ejecutable) y el archivo propio del usuario.
/// </summary>
public static class SoundCatalog
{
    public const string Windows = "windows";
    public const string Custom = "custom";

    // EN: Sound offered to people who install the app for the first time.
    // ES: Sonido que se propone a quien instala la app por primera vez.
    public const string DefaultForNewUsers = "chime";

    // EN: Sounds the app knows how to use. Only those really embedded in this build are offered.
    //     Do NOT change the id of a published sound: it is stored in each user's settings.json.
    // ES: Sonidos que la app sabe usar. Solo se ofrecen los que están incrustados en esta compilación.
    //     NO cambies el id de un sonido ya publicado: se guarda en el settings.json de cada persona.
    private static readonly SoundOption[] Candidates =
    {
        new("chime"), new("ping"), new("rise"), new("back"), new("digital"), new("elevator"),
        new("magic"), new("option"), new("positive"), new("remove"), new("start"),
    };

    public static IReadOnlyList<SoundOption> Bundled { get; } =
        Candidates.Where(c => HasResource(c.Id)).ToList();

    // EN: Every option in display order: Windows, bundled sounds, custom.
    // ES: Todas las opciones en el orden en que se muestran: Windows, incluidos, personalizado.
    public static IReadOnlyList<SoundOption> All { get; } = BuildAll();

    private static IReadOnlyList<SoundOption> BuildAll()
    {
        var list = new List<SoundOption> { new(Windows) };
        list.AddRange(Bundled);
        list.Add(new SoundOption(Custom));
        return list;
    }

    // EN: The name is fixed by the .csproj: <EmbeddedResource ... LogicalName="Sounds.%(Filename)%(Extension)" />
    // ES: El nombre lo fija el .csproj: <EmbeddedResource ... LogicalName="Sounds.%(Filename)%(Extension)" />
    private static string ResourceName(string id) => $"Sounds.{id}.wav";

    private static bool HasResource(string id) =>
        Assembly.GetExecutingAssembly().GetManifestResourceNames().Contains(ResourceName(id));

    /// <summary>
    /// EN: Sound option that matches the settings. Settings saved before this feature (no SoundChoice)
    ///     keep what the person already used. An unknown id falls back to Windows' sound.
    /// ES: Opción de sonido que corresponde a los ajustes. Con ajustes anteriores a esta función
    ///     (sin SoundChoice) se respeta lo que ya usaba la persona. Un id desconocido vuelve al de Windows.
    /// </summary>
    public static string Resolve(AppSettings settings)
    {
        var id = settings.SoundChoice;

        if (string.IsNullOrWhiteSpace(id))
            return string.IsNullOrWhiteSpace(settings.CustomSoundPath) ? Windows : Custom;

        if (id == Windows || id == Custom || Bundled.Any(b => b.Id == id))
            return id;

        return Windows;
    }

    /// <summary>
    /// EN: Opens a bundled sound as an in-memory copy ready to play, or null if it does not exist.
    ///     The caller must dispose it.
    /// ES: Abre un sonido incluido como copia en memoria lista para reproducir, o null si no existe.
    ///     Quien lo pida debe cerrarlo.
    /// </summary>
    public static Stream? OpenBundled(string id)
    {
        if (!Bundled.Any(b => b.Id == id)) return null;

        using var resource = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName(id));
        if (resource == null) return null;

        var copy = new MemoryStream();
        resource.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }
}
