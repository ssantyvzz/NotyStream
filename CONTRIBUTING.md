# Contributing to NotyStream

Thanks for helping! This guide explains how the project is organized and the conventions it follows.
Spanish summary at the end · Resumen en español al final.

## Setup

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download) and Visual Studio 2026 (or any editor + the CLI).
2. `dotnet build -c Release` and run `NotyStream.exe` from `bin\Release\...`.
3. Before opening a pull request run the repository checks (the same ones CI runs):

```powershell
python .github/scripts/check_i18n.py
dotnet build -c Release
```

## Project layout

| Folder / file | What it holds |
|---|---|
| `Program.cs` | Entry point: single instance, migration, global error logging. |
| `TrayApplicationContext*.cs` | The tray icon and menu; wires the services. Split into core, settings and session partials. |
| `UI/` | Windows: `LiveListForm` and `SettingsForm` (one partial file per tab). |
| `Services/` | Logic with no UI: Twitch access, monitoring, notifications, storage, localization (`Loc`). |
| `Models/` | Plain data types. |
| `Resources/Lang/` | Translations: `en.json` (fallback) and `es.json`. |
| `Resources/Sounds/` | Bundled `.wav` sounds, embedded in the executable. |
| `.github/` | CI, release workflow, release notes template and the check script. |

## Code style

- **Identifiers in English.** Classes, members and variables are named in English.
- File-scoped namespaces, `Nullable` enabled, 4 spaces (see `.editorconfig`). Files are UTF-8.
- Keep one responsibility per class; prefer a new partial file over a very long one.
- Paths live in `AppPaths`, the app name in `AppInfo`, Twitch addresses in `TwitchUrls`: do not repeat literals.
- Log messages are always in English (logs are shared when asking for help). They are not translated.

## Comments are bilingual

Every comment is written in **English and Spanish**, marked with `EN:` and `ES:`. CI enforces it.

XML documentation (types and non-trivial members):

```csharp
/// <summary>
/// EN: Shows the list of live channels.
/// ES: Muestra la lista de canales en directo.
/// </summary>
```

Inline comments — one `EN:` line followed by one `ES:` line (continuation lines are indented):

```csharp
// EN: Wait a few seconds for the avatars so they appear in the toast.
// ES: Espera unos segundos a que estén los avatares para el toast.
```

Short trailing comments may use one line: `// EN: ... / ES: ...`.
Section banners use a single line: `// ===== Section / Sección =====`.
Comment what is not obvious from the code, not what the code already says.

## Translations

User-visible text never lives in C# strings: it goes in `Resources/Lang/<code>.json` and is read with `Loc.T("key")`.

- Keys are flat and dotted (`settings.tab.general`). Use `{0}`, `{1}` for values: `Loc.T("channels.count", a, b)`.
- Add every key to **both** `en.json` and `es.json`, with the **same placeholders**.
- English is the fallback: a missing key shows the English text.
- `python .github/scripts/check_i18n.py` verifies that both files have the same keys and placeholders, that every `Loc.T("...")` exists, that no Spanish text is hard-coded in C# and that comments are bilingual.

To add a language: create `Resources/Lang/<code>.json` with every key, add one `LanguageOption` to `Loc.Languages`, and extend the checker if needed. Windows system dialogs (file picker, Yes/No buttons) always use the Windows language.

## Sounds

Bundled sounds are mono, 44.1 kHz, 16-bit PCM `.wav` files in `Resources/Sounds/`, matched to about −17 LUFS. To add one: add the file, add `new("<id>")` to `SoundCatalog.Candidates`, and add the `sound.<id>` translation. **Never change the id of a published sound** (it is stored in each user's settings). Only add sounds that are original or whose license allows redistribution inside an open-source repository, and list them in `Resources/Sounds/CREDITS.md`.

## Commits

[Conventional Commits](https://www.conventionalcommits.org/), in English:

```text
<type>(<scope>): <summary in imperative, lower case, no final period, max 72 chars>

<optional body: what and why>

<optional footer: BREAKING CHANGE: ..., Closes #12>
```

Types: `feat`, `fix`, `docs`, `refactor`, `perf`, `test`, `build`, `ci`, `chore`, `style`, `revert`.
Scopes: `sound`, `notifications`, `settings`, `auth`, `ui`, `monitor`, `avatars`, `updater`, `i18n`, `migration`, `build`, `readme`.
Examples: `fix(auth): keep the session on transient token refresh failures` · `feat(i18n): add a language selector`.

## Releases

1. Set `<Version>` in `NotyStream.csproj` (e.g. `2.3.0`) and commit: `chore(release): bump version to 2.3.0`.
2. Tag and push: `git tag -a v2.3.0 -m "Release 2.3.0"` then `git push origin main v2.3.0`.
3. The **Release** workflow checks that the tag matches `<Version>`, builds the lightweight and standalone packages, attests their provenance and creates the GitHub release with SHA-256 sums and generated notes. A tag with a suffix (`v2.3.0-rc.1`) creates a pre-release.

---

## Resumen en español

- **Identificadores en inglés** y **comentarios en inglés y español** (`EN:` / `ES:`); el CI lo comprueba.
- El texto visible no va en C#: se escribe en `Resources/Lang/en.json` y `es.json` y se usa con `Loc.T("clave")`. Cada clave debe estar en ambos archivos, con los mismos marcadores `{0}`.
- Antes de abrir un pull request: `python .github/scripts/check_i18n.py` y `dotnet build -c Release`.
- Los mensajes del registro (log) van siempre en inglés.
- Commits en inglés con el formato Conventional Commits (ejemplos arriba).
- Para publicar: sube la versión en el `.csproj`, crea la etiqueta `vX.Y.Z` y súbela; el flujo **Release** hace el resto.
- Sonidos: `.wav` PCM mono de 44,1 kHz y 16 bits, a unos −17 LUFS; solo originales o con licencia que permita redistribuirlos; nunca cambies el id de un sonido ya publicado.
