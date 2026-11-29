# Twitch Notifier

App ligera para Windows que vive en la bandeja del sistema y te avisa con
notificaciones nativas cuando los canales que sigues inician directo.
Proyecto personal, no afiliado a Twitch.

## Características
- Avisos de los canales que sigues, sin abrir el navegador
- Ventana para elegir de qué canales recibir avisos
- Sonido personalizado (.wav)
- Inicio automático con Windows
- Un solo aviso por directo, también tras reiniciar

## Requisitos
- Windows 10 (1809) o superior
- .NET 8 Desktop Runtime

## Configuración
1. Crea una aplicación en https://dev.twitch.tv/console
   (Redirect URL: `http://localhost`, Client Type: Public).
2. Ejecuta la app una vez: creará `%AppData%\TwitchNotifier\settings.json`.
3. Pon tu Client ID en ese archivo y vuelve a abrir la app.
4. Autoriza el acceso en el navegador (solo lectura de tus canales seguidos).

## Privacidad
Los datos se guardan solo en tu equipo, en `%AppData%\TwitchNotifier\`.
La app solo lee la lista de canales que sigues.

## Compilar
`dotnet publish -c Release -r win-x64 --self-contained false`