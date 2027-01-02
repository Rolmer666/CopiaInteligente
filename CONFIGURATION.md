# Configuración

## Ajustes del programa

Se cambian desde la ventana o con `copia.exe` y se guardan en `datos/ajustes.json`, junto al `.exe`. Si el archivo se daña, se conserva una copia `.danado-<fecha>` y se empieza de cero.

El horario de las copias programadas no está ahí, sino en el Programador de tareas de Windows, en la carpeta `Copia inteligente`. `datos/programadas.json` guarda el resultado de las últimas 60, y `datos/programada.lock` existe solo mientras se hace una.

| Dato | Notas |
|---|---|
| `Raices` | Carpetas donde buscar proyectos. Al principio, Documentos |
| `Proyectos[].Nombre` | Carpeta en el destino. Debe coincidir en todos los equipos |
| `Proyectos[].Ruta` | Carpeta en este equipo |
| `Proyectos[].Destinos` | Dos, por orden de prioridad |
| `Sueltas` | Conexiones añadidas para mirar qué hay en ellas, aunque no las use ningún proyecto |
| `TraerA` | Dónde se guardó lo último que se trajo de los destinos. Sin valor, donde estén la mayoría de los proyectos |
| `Tema` | `windows`, `claro` u `oscuro`. Hasta la 0.1.8 era `Claro`, que se sigue leyendo |
| `Hilos` | Archivos que se copian a la vez por tipo de conexión (`local`, `smb`, `sftp`). Sin valor, el recomendado |

### Destinos

| Tipo | Hace falta |
|---|---|
| `carpeta` | Ruta completa, `D:\Copias` o `\\servidor\recurso`. Se usa tu sesión de Windows |
| `sftp` | Servidor, puerto, usuario y carpeta. La contraseña se pide al conectar |

Si la carpeta base no existe, el programa pregunta y la crea. El disco, el recurso compartido o el servidor tienen que existir ya.

`Boveda` es la contraseña cifrada y `Huella`, la del servidor confirmado. No las edites a mano.

Para llevar el programa a otro equipo se puede copiar toda la carpeta, pero allí habrá que escribir de nuevo las contraseñas y revisar las rutas.

## `copia.md` de cada proyecto o carpeta

Se cambia en «Opciones», con `copia opciones` o editando el archivo.

| Opción | Valores |
|---|---|
| Clase | `proyecto` o `carpeta normal`. La carpeta normal lo copia todo, salvo «Excluir también», y no tiene tipo, reserva ni notas |
| Tipo | `trabajo` o `personal`. Solo informativo |
| Reservado para | Nombre de un equipo, con hora de fin opcional. Los demás solo pueden bajar |
| Sentido permitido | `cualquiera`, `solo traer` o `solo llevar`. Manda el del destino |
| Equipos por prioridad | Lista de equipos |
| En conflicto | Conservar ambos, o `gana la prioridad` |
| Comparar por | `tamaño y fecha`, o `contenido`: lee todos los archivos en los dos lados |
| Excluir también | Patrones que no se copian |

Los datos se acumulan: el historial y el registro no se recortan, y el apartado «Notas» suma lo que se escriba en cada equipo.

La forma exacta de escribir cada valor está explicada dentro del propio `copia.md`.
