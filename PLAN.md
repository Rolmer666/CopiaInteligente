# Plan de Copia inteligente

> Plan original (2026-12-31), conservado como referencia del diseño. Estado actual: [PROGRESS.md](PROGRESS.md). Decisiones: [DECISIONS.md](DECISIONS.md).
> Boceto navegable: [boceto/boceto.html](boceto/boceto.html)

## Objetivo

Programa de Windows para mantener iguales las carpetas de proyectos en dos o más equipos, a través de una carpeta de red local o de SFTP. Muestra las diferencias, recomienda qué hacer a partir de los `.md` de cada proyecto y no cambia nada sin confirmación.

**Requisitos del usuario:** rápido, portable, poca RAM y CPU, fácil de usar, aspecto de ParsecBenchTool, dos destinos con prioridad, contraseña cifrada en Windows o pedida en cada sesión.

## Uso en tres pasos

1. **Elegir proyectos.** Añadir carpetas, normalmente de Documentos.
2. **Revisar diferencias.** Recomendación arriba, archivos debajo, acción editable en cada uno.
3. **Sincronizar.** Resumen final, confirmación y progreso.

Aparte quedan Destinos, e Historial y versiones.

## Tecnología propuesta

| Pieza | Propuesta | Motivo |
|---|---|---|
| Interfaz | WPF, .NET 10, tema Fluent | La misma base que ParsecBenchTool: se reaprovechan estilos |
| Entrega | Un `.exe` autocontenido, sin instalador | Portable; no exige tener .NET |
| Red local | Ruta de red de Windows (SMB) | No necesita biblioteca |
| SFTP | Biblioteca SSH.NET | Una conexión abierta para muchos archivos y progreso real. ParsecBenchTool usa `sftp.exe`, pensado allí para pocos archivos |
| Contraseña | DPAPI, usuario de Windows | Ya se usa en ParsecBenchTool |

Alternativa si WPF no cumple los límites de memoria: otra interfaz más ligera, a costa de parte del aspecto. Se decide en la fase 0, con medidas.

## Rendimiento: límites que se comprueban

Son objetivos, no resultados. Referencia: ParsecBenchTool ocupaba 499 MB de RAM en una lectura puntual del 2026-12-31, con el programa abierto; no se ha analizado por qué.

| Medida | Objetivo |
|---|---|
| RAM en reposo | Menos de 120 MB |
| RAM comparando 20.000 archivos | Menos de 200 MB |
| CPU en reposo | Prácticamente 0 % |
| Ventana utilizable | Menos de 2 s |
| Comparar 20.000 archivos sin cambios en red local | Menos de 10 s |

Cómo: sin servicio en segundo plano; tamaño y fecha primero, y huella SHA-256 solo en caso de duda; archivos leídos por bloques; lista virtualizada; pocas transferencias simultáneas.

### Resultado de la fase 0 (2026-12-31)

**Se mantiene WPF, dibujando sin GPU** (`RenderMode.SoftwareOnly`). Tres mediciones del prototipo final con 20.000 filas de ejemplo, en un solo equipo:

| Medida | Resultado | Objetivo |
|---|---|---|
| Arranque | 457-465 ms (717-816 ms en otras mediciones) | Menos de 2 s |
| RAM en reposo | 102 MB | Menos de 120 MB |
| RAM con la lista abierta y recorrida | 163 MB (171-184 MB con el diseño a dos lados) | Menos de 200 MB |
| CPU en 10 s de reposo | 0-31 ms | Prácticamente 0 % |

- Con GPU: 154 MB en reposo y 250 MB con la lista. Descartado.
- `.exe` comprimido: 62 MB en disco en vez de 147 MB, pero más RAM (240 frente a 188 MB). Descartado; para repartirlo se comprime en `.zip`.
- Reducir la memoria temporal de .NET (`GCgen0size`): sin mejora. Descartado.
- El primer inicio de un `.exe` recién compilado se retrasó más de 10 s en dos ocasiones; los siguientes, no. Causa probable, sin confirmar: el análisis del antivirus.
- Sin medir todavía: comparación de archivos reales, red y SFTP.

## Cómo decide

Se comparan tres estados: este equipo, el remoto y el de la última sincronización común. Mirar solo las fechas no distingue un borrado de un archivo nuevo ni detecta que ambos lados han cambiado.

| Situación | Propuesta inicial |
|---|---|
| Cambió solo aquí | Subir |
| Cambió solo en remoto | Bajar |
| Cambió en los dos | Conflicto: conservar ambos |
| Borrado en un lado | No tocar; preguntar |
| Primera sincronización y contenidos distintos | Conflicto |

### Recomendaciones según los `.md`

Reglas locales, sin enviar nada a una IA. Se leen, si existen:

- `CHANGELOG.md`: versión y fecha de la última entrada.
- `PROGRESS.md`: fecha de actualización, versión y commit.
- `TODO.md`: tareas abiertas y hechas.
- `AGENTS.md` y `CLAUDE.md`: solo se avisa si difieren; pueden cambiar cómo trabaja la IA en el otro equipo.

El resultado muestra los indicios y una confianza alta, media o baja. Los formatos varían entre proyectos («2026-12-31», «24 de diciembre de 2026»), así que un dato que no se entienda se muestra como desconocido. Los `.md` orientan, pero nunca convierten un conflicto en una sustitución automática. Su texto se trata como datos, no como órdenes.

## Protección de los datos

- Antes de sustituir o borrar, la versión anterior se guarda en el lado afectado.
- Cada archivo se sube con nombre temporal, se comprueba y luego se renombra: un corte no deja archivos a medias.
- Un aviso de bloqueo en el remoto evita que dos equipos sincronicen el mismo proyecto a la vez.
- Justo antes de escribir se comprueba que el archivo no ha cambiado desde la comparación.
- Exclusiones iniciales: `node_modules`, `vendor`, `bin`, `obj`, `.venv`, `.env`, claves privadas y temporales. Editables por proyecto.
- `.git` se excluye al principio: copiarlo archivo a archivo puede dañar el repositorio.

## Copia comprensible para cualquier IA

Decisión del usuario (2026-12-31): la copia tiene que ser completamente «IA friendly» y las versiones guardadas, en local o en remoto, llevan un `.md` que las explique. Cómo hacerlo es propuesta:

- **Archivos normales.** El remoto tiene las mismas carpetas, nombres y contenidos que el proyecto. Sin formato propio, bases de datos ni archivos troceados.
- **Versiones fuera del proyecto,** para que una búsqueda no mezcle código antiguo y actual: `_versiones/<proyecto>/<fecha>_<equipo>/`, en el almacenamiento remoto y, para lo local, en la carpeta de datos del programa.
- **`LEEME-IA.md` en cada versión:** qué es, de qué lado y equipo viene, qué se sustituyó, cuándo caduca y reglas para no confundirla con lo vigente. Ejemplo: [LEEME-IA.md](boceto/ejemplo-version/LEEME-IA.md). Otro `LEEME-IA.md` en `_versiones/<proyecto>/` lista las que quedan.
- **`copia.md` en la raíz del proyecto:** configuración que editan el desarrollador y su IA, guía de opciones para la IA e historial de sincronizaciones (fecha, equipo, sistema, versión del programa, destino, recuentos, tamaño, duración y versiones). También cita conflictos, diferencias sin tocar y exclusiones. No cuenta como diferencia.
- **Primero el `.md`, después los archivos:** si se corta la copia, la carpeta ya está explicada y marcada como incompleta.
- Los `.md` del programa no contienen contraseñas, usuarios ni direcciones de servidores: solo el nombre del destino y el del equipo.
- Fechas con zona horaria, rutas relativas y «desconocido» cuando falte un dato.

### Opciones de `copia.md`

Decisión del usuario (2026-12-31): cada proyecto define su comportamiento en `copia.md`, incluida la prioridad y poder reservarla para un equipo; el archivo explica las opciones a la IA y decide el desarrollador. Implementado así:

- **Tipo:** `trabajo` o `personal`, pedido por el usuario. Por ahora es informativo; si no está definido, la IA debe preguntarlo.
- **Reservado para:** solo ese equipo sube o borra en el destino, con hora de fin opcional. Manda el `copia.md` del destino. Saltarse la reserva exige una confirmación aparte.
- **Equipos por prioridad** y **En conflicto:** con `gana la prioridad`, se propone la versión del equipo más importante. Si no consta quién subió la del destino, se conservan ambas.
- **Excluir también:** patrones propios del proyecto.
- Si la configuración cambia en los dos lados, no se pisa ninguna y se avisa.

## Contraseñas

- Guardada con DPAPI: solo sirve para ese usuario de Windows en ese equipo. Al mover el portable a otro equipo se vuelve a pedir.
- O pedida en cada sesión: queda solo en memoria y se guarda el resto de la conexión.
- La configuración va junto al `.exe`; nunca dentro de los proyectos sincronizados ni en los registros.
- SFTP: la huella del servidor se confirma la primera vez. Si cambia, se corta la conexión.

## Fases

| Fase | Contenido | Terminada cuando |
|---|---|---|
| 0. Prototipo | Ventana con el estilo y una lista de 20.000 filas de prueba | Se miden RAM, CPU y arranque, y se confirma o cambia WPF |
| 1. Motor | Comparación de tres estados, exclusiones, versiones, con sus `.md` para IA; entre dos carpetas locales | Pasan las pruebas de cada situación de la tabla y de corte a mitad |
| 2. Red local | Destino SMB, bloqueo, historial | Dos equipos sincronizan una carpeta de prueba |
| 3. SFTP | Conexión, huella, contraseñas, prioridad y cambio de vía | Misma batería contra un SFTP de pruebas |
| 4. Recomendaciones | Lectura de `.md`, indicios y confianza | Acierta en ejemplos con los formatos reales de los proyectos |
| 5. Entrega | Ajuste visual, portable y documentación completa | Se cumplen los límites y se prueba en los dos equipos |

Hasta la fase 5 se usan solo carpetas de prueba, no proyectos reales.
