# Créditos de los sonidos

Todos los sonidos incluidos en NotyStream son **originales del proyecto**: se generaron por síntesis
(sin muestras ni material de terceros) y se distribuyen bajo la misma licencia MIT que el código.

| Archivo | Nombre en la app | Descripción |
|---|---|---|
| `chime.wav` | Campanilla | Dos notas ascendentes con un eco suave |
| `ping.wav` | Ping | Una nota limpia y corta |
| `rise.wav` | Ascenso | Arpegio de tres notas |
| `start.wav` | Inicio | Glissando ascendente que termina en un acorde de campana |
| `positive.wav` | Positivo | «Ta-ta-taaa» con acorde mayor |
| `option.wav` | Opción | «Pop» breve de interfaz con cola suave |
| `back.wav` | Atrás | Dos notas descendentes y redondeadas |
| `remove.wav` | Quitar | Descenso rápido con soplido y golpe grave |
| `digital.wav` | Digital | Tres pitidos retro de onda cuadrada suavizada |
| `elevator.wav` | Ascensor | «Ding» cálido de campana con caída larga |
| `magic.wav` | Magia | Escala brillante con destellos y velo agudo |

## Cómo se hicieron

- `tools/generate_sounds.py` genera `start`, `positive`, `option`, `back`, `remove`, `digital`, `elevator` y `magic`.
- `tools/normalize_sounds.py` los pasa a mono, recorta el silencio y iguala su volumen a −17 LUFS.
- `chime`, `ping` y `rise` se crearon con las mismas técnicas en una versión anterior del generador.

## Sonido propio

El archivo `.wav` que cada persona elige como sonido personalizado se copia a su carpeta de datos y no forma
parte de este repositorio ni de la aplicación.
