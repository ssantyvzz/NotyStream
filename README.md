# NotyStream

App ligera para Windows que vive en la bandeja del sistema y te avisa con notificaciones nativas cuando los canales que sigues en Twitch inician directo. También te muestra quién está en directo ahora mismo. No necesita tener el navegador abierto.

> Proyecto personal. No está afiliado ni respaldado por Twitch. «Twitch» es una marca registrada de Twitch Interactive, Inc.

## Descarga

| Paquete | Cuándo elegirlo |
|---|---|
| `NotyStream-X.Y.Z-win-x64.zip` | Ligero. Requiere el [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download). |
| `NotyStream-X.Y.Z-win-x64-standalone.zip` | Autónomo: incluye .NET, no hay que instalar nada. Pesa bastante más. |

## Características

- Notificaciones nativas de Windows al empezar un directo, con el avatar del streamer; al hacer clic se abre el canal.
- **Lista de canales en directo:** quién está en vivo ahora, con categoría, título, espectadores y tiempo en directo. Un clic en una fila abre el streaming.
- Usa automáticamente la lista de canales que sigues en tu cuenta.
- Pausa temporal de avisos; al reanudar te avisa de los directos que empezaron mientras tanto (opcional).
- Botón de aviso de prueba para comprobar el sonido y el avatar.
- Si la sesión de Twitch caduca, te avisa con una notificación y un clic para volver a iniciar sesión.
- Búsqueda de actualizaciones en GitHub, una vez al día y desactivable. La app nunca se actualiza sola: te lleva a la página de la release.
- Ventana de configuración con:
  - **Canales:** lista con buscador para elegir de cuáles recibir avisos.
  - **General:** intervalo de consulta, inicio con Windows y pausa temporal de avisos.
  - **Sonido:** Elige entre sondios incluidos, un sonido propio (`.wav`) o el de Windows.
  - **Cuenta:** ver con qué cuenta estás conectado y cerrar sesión.
  - **Acerca de:** versión y accesos a la carpeta de datos y al registro.
- Un solo aviso por directo, también después de reiniciar la app.
- Al iniciar por primera vez no te avisa de los directos que ya estaban en curso.
- El token y el Client Secret se guardan cifrados (DPAPI de Windows).
- Registro de errores en un archivo de texto.

## Requisitos

- Windows 10 versión 2004 (build 19041) o superior, o Windows 11.
- SOLO PAQUETE LIGERO [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download) (x64).

## Instalación y primer uso

No necesitas registrar nada en Twitch: solo iniciar sesión.

1. Descarga el `.zip` desde la sección **Releases**. Antes de extraerlo, haz clic derecho sobre el archivo → **Propiedades** → **Desbloquear**. Extráelo en una carpeta fija, por ejemplo `C:\Apps\NotyStream`.
2. Ejecuta `NotyStream.exe`. Si Windows muestra un aviso de SmartScreen, es porque la app aún no está firmada digitalmente: elige **Más información → Ejecutar de todas formas**.
3. Se abrirá Twitch en el navegador: inicia sesión y autoriza la app. Solo pide permiso de **lectura de los canales que sigues** (`user:read:follows`).
4. Listo: aparecerá un ícono en la bandeja del sistema (en Windows 11, quizá dentro de la flecha **^**).

Si la sesión caduca (por ejemplo, tras un mes con el equipo apagado), la app te avisa con una notificación y basta un clic para volver a iniciar sesión.

### Avanzado: usar tu propia aplicación de Twitch

Si prefieres no usar la aplicación incluida, registra la tuya en la [consola de desarrolladores de Twitch](https://dev.twitch.tv/console) (**OAuth Redirect URL:** `http://localhost`, **Category:** Application Integration) y escribe su `ClientId` en `%AppData%\NotyStream\settings.json`. Si tu aplicación es de tipo *Confidential*, añade también su `ClientSecret`; con *Public* no hace falta.


## Uso

- **Clic izquierdo** en el ícono: lista de canales en directo.
- **Clic derecho:** menú con **En directo ahora**, **Configuración**, **Pausar avisos**, **Iniciar sesión con Twitch** y **Salir**.

## Datos y privacidad

Todo se guarda solo en tu equipo, en `%AppData%\NotyStream\`:

| Archivo | Contenido |
|---|---|
| `settings.json` | Client ID, Client Secret (cifrado), intervalo, sonido y canales silenciados |
| `user_token.dat` | Token de tu sesión de Twitch (cifrado) |
| `notified.json` | Directos ya avisados, para no repetirlos |
| `notification.wav` | Tu sonido personalizado, si elegiste uno |
| `cache\avatars\` | Fotos de perfil reducidas de los streamers en directo (se renuevan cada 7 días) |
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

Requiere el [.NET 10 SDK](https://dotnet.microsoft.com/download) y una aplicación de Twitch de tipo **Public** (en la consola de desarrolladores: **OAuth Redirect URL** `http://localhost`, **Client Type** *Public*).

1. En `Services/AppInfo.cs`, pon su Client ID en `DefaultClientId` (un Client ID Public no es secreto) y tu repositorio en `GitHubRepo`. No pongas nunca un Client Secret en el código. Si dejas `DefaultClientId` con el valor de ejemplo, la app pedirá el `ClientId` en `settings.json` al arrancar.
2. Publica:

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:DebugType=none -o publish
```

El ejecutable queda en la carpeta `publish`.


## Licencia

Distribuido bajo la licencia MIT. Consulta el archivo `LICENSE`.
El código y los sonidos incluidos se distribuyen bajo la licencia MIT. Consulta `LICENSE` y `Resources/Sounds/CREDITS.md`.