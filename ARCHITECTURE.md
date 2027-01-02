# Arquitectura

Dos `.exe` autocontenidos sobre .NET 10: la ventana (WPF) y `copia.exe`, la línea de comandos. No hay servicio en segundo plano.

```
src/CopiaInteligente (ventana)     src/Cli (copia.exe)
        └───────────────┬───────────────┘
src/Comun             (ajustes, contraseñas, conexiones, comparar y sincronizar todos, buscar, copias programadas)
        │
src/Motor             (comparar, copiar, versiones, copia.md, recomendar)
        │ IAlmacen
   Carpeta (disco y SMB)   Sftp (SSH.NET)
```

El motor no conoce la interfaz ni pregunta nada: lanza excepciones (`HuellaNoConfiada`, `AccesoDenegado`, `ProyectoReservado`, `ProyectoBloqueado`, `DestinoNoDisponible`) y deciden la ventana o la línea de comandos.

Lo que hacen las dos va en `Motor` o en `Comun`, nunca repetido. Las órdenes y opciones de `copia.exe` se definen una sola vez, en `src/Motor/Manual.cs`: de ahí salen la comprobación de lo escrito, la ayuda y el manual de `copia.md`. Las dos pueden estar abiertas a la vez: la ventana vigila `ajustes.json` y el motor bloquea cada proyecto mientras copia.

**Copias programadas** (`Programacion.cs`): el horario es una tarea de Windows en la carpeta `Copia inteligente`, que se maneja por COM (`Schedule.Service`). A su hora, Windows abre `CopiaInteligente.exe --programada [ruta]`, que copia sin ventana con `Todos.Sincronizar`, anota el resultado en `datos/programadas.json` y avisa si hay algo que revisar. `datos/programada.lock` evita que dos coincidan. Cada copia del programa solo ve sus tareas y las que apuntan a un `.exe` que ya no existe.

**Carpetas de los destinos** (`Remotas.cs`): `Sincronizador.Inventario` lista las carpetas de un destino y lee su `copia.md`, sin las del programa (`_`) ni las del servidor (`@`, `#`, `.`, `$`). `Remotas.Juntar` las cruza con la lista de este equipo y `Remotas.Anadir` deja una en la lista. La copia la hace `Todos.Sincronizar`.

## Recorrido de una sincronización

1. `Conexiones.Abrir` prueba los destinos por prioridad. Una huella SFTP cambiada detiene todo: no pasa al segundo destino.
2. `Sincronizador.Comparar` cruza tres estados: este equipo, el destino y la última sincronización común. Mira tamaño y fecha, y usa SHA-256 solo en caso de duda, o siempre si se compara por contenido. Lo que no se copia depende de la clase que diga `copia.md` (`Sincronizador.Filtro`).
   Avisa de cada archivo con `Mirada`, y la pantalla `Comparador` lo dibuja. Si acaba antes, la animación se alarga hasta 1,5 s como mucho.
3. `Recomendador` lee los `.md` y añade una orientación. Nunca cambia la acción de un archivo.
   `Sincronizador.Orientar` adapta el plan si se elige traer o llevar.
4. `Sincronizador.Aplicar` bloquea el proyecto, guarda la versión anterior y escribe con nombre temporal, comprueba y renombra. Copia varios archivos a la vez (`Hilos`).
5. Se escriben el historial en `copia.md` y el nuevo estado común.

## Qué hay en cada sitio

| Lugar | Contenido |
|---|---|
| `<destino>/<proyecto>/` | Los archivos tal cual, y `copia.md` |
| `<destino>/LEEME-IA.md` | Explica el destino a cualquier IA |
| `<destino>/_versiones/<proyecto>/<fecha>/` | Versiones sustituidas en el destino, con `LEEME-IA.md` |
| `<destino>/_copia-inteligente/` | Identificador del destino, bloqueos y autoría |
| `datos/` junto al `.exe` | `ajustes.json`, estado común y `_versiones/` de este equipo |

El estado común se guarda por proyecto e identificador de destino. Por eso cambiar la prioridad o la vía de acceso no confunde un destino con otro.

## Límites conocidos

- SFTP verifica el tamaño tras subir; no vuelve a leer el archivo. Sus fechas tienen precisión de segundos.
- Si se usan dos servidores distintos, el que no se usa se queda atrasado.
- Renombrar un proyecto en Destinos crea una carpeta nueva en el destino; la anterior no se mueve ni se borra.
