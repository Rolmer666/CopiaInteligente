# Changelog

## [0.1.12] - 2027-01-02

- «Buscar proyectos» mira también en los destinos: enseña qué carpetas hay allí que no estén en este equipo, si son proyecto o carpeta normal y qué equipo hizo la última copia. Se marcan, se elige dónde guardarlas y se traen de una vez, o se añaden a la lista sin copiar nada. Mirar no cambia nada.
- Si aquí ya hay una carpeta con archivos y ese nombre, no se copia nada encima: se añade y se comparan las diferencias.
- En un equipo nuevo basta con añadir la conexión para ver todo lo que se puede traer.
- `copia buscar --destinos` hace lo mismo y da la orden para traer cada carpeta: `copia anadir <carpeta> --destino <conexión> --nombre <nombre> --traer`.
- «Sincronizar todos» comprueba antes de traer que lo nuevo cabe en el disco.
- Nueva descarga aparte, `CopiaInteligente-PowerShell`: sube proyectos a un NAS por SFTP desde equipos sin el programa. Tiene su propia numeración.

## [0.1.11] - 2027-01-01

- Copias programadas: todos los proyectos o solo uno, cada día a una hora, cada varias horas o al iniciar sesión. Se eligen en la sección nueva «Copias programadas», que enseña la próxima copia, el último resultado y las últimas ejecuciones. Se pueden pausar, ejecutar ahora, cambiar y quitar.
- Las hace Windows sin abrir ninguna ventana, aunque el programa esté cerrado. No borran nada, no tocan un proyecto con conflictos y respetan `copia.md`.
- Solo avisan si hay algo que revisar, y como mucho una vez al día por el mismo problema. Al pulsar el aviso se abre el programa.
- `copia programar` hace lo mismo desde la línea de comandos. Sustituye a la receta de PowerShell del manual: si la usabas, borra esa tarea para no copiar dos veces.

## [0.1.10] - 2027-01-01

- «Comparar por contenido», en Revisar diferencias, va en rojo para distinguirlo de «Volver a comparar»: lee todos los archivos y tarda más.

## [0.1.9] - 2027-01-01

- Decidir en bloque al revisar diferencias: sobre todo lo que se ve en la lista o solo sobre las líneas marcadas. Un borrado se puede propagar, recuperar o dejar; en un conflicto puede quedar el de este equipo, el del remoto, el más reciente o los dos. Hay «Deshacer».
- La lista se filtra también por carpeta o nombre.
- El menú de cada línea dice lo que quieres conseguir. En un borrado ya no ofrece «Llevar» y «Traer», que significaban lo contrario según el lado.
- Antes de copiar se enseña qué se borra en cada lado y en qué conflictos queda una sola versión.
- Actualizaciones: al abrirse mira en GitHub si hay una versión nueva, enseña las mejoras y pregunta si se instala ahora, al cerrar o no. Comprueba la descarga y, si algo falla, sigue la versión anterior.
- Tema: como Windows, claro u oscuro. Quien ya usaba el programa conserva el suyo.
- `copia.exe`: `--recuperar`, `--conflictos reciente`, `--en <carpeta>`, `copia actualizar` y `copia tema`.

La 0.1.8 no sabe actualizarse: esta versión hay que ponerla a mano, sustituyendo los dos `.exe`.

## [0.1.8] - 2027-01-01

- Carpetas normales, que no son proyectos: fotos, documentos o lo que sea. Al añadir una carpeta eliges qué es. Una carpeta normal lo copia todo, salvo lo que tú excluyas; si se ven archivos con claves, avisa y ofrece dejarlos fuera.
- La lista se llama «Proyectos y carpetas», enseña qué es cada uno y permite ver solo unos u otros. Se puede cambiar después en «Opciones».
- El `copia.md` de una carpeta normal es más corto: sin tipo, reserva, notas ni manual. Tiene sentido permitido, equipo principal y exclusiones, como un proyecto.
- Comparar por contenido: ve los archivos que cambian sin cambiar de tamaño ni de fecha. Una vez, con el botón de las diferencias o `--por-contenido`; siempre, en «Opciones» o con `copia opciones --comparar contenido`.
- `copia anadir --clase carpeta` y `copia opciones --clase carpeta`.
- **Actualiza todos los equipos.** La 0.1.7 y anteriores tratan una carpeta normal como un proyecto y no copian todo.

## [0.1.7] - 2027-01-01

- «Sincronizar todos», después de «Comparar todos»: enseña qué se copia y qué no, y por qué, y pide una sola confirmación. Copia los proyectos de uno en uno y se puede parar. No borra, no resuelve conflictos y respeta la reserva y el sentido de cada `copia.md`. Un proyecto con conflictos no se toca, salvo que elijas copiar lo demás.
- `copia sincronizar --todos` hace lo mismo desde la línea de comandos.
- «Elegir proyectos» ocupa todo el ancho: por cada proyecto, cuántos archivos hay por llevar, por traer y en conflicto, la última copia, el destino, el tipo y la reserva. «Más» enseña el detalle y el resto de acciones.
- Terminal, manual, qué protege, tema y consumo pasan abajo a la izquierda. La demostración solo sale si no hay proyectos.
- «Buscar proyectos» separa los que ya están en la aplicación, arriba, de los que faltan por añadir. `copia buscar` usa el mismo orden.
- Distribuible: un `.zip` con el programa, las instrucciones y las licencias de terceros. Los `.exe` ya no llevan dentro rutas del equipo donde se compilan.
- Manual: apartado «Automatizar», con ejemplos para copiar al terminar una tarea o a una hora fija. Una IA solo puede usar `--si` en la orden que autoricen las notas de `copia.md`.

## [0.1.6] - 2027-01-01

- «Volver a comparar» en Revisar diferencias. Dice la hora de la comparación y qué ha cambiado desde la anterior, conserva el sentido elegido y avisa si se van a perder acciones cambiadas a mano. Si se cancela, sigue valiendo la anterior.
- Cada proyecto enseña su propio icono, si tiene uno en `.ico` o `.png`. Si no, sus iniciales.
- «Buscar proyectos» dice el estado de cada uno y qué toca hacer, con filtros. «Comparar los añadidos» lo actualiza sin copiar nada. `copia buscar` también lo dice.
- Conexiones más claras: delante va el tipo (SMB, SFTP o Local). La prioridad 1 va en verde y la 2, en ámbar.

## [0.1.5] - 2027-01-01

- «Comparar todos»: compara todos los proyectos sin copiar nada, dos a la vez, y pone primero los que tienen conflictos o cambios. Se puede filtrar y cancelar.
- Destinos: el desplegable ofrece las conexiones ya configuradas, con su contraseña si estaba guardada. Al cambiar una que usan varios proyectos, pregunta si se cambia solo en este o en todos.
- Línea de comandos, `copia.exe`: hace lo mismo que la ventana y usa los mismos ajustes. Su manual está en cada `copia.md`, en la ventana y en `copia ayuda`.
- La ventana recoge sola los ajustes que se cambien desde la línea de comandos.
- No deja poner el mismo destino en las dos prioridades.

El manual se añade al `copia.md` de un proyecto al guardar sus opciones o en su próxima copia. Instala esta versión en todos los equipos.

## [0.1.4] - 2027-01-01

- «Opciones del proyecto»: las opciones y las notas de `copia.md` se eligen desde la ventana, y se ve cómo queda el archivo antes de guardarlo. Lo escrito a mano y el historial se conservan.
- Si las opciones se cambiaron en este equipo y en el destino, se elige cuáles valen. Antes había que igualar los archivos a mano.
- «Hilos de copia»: cuántos archivos se copian a la vez, con un valor recomendado para disco local (8), SMB (6) y SFTP (6). Antes eran 6 siempre.
- «Historial y versiones» es una sola lista: de qué proyecto es, qué guardó cada copia, hasta cuándo se puede recuperar y desde qué equipo. Se puede ver sin comparar antes.
- Corregido: si `copia.md` cambiaba en este equipo entre comparar y copiar, el cambio se perdía. Ahora pide comparar otra vez.

## [0.1.3] - 2026-12-31

- Restaurar versiones desde «Historial y versiones»: se comparan con lo que hay ahora y se elige qué archivos recuperar. Lo actual se guarda antes, y queda anotado en `copia.md`.
- Avisos y confirmaciones con el diseño del programa. Lo que puede hacer daño enseña los archivos afectados y no se acepta con Intro.
- Archivos que no se pueden leer: se dice cuántos y por qué, por ejemplo que OneDrive no está en marcha, y se pregunta antes de copiar.
- Pantalla de copia: los errores llevan un aspa y se cuentan aparte, hay leyenda, las fichas no se pisan y la lista no salta. Azul es siempre este equipo y morado, el destino.
- Botón «Ver errores», agrupados por motivo.
- Corregido: tras una copia con errores, la animación seguía gastando CPU.

## [0.1.2] - 2026-12-31

- Sentido de la copia: traer, llevar o sincronizar. `copia.md` puede limitarlo con una reserva o con la opción nueva «Sentido permitido».
- Si la carpeta base del destino no existe, el programa pregunta y la crea con lo necesario, también por SFTP.
- `copia.md` acumula: historial sin límite, registro de cada sincronización y un apartado de notas que suma las de todos los equipos.
- Se puede sincronizar `copia.md` aunque no haya archivos que copiar.
- Corregido: al añadir un proyecto en un segundo equipo, su `copia.md` recién creado chocaba con el del destino.

Instala esta versión en todos los equipos: la 0.1.1 recorta el historial a 50 filas y no conserva las notas ni el registro.

## [0.1.1] - 2026-12-31

- La comparación se ve: archivos contados en cada lado, parejas que se juntan en el centro y recuento por situación. Se puede cancelar.
- Botón «Todos» en Buscar proyectos, para marcar o desmarcar todos los encontrados.
- Logo «Carpeta viva» en el `.exe` y en el panel lateral.

## [0.1.0] - 2026-12-31

Primera versión funcional.

- Proyectos propios: añadir, buscar y quitar. Los ajustes se conservan.
- Dos destinos por proyecto, con prioridad: carpeta, SMB o SFTP.
- Contraseña SFTP cifrada en Windows o pedida en cada sesión; confirmación de la huella.
- Diferencias a dos lados y recomendación según los `.md` del proyecto.
- Copia animada con los archivos en movimiento, versiones de 7 días e historial.
- `copia.md`: prioridad, reserva, tipo de proyecto y traza, explicados para la IA.
