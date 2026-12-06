# NotyStream

App ligera para Windows que vive en la bandeja del sistema y te avisa con notificaciones nativas cuando los canales que sigues en Twitch inician directo. También te muestra quién está en directo ahora mismo. No necesita tener el navegador abierto.

> Proyecto personal. No está afiliado ni respaldado por Twitch. «Twitch» es una marca registrada de Twitch Interactive, Inc.

[English](README.md)

## Características

- Notificaciones nativas de Windows al empezar un directo, con el avatar del streamer; al hacer clic se abre el canal.
- **Lista de canales en directo:** quién está en vivo ahora, con categoría, título, espectadores y tiempo en directo. Un clic en una fila abre el streaming.
- Usa automáticamente la lista de canales que sigues en tu cuenta.
- **Ventana de configuración:**
  - **General:** intervalo de consulta, inicio con Windows, idioma y pausa temporal de avisos.
  - **Canales:** lista con buscador para elegir de cuáles recibir avisos.
  - **Sonido:** once sonidos incluidos, el de Windows o un archivo `.wav` propio.
  - **Cuenta:** ver con qué cuenta estás conectado y cerrar sesión.
  - **Acerca de:** versión, búsqueda de actualizaciones y accesos a la carpeta de datos y al registro.
- Interfaz en **inglés y español**; sigue el idioma de Windows o puedes elegirlo.
- Pausa temporal de avisos; al reanudar te avisa de los directos que empezaron mientras tanto (opcional).
- Aviso de prueba para comprobar el sonido y el avatar.
- Si la sesión de Twitch caduca, te avisa con una notificación y un clic para volver a iniciar sesión.
- Búsqueda de actualizaciones en GitHub, una vez al día y desactivable. La app nunca se actualiza sola: te lleva a la página de la release.
- Un solo aviso por directo, también después de reiniciar la app.
- Al iniciar por primera vez no te avisa de los directos que ya estaban en curso.
- El token y el Client Secret se guardan cifrados (DPAPI de Windows).
- Registro de errores en un archivo de texto.

## Descarga

Descarga el `.zip` desde la sección **Releases**:

| Paquete | Cuándo elegirlo |
|---|---|
| `NotyStream-X.Y.Z-win-x64.zip` | Ligero. Requiere el [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download). |
| `NotyStream-X.Y.Z-win-x64-standalone.zip` | Autónomo: incluye .NET, no hay que instalar nada. Pesa bastante más. |

Cada release indica el SHA-256 de ambos archivos. Los paquetes los compila GitHub Actions desde la etiqueta de la release, y puedes comprobar su procedencia con la [CLI de GitHub](https://cli.github.com/):

```powershell
gh attestation verify .\NotyStream-X.Y.Z-win-x64.zip --repo ssantyvzz/NotyStream
```

## Requisitos

- Windows 10 versión 2004 (build 19041) o superior, o Windows 11.
- El [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) (x64) — solo para el paquete ligero.

## Instalación y primer uso

No necesitas registrar nada en Twitch: solo iniciar sesión.

1. Descarga el `.zip`. Antes de extraerlo, haz clic derecho sobre el archivo → **Propiedades** → **Desbloquear**. Extráelo en una carpeta fija, por ejemplo `C:\Apps\NotyStream`.
2. Ejecuta `NotyStream.exe`. Si Windows muestra un aviso de SmartScreen, es porque la app aún no está firmada digitalmente: elige **Más información → Ejecutar de todas formas**.
3. Se abrirá Twitch en el navegador: inicia sesión y autoriza la app. Solo pide permiso de **lectura de los canales que sigues** (`user:read:follows`).
4. Listo: aparecerá un ícono en la bandeja del sistema (en Windows 11, quizá dentro de la flecha **^**).

Si la sesión caduca (por ejemplo, tras un mes con el equipo apagado), la app te avisa con una notificación y basta un clic para volver a iniciar sesión.

### Avanzado: usar tu propia aplicación de Twitch

Si prefieres no usar la aplicación incluida, registra la tuya en la [consola de desarrolladores de Twitch](https://dev.twitch.tv/console) (**OAuth Redirect URL:** `http://localhost`, **Category:** Application Integration) y escribe su `ClientId` en `%AppData%\NotyStream\settings.json`. Si tu aplicación es de tipo *Confidential*, añade también su `ClientSecret`; con *Public* no hace falta.

## Uso

- **Clic izquierdo** en el ícono: lista de canales en directo.
- **Clic derecho:** menú con **En directo ahora**, **Configuración**, **Pausar avisos**, **Iniciar sesión con Twitch** y **Salir**.
- **Configuración → General → Idioma:** Automático (idioma de Windows), English o Español.

## Datos y privacidad

Todo se guarda solo en tu equipo, en `%AppData%\NotyStream\`:

| Archivo | Contenido |
|---|---|
| `settings.json` | Ajustes: intervalo, sonido, idioma, canales silenciados, Client ID propio (secret cifrado) |
| `user_token.dat` | Token de tu sesión de Twitch (cifrado) |
| `notified.json` | Directos ya avisados, para no repetirlos |
| `notification.wav` | Tu sonido personalizado, si elegiste uno |
| `cache\avatars\` | Fotos de perfil reducidas de los streamers (se renuevan cada 7 días) |
| `log.txt` | Registro de eventos y errores (no incluye tokens) |

La app solo se comunica con Twitch: `id.twitch.tv` y `api.twitch.tv` para iniciar sesión, leer los canales que sigues y consultar cuáles están en vivo, y la red de contenidos de Twitch para descargar las fotos de perfil. Si la búsqueda de actualizaciones está activada, consulta además `api.github.com` una vez al día para ver si hay una versión nueva. El cifrado está ligado a tu usuario de Windows: los archivos cifrados no se pueden leer en otro equipo u otra cuenta. El Client ID incluido en el programa es público: identifica a la aplicación, no a tu cuenta, y no da acceso a nada por sí solo.

## Problemas frecuentes

- **No veo el ícono:** búscalo en la flecha **^** de la bandeja y arrástralo a la barra si quieres verlo siempre.
- **No llegan avisos:** revisa que Windows no tenga activado *No molestar* o el asistente de concentración, que las notificaciones estén permitidas para la app y que los avisos no estén en pausa. Ten en cuenta que el sonido propio lo reproduce la app, así que puede sonar aunque el aviso visual esté oculto.
- **Un aviso sale sin avatar:** puede que la foto aún no se hubiera descargado; la lista y los siguientes avisos ya la tendrán.
- **«La sesión expiró»:** usa **Iniciar sesión con Twitch** en el menú de la bandeja.
- **Algo falla:** abre **Configuración → Acerca de → Abrir registro (log)**.
- **«Ya se está ejecutando»:** solo se permite una instancia; busca el ícono en la bandeja.

## Compilar desde el código

Requiere el [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

El Client ID de Twitch incluido en `Services/AppInfo.cs` pertenece a este proyecto. Si haces un fork, registra tu propia aplicación **Public** en la consola de Twitch y pon su Client ID en `DefaultClientId` (un Client ID Public no es secreto; nunca pongas un Client Secret en el código) y tu repositorio en `GitHubRepo`.

## Releases

Subir una etiqueta `vX.Y.Z` que coincida con `<Version>` de `NotyStream.csproj` inicia el flujo **Release**: compila los paquetes ligero y autónomo, calcula su SHA-256, certifica la procedencia de la compilación y crea la release en GitHub.

## Contribuir

Consulta [CONTRIBUTING.md](CONTRIBUTING.md): estilo de código, estándar de comentarios bilingües, cómo funcionan las traducciones y convenciones de commits.

## Licencia

El código y los sonidos incluidos se distribuyen bajo la licencia MIT. Consulta `LICENSE` y `Resources/Sounds/CREDITS.md`.
