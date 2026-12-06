# NotyStream

Lightweight Windows tray app that notifies you when the Twitch channels you follow go live. It also shows who is live right now. No browser needs to stay open.

> Personal project. Not affiliated with or endorsed by Twitch. “Twitch” is a trademark of Twitch Interactive, Inc.

[Español](README.es.md)

## Features

- Native Windows notifications when a stream starts, with the streamer's avatar; click one to open the channel.
- **Live list:** who is live now, with category, title, viewers and how long they have been live. One click on a row opens the stream.
- Uses the list of channels you follow on your account automatically.
- **Settings window:**
  - **General:** check interval, start with Windows, language and temporary pause.
  - **Channels:** searchable list to choose which channels can notify you.
  - **Sound:** eleven bundled sounds, the Windows sound or your own `.wav` file.
  - **Account:** see the connected account and sign out.
  - **About:** version, update checks and shortcuts to the data folder and the log.
- **English and Spanish** interface; follows the Windows language or you can choose.
- Temporary pause; on resume it can notify you about streams that started meanwhile (optional).
- Test notification to check the sound and the avatar.
- If your Twitch session expires, a notification lets you sign in again with one click.
- Update check on GitHub, once a day and optional. The app never updates itself: it takes you to the release page.
- One notification per stream, also after restarting the app.
- On the first run it does not notify about streams that were already live.
- The token and the Client Secret are stored encrypted (Windows DPAPI).
- Error log in a text file.

## Download

Get the `.zip` from the **Releases** page:

| Package | When to choose it |
|---|---|
| `NotyStream-X.Y.Z-win-x64.zip` | Lightweight. Requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download). |
| `NotyStream-X.Y.Z-win-x64-standalone.zip` | Standalone: includes .NET, nothing to install. Much larger. |

Each release lists the SHA-256 of both files. The packages are built by GitHub Actions from the release tag, and you can check their build provenance with the [GitHub CLI](https://cli.github.com/):

```powershell
gh attestation verify .\NotyStream-X.Y.Z-win-x64.zip --repo ssantyvzz/NotyStream
```

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11.
- The [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) (x64) — only for the lightweight package.

## Installation and first use

You do not need to register anything on Twitch: just sign in.

1. Download the `.zip`. Before extracting it, right-click the file → **Properties** → **Unblock**. Extract it to a fixed folder, for example `C:\Apps\NotyStream`.
2. Run `NotyStream.exe`. If Windows shows a SmartScreen warning it is because the app is not code-signed yet: choose **More info → Run anyway**.
3. Twitch opens in your browser: sign in and authorize the app. It only asks for permission to **read the channels you follow** (`user:read:follows`).
4. Done: an icon appears in the system tray (on Windows 11 it may be inside the **^** arrow).

If the session expires (for example after a month with the computer off) the app tells you with a notification, and one click signs you in again.

### Advanced: use your own Twitch application

If you prefer not to use the bundled application, register your own in the [Twitch developer console](https://dev.twitch.tv/console) (**OAuth Redirect URL:** `http://localhost`, **Category:** Application Integration) and write its `ClientId` in `%AppData%\NotyStream\settings.json`. If your application is *Confidential*, add its `ClientSecret` too; with *Public* it is not needed.

## Usage

- **Left click** on the icon: list of live channels.
- **Right click:** menu with **Live now**, **Settings**, **Pause notifications**, **Sign in with Twitch** and **Exit**.
- **Settings → General → Language:** Automatic (Windows language), English or Español.

## Data and privacy

Everything is stored only on your computer, in `%AppData%\NotyStream\`:

| File | Content |
|---|---|
| `settings.json` | Settings: interval, sound, language, muted channels, own Client ID (secret encrypted) |
| `user_token.dat` | Your Twitch session token (encrypted) |
| `notified.json` | Streams already announced, so they are not repeated |
| `notification.wav` | Your custom sound, if you chose one |
| `cache\avatars\` | Reduced profile pictures of the streamers (renewed every 7 days) |
| `log.txt` | Events and errors (never includes tokens) |

The app only talks to Twitch: `id.twitch.tv` and `api.twitch.tv` to sign in, read the channels you follow and query which are live, and Twitch's content network to download profile pictures. If update checks are enabled it also queries `api.github.com` once a day to see whether a new version exists. Encryption is tied to your Windows user: encrypted files cannot be read on another computer or account. The Client ID bundled in the program is public: it identifies the application, not your account, and grants no access by itself.

## Troubleshooting

- **I cannot see the icon:** look inside the **^** arrow of the tray and drag it to the taskbar to keep it visible.
- **No notifications arrive:** check that Windows is not in *Do not disturb* or focus mode, that notifications are allowed for the app and that notifications are not paused. A custom sound is played by the app, so it can sound even if the visual notification is hidden.
- **A notification has no avatar:** the picture may not have been downloaded yet; the list and later notifications will have it.
- **“Session expired”:** use **Sign in with Twitch** in the tray menu.
- **Something fails:** open **Settings → About → Open log**.
- **“Already running”:** only one instance is allowed; look for the icon in the tray.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

The Twitch Client ID bundled in `Services/AppInfo.cs` belongs to this project. If you fork it, register your own **Public** application in the Twitch console and put its Client ID in `DefaultClientId` (a Public Client ID is not secret; never put a Client Secret in the code), and your repository in `GitHubRepo`.

## Releases

Pushing a tag `vX.Y.Z` that matches `<Version>` in `NotyStream.csproj` starts the **Release** workflow: it builds the lightweight and standalone packages, computes their SHA-256, attests the build provenance and creates the GitHub release.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for the code style, the bilingual comment standard, how translations work and the commit conventions.

## License

The code and the bundled sounds are distributed under the MIT license. See `LICENSE` and `Resources/Sounds/CREDITS.md`.
