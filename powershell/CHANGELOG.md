# Cambios de la versión en PowerShell

Tiene su propia numeración, aparte de la del programa.

## [0.1.2] - 2027-01-02

- Las reservas acaban solas: al elegir **Ser líder** se indica hasta cuándo, y se proponen las 20:00 de hoy. Así nadie deja un proyecto bloqueado por olvido.
- **Cambiar hora de fin** alarga o acorta una reserva tuya, también las antiguas que no tenían hora.

## [0.1.1] - 2027-01-02

- Sigue las mismas reglas que Copia inteligente: lee igual `copia.md` y no copia los mismos archivos.
- Recuerda cómo quedó cada archivo en la última subida. Distingue lo que has cambiado tú, lo que ha cambiado en el NAS, lo borrado allí y los conflictos. Antes solo miraba qué fecha era más reciente.
- Guarda en `_versiones` lo que sustituye, durante 7 días, y se puede recuperar desde el programa.
- Usa el mismo bloqueo que el programa: los dos no pueden copiar el mismo proyecto a la vez.
- Cada subida queda en el historial de `copia.md`.
- Un corte durante la subida ya no deja un archivo a medias.
- La sesión y las carpetas están en `ajustes.json`, fuera del código.
- Se quitan los sincronizadores en los dos sentidos (SFTP y SMB): no miraban `copia.md` y podían pisar cambios sin guardar la versión anterior.

## [0.1.0] - 2026-12-09

- Primera versión, hecha en un proyecto aparte. Fecha aproximada.
