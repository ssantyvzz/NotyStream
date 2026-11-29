# Twitch Notifier

App ligera para Windows que vive en la bandeja del sistema y te avisa con notificaciones nativas cuando los canales que sigues en Twitch inician directo. No necesita tener el navegador abierto.

> Proyecto personal. No está afiliado ni respaldado por Twitch. «Twitch» es una marca registrada de Twitch Interactive, Inc.

## Características

- Notificaciones nativas de Windows al empezar un directo; al hacer clic se abre el canal.
- Usa automáticamente la lista de canales que sigues en tu cuenta.
- Ventana de configuración con:
  - **Canales:** lista con buscador para elegir de cuáles recibir avisos.
  - **General:** intervalo de consulta, inicio con Windows y pausa temporal de avisos.
  - **Sonido:** sonido propio (`.wav`) o el de Windows.
  - **Cuenta:** ver con qué cuenta estás conectado y cerrar sesión.
  - **Acerca de:** versión y accesos a la carpeta de datos y al registro.
- Un solo aviso por directo, también después de reiniciar la app.
- Al iniciar por primera vez no te avisa de los directos que ya estaban en curso.
- El token y el Client Secret se guardan cifrados (DPAPI de Windows).
- Registro de errores en un archivo de texto.

## Requisitos

- Windows 10 versión 2004 (build 19041) o superior, o Windows 11.
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) (x64).

## Instalación y primer uso

1. Descarga el `.zip` desde la sección **Releases** y extráelo en una carpeta fija, por ejemplo `C:\Apps\TwitchNotifier`.
2. Registra tu propia aplicación en la [consola de desarrolladores de Twitch](https://dev.twitch.tv/console):
   - **OAuth Redirect URL:** `http://localhost`
   - **Category:** Application Integration
   - **Client Type:** *Confidential* (es con el que está probada la app). Con *Public* el Client Secret no debería hacer falta, pero no lo he probado.
   - Guarda el **Client ID** y genera un **Client Secret**.
3. Ejecuta `TwitchNotifier.exe` una vez. Creará el archivo `%AppData%\TwitchNotifier\settings.json` y abrirá esa carpeta.
4. Edita `settings.json`, pon tu `ClientId` y tu `ClientSecret`, guarda y vuelve a abrir la app. Al leerlo, el secret se vuelve a guardar cifrado.
5. Se abrirá Twitch en el navegador para que autorices la app. Solo pide permiso de **lectura de los canales que sigues** (`user:read:follows`).
6. Listo: aparecerá un ícono en la bandeja del sistema (en Windows 11, quizá dentro de la flecha **^**).

Clic derecho en el ícono para abrir **Configuración**, **Pausar avisos** o **Salir**. El doble clic abre la configuración.

## Datos y privacidad

Todo se guarda solo en tu equipo, en `%AppData%\TwitchNotifier\`:

| Archivo | Contenido |
|---|---|
| `settings.json` | Client ID, Client Secret (cifrado), intervalo, sonido y canales silenciados |
| `user_token.dat` | Token de tu sesión de Twitch (cifrado) |
| `notified.json` | Directos ya avisados, para no repetirlos |
| `notification.wav` | Tu sonido personalizado, si elegiste uno |
| `log.txt` | Registro de eventos y errores (no incluye tokens) |

La app solo se comunica con Twitch (`id.twitch.tv` y `api.twitch.tv`) para iniciar sesión, leer los canales que sigues y consultar cuáles están en vivo. El cifrado está ligado a tu usuario de Windows: los archivos cifrados no se pueden leer en otro equipo u otra cuenta.

## Problemas frecuentes

- **No veo el ícono:** búscalo en la flecha **^** de la bandeja y arrástralo a la barra si quieres verlo siempre.
- **No llegan avisos:** revisa que Windows no tenga activado *No molestar* o el asistente de concentración, y que las notificaciones estén permitidas para la app. Ten en cuenta que el sonido propio lo reproduce la app, así que puede sonar aunque el aviso visual esté oculto.
- **«La sesión expiró»:** usa **Iniciar sesión con Twitch** en el menú de la bandeja.
- **Algo falla:** abre **Configuración → Acerca de → Abrir registro (log)**.
- **«Ya se está ejecutando»:** solo se permite una instancia; busca el ícono en la bandeja.

## Compilar desde el código

Requiere el [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

El ejecutable queda en la carpeta `publish`.

## Licencia

Consulta el archivo `LICENSE`.
