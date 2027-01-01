# Seguridad

## Contraseñas y servidores

- La contraseña SFTP se guarda cifrada con DPAPI si lo marcas; si no, solo dura mientras el programa está abierto. Cualquier programa que se ejecute con tu usuario de Windows podría descifrarla.
- La primera vez se pide confirmar la huella del servidor, antes de enviar la contraseña. Si cambia, la conexión se corta y hay que aceptarla en **Destinos… > Probar conexión**.
- `copia.exe` no acepta contraseñas como argumento, porque quedarían en el historial de la terminal. Las pide ocultas, y si no hay nadie delante termina con un error. Una huella cambiada solo se acepta en la ventana.
- En SMB el programa no pide ni guarda credenciales.
- «Sincronizar todos» no borra, no resuelve conflictos y no se salta reservas ni bloqueos, tampoco con `--si`.
- Las copias programadas hacen lo mismo, con tu usuario y sin permisos de administrador. No preguntan: si falta una contraseña o cambia la huella de un servidor, no conectan y avisan. La tarea de Windows contiene la ruta del proyecto, pero ninguna contraseña.
- Sin `--si`, `copia.exe` pregunta antes de copiar; sin `--borrar`, no propaga borrados. La reserva y el sentido de `copia.md` no se pueden saltar desde ahí.
- `copia.md` y `LEEME-IA.md` no incluyen contraseñas, usuarios ni direcciones. Sí incluyen el nombre de los equipos.
- Para enseñar el icono de un proyecto se abre un `.ico` o `.png` suyo de menos de 2 MB. No se descargan los que solo están en la nube.
- `ajustes.json` contiene en claro servidores, usuarios y rutas. No lo publiques: para dar el programa a alguien, usa el `.zip` de `dist/`.
- `distribuir/empaquetar.ps1` no incluye `datos/` y se detiene si los `.exe` llevan rutas del equipo donde se compilan. El programa no está firmado.

## Actualizaciones

- Al abrirse, la ventana consulta a `api.github.com` las versiones publicadas. No envía datos tuyos, pero GitHub ve la dirección IP, como en cualquier visita. `copia.exe` solo consulta con `copia actualizar`.
- Nada se instala sin confirmarlo. Solo se acepta un `.zip` de este repositorio cuyo SHA-256 coincida con el que da GitHub y cuyos `.exe` sean de esa versión.
- Eso detecta una descarga dañada o cambiada por el camino, no una cuenta de GitHub robada: quien pueda publicar en el repositorio puede actualizar los programas. Protege la cuenta con doble factor.

## Qué no se copia

`.git`, `.env` y variantes, `*.pem`, `*.key`, `*.pfx`, `*.p12`, `*.ppk`, `*.kdbx`, claves `id_*` y `.credentials.json`. La lista completa está en `src/Motor/Exclusiones.cs`.

**Se guía por el nombre, no por el contenido:** una contraseña escrita dentro de un archivo normal sí se copia. Los archivos no se cifran en el destino.

## Protección de los datos

Versión anterior durante 7 días, escritura con nombre temporal, bloqueo por proyecto y confirmación para borrar, saltar una reserva o quitar un bloqueo. No sustituye a una copia de seguridad.

## Antes de cerrar una tarea

Esta búsqueda debe salir vacía:

```bash
grep -rniE '(password|passwd|contraseña|token|secret|api[_-]?key)[[:space:]]*[:=][[:space:]]*[^[:space:]]{6,}|BEGIN [A-Z ]*PRIVATE KEY' . --exclude-dir=dist
```
