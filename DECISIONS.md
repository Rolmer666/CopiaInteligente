# Decisiones

Todas del 2026-12-31. «Usuario» indica que la tomó quien encarga el programa; «Técnica», que se eligió al desarrollar y se puede revisar.

## Usuario

1. **Destinos por proyecto.** Cada proyecto tiene sus dos destinos y su prioridad. Pueden ser el mismo servidor por dos vías o dos servidores distintos. Cada almacenamiento lleva un identificador propio y el estado común se guarda por proyecto y almacenamiento, para no confundir uno con otro.
2. **Sin tratamiento especial de OneDrive.** Las carpetas se copian igual estén donde estén. El usuario elige qué sincroniza y si saca algo de OneDrive.
3. **`.git` se excluye.** El historial de Git no viaja entre equipos.
4. **Sin restricciones por datos de empresa**, según el usuario.
5. **Siempre prototipo primero**, salvo que el usuario diga lo contrario.
6. **Dos servidores distintos:** se sincroniza con el primero que responda, según la prioridad. El otro queda atrasado hasta que se use.
7. **Versiones anteriores:** 7 días como máximo.
8. **Interfaz:** botones planos, sin iconos redondos. Diferencias a dos lados con la situación en el centro: verde en toda la línea si es igual; si no, color en el lado más reciente. Cajas algo redondeadas, con relleno pálido y marco del mismo color más oscuro. El prototipo manda sobre `boceto.html`.
9. **Buscar proyectos:** el usuario elige una o varias carpetas y el programa detecta los proyectos de Claude Code, Codex, VS Code, etc. por sus archivos y carpetas. Propuesta aplicada en el prototipo: hasta 5 niveles, sin abrir archivos, sin seguir enlaces y sin entrar en `node_modules`, `bin` y similares. Encontrar un proyecto no lo añade: lo marca el usuario.
10. **Destinos:** carpeta local, carpeta compartida SMB o SFTP.
11. **Copia visual:** la progresión tiene que verse y resultar atractiva, con información de lo que se mueve: tamaño total, nombres de los archivos en curso, etc. El resto del diseño queda a criterio del desarrollador. Hecho: fichas con nombre que vuelan según lo copiado de verdad, lista en movimiento, mosaico con todos los archivos y ola verde al terminar.
12. **`copia.md` por proyecto,** con prioridad, reserva, traza y tipo trabajo o personal. Explica sus opciones a la IA y decide el desarrollador.
13. **Copia comprensible para cualquier IA:** archivos normales y un `.md` que explica cada versión guardada.
14. **Versiones del programa:** 0.1.0 es la primera funcional; después, de 0.0.1 en 0.0.1 salvo decisión del usuario.
15. **Pruebas de pantalla:** solo las que se modifiquen, salvo que el usuario pida todas.
16. **Logo:** propuesta B, «Carpeta viva» (`boceto/logo/`).
17. **Sentido de la copia:** traer, llevar o sincronizar, si el `copia.md` del destino no lo impide.
18. **Carpeta base:** se crea con lo necesario si no existe. Preguntar antes es decisión técnica, por si la ruta está mal escrita.
19. **`copia.md` acumula datos:** se añaden, no se sustituyen.
20. **Ventana y línea de comandos, dos caras de la misma moneda** (2027-01-01): las dos siguen desarrollándose, con las mismas funciones y los mismos ajustes.
21. **Carpetas que no son proyectos** (2027-01-01, para la 0.1.8): al seleccionar una carpeta nueva se elige, con una explicación clara, entre proyecto y carpeta normal. En la lista se ve qué es cada una. La carpeta normal lleva un `copia.md` sencillo, con las opciones, y copia todo salvo lo que el usuario excluya. Se copia igual que un proyecto: traer, llevar o sincronizar, y con equipo principal si se quiere. No tiene tipo, reserva ni notas. La decisión 3 queda solo para los proyectos.
22. **`dist/` guarda las tres últimas versiones** (2027-01-01). Las más antiguas las quita `distribuir/empaquetar.ps1`.

## Técnica

| Decisión | Motivo |
|---|---|
| WPF sin GPU | 102 MB en reposo frente a 154 MB con GPU |
| `.exe` sin comprimir | Comprimido ocupa 62 MB en disco en vez de 147, pero gasta más RAM (240 frente a 188 MB) |
| SSH.NET en vez de `sftp.exe` | Una sola conexión para muchos archivos y progreso real |
| Contraseñas con DPAPI | Solo las abre el mismo usuario de Windows en el mismo equipo |
| Comparar tres estados | Las fechas solas no distinguen un borrado de un archivo nuevo |
| Los `.md` orientan y no deciden | Sus formatos varían y su texto puede venir de otro equipo |
| Ajustes junto al `.exe` | Portable. Si ahí no se puede escribir, van a `%LOCALAPPDATA%\CopiaInteligente\datos` |
| Al traer o llevar, en un conflicto gana el lado de origen | Es lo que se espera al elegir un sentido. Se confirma y lo sustituido dura 7 días. No se propagan borrados |
| Dos `.exe` en vez de uno | Un programa de ventana no puede escribir bien en la terminal. `copia.exe` ocupa 40 MB más |
| En `copia.exe`, al traer o llevar los conflictos se saltan | La ventana enseña el conflicto antes de aceptar; en un comando hay que pedirlo con `--conflictos` |
| La comparación por contenido se elige por proyecto y viene desactivada | Lo decidió el usuario. Lee todos los archivos en los dos lados: por SFTP hay que descargarlos |
| La clase va en `copia.md`, no en los ajustes | Así todos los equipos excluyen lo mismo. Si al añadirla se elige otra cosa, vale la del destino y se avisa |
| `copia anadir` sin `--clase` pregunta; sin nadie delante, proyecto | No rompe lo que ya esté automatizado |
| Al añadir una carpeta normal se avisa de los archivos con claves que se ven | Se copian, como decidió el usuario, pero sabiéndolo |
| Se distribuye en `.zip`, sin instalador | Es portable: basta con descomprimir. Actualizar es sustituir los dos `.exe` y conservar `datos/` |
| «Comparar todos» no copia | Cada proyecto se revisa antes de decidir |
| «Sincronizar todos» no toca los proyectos con conflictos, ni aunque `copia.md` diga que gana la prioridad | Una sola confirmación para muchos proyectos no basta para decidir qué versión se pierde. Se puede elegir copiar lo demás |
| «Sincronizar todos» va de uno en uno y vuelve a comparar antes de cada copia | Puede haber cambios desde que se aceptó. Un fallo no para a los demás |
| El estado en «Buscar proyectos» no se consulta al destino | Buscar tiene que ser inmediato. Hasta comparar solo se dice cuándo fue la última copia |
| Lo que hay en los destinos se mira solo al pulsar el botón | Abrir el programa sigue siendo inmediato y no pide contraseñas |
| Al traer a una carpeta vacía se olvida el estado común de esa ruta | Si el proyecto estuvo ahí antes, lo que falta pasaría por borrado y no se traería |
| Una carpeta del destino sin `copia.md` se trae como carpeta normal | No se sabe qué es: así no se queda nada fuera sin decirlo |
| La misma carpeta en dos destinos es una línea, con el más reciente como prioridad 1 | Se trae siempre lo último |
| La versión en PowerShell vive en `powershell/`, con número propio y su `.zip` en la misma publicación | Sus reglas se cambian junto a las del motor, y el actualizador solo mira el `.zip` del programa por su nombre |
| La versión en PowerShell no sincroniza en los dos sentidos | Los sincronizadores antiguos no miraban `copia.md` ni guardaban versiones |
| En la versión en PowerShell la reserva es obligatoria y siempre tiene hora de fin | Un olvido no deja el proyecto bloqueado para los demás |
| Los hilos se guardan en cada equipo, por tipo de conexión | Dependen del disco y de la red de ese equipo; `copia.md` viaja con el proyecto |
| La reserva propone hora de fin | Una reserva olvidada deja a los demás equipos sin poder llevar cambios |
| Restaurar solo cambia este equipo | Se revisa antes de llevarlo al destino, y se puede deshacer |
| Decidir en bloque por intención, no por dirección | En un borrado, «Llevar» borra o recupera según el lado. Mezclados en una lista, sería fácil borrar lo que se quería recuperar |
| En bloque no se borra lo que cambió después en el otro lado | Hay trabajo nuevo que se perdería. Se puede elegir en su línea |
| Cambiar el filtro quita las marcas | Nunca se decide sobre algo que no se ve |
| La actualización la instala la versión nueva, desde su carpeta y con la anterior cerrada | Un `.exe` único lee partes de sí mismo mientras funciona: cambiarlo en marcha puede hacerlo fallar |
| El código está en un repositorio público | Con uno privado, cada equipo necesitaría una clave de GitHub para actualizarse. Lo decidió el usuario |
| El repositorio git se guarda fuera de OneDrive | OneDrive puede dañar `.git` al sincronizarlo a la vez que git escribe |
| Compilación fuera de OneDrive | Evita sincronizar miles de archivos intermedios (`Directory.Build.props`) |
| El horario lo guarda el Programador de tareas de Windows, no los ajustes | Un solo sitio, que es el que manda. Un programa propio siempre abierto gastaría memoria |
| Las copias programadas las hace `CopiaInteligente.exe --programada`, no `copia.exe` | Un programa de consola abre una ventana negra y, al tenerla, cree que hay alguien delante y pregunta |
| Lo programado solo funciona con la sesión iniciada | Sin ella habría que guardar la contraseña de Windows en la tarea. Lo aceptó el usuario |
| Lo programado no toca proyectos con conflictos y solo avisa si hay problemas | Lo decidió el usuario |
| No se copia al cambiar un archivo | Obliga a tener un programa siempre abierto. Lo aceptó el usuario |
