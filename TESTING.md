# Pruebas

Solo con carpetas de prueba, nunca con proyectos reales. Los comandos están en [CLAUDE.md](CLAUDE.md).

## Automáticas

- **Motor:** 124 comprobaciones en unos 35 s; en dos partes a la vez (`--parte 1/2` y `--parte 2/2`), unos 20 s. Casi todas se repiten en carpeta y en SFTP, contra un servidor local que se crea y se cierra solo. Las de SFTP necesitan Git para Windows (`sftp-server.exe`); si falta, se omiten y se avisa.
- **Línea de comandos:** 173 comprobaciones en unos 45 s sobre el `copia.exe` publicado, con ajustes propios en una carpeta temporal: `Motor.Pruebas.exe --cli <ruta de copia.exe>`. Incluye SFTP, códigos de salida y ausencia de contraseñas en claro. Lo que se pregunta a una persona en la terminal no se prueba.
- **PowerShell:** 84 comprobaciones. `powershell\pruebas\Probar.ps1` compara las reglas con el código del motor en 2 s. Con `-Servidor <Motor.Pruebas.exe>` y `-Parte nuevo`, `cambios`, `bloqueo`, `flujo` (con ventanas) o `aplicacion` (con `-Copia <copia.exe>`), sube a un SFTP local: cada parte tarda entre 30 y 60 s y se pueden lanzar a la vez. `-Capturas <carpeta>` prueba la ventana de acciones. Necesita WinSCP. Con `Subir.bat` y una sesión guardada de WinSCP, abre sesión y compara contra un NAS real. Sin comprobar ahí: una subida completa.
- **Copias programadas:** 42 comprobaciones en unos 30 s: `Motor.Pruebas.exe --programadas <ruta de copia.exe>`, con `CopiaInteligente.exe` al lado. Crea tareas de Windows para una copia temporal del programa, hace que Windows lance una y las quita. Enseña un aviso de verdad durante un momento.
- **Pantallas:** el `.exe` se maneja solo y deja capturas y un `.txt`. Usa ajustes temporales, no los tuyos.

| Opción | Comprueba |
|---|---|
| `--flujo <resultados> [puerto carpetaSftp]` | Añadir, destinos, prioridad, copia, recomendación, historial, opciones, hilos, comparar y sincronizar todos, conexiones compartidas, ajustes cambiados desde fuera, manual, huella y contraseña. SFTP: abre antes `Motor.Pruebas.exe --servidor`, que escribe el puerto y una contraseña de un solo uso; pásala en la variable `CI_CLAVE` |
| `--carpetas <resultados>` | Añadir proyectos y carpetas normales, filtros, comparar por contenido y opciones de una carpeta normal |
| `--buscar <carpeta> <resultados>` | Búsqueda de proyectos e iconos. Si la carpeta contiene un archivo `.prueba`, también copia y cambia los proyectos que encuentra, para comprobar sus estados: no lo pongas nunca en una carpeta real |
| `--destinos <resultados>` | Añadir una conexión suelta, mirar en los destinos, uno que falla, traer varias carpetas, una que ya existía y volver a traer una borrada |
| `--sincronizar <resultados>` | Pantallas de comparación y de copia, con la demostración |
| `--bloque <resultados>` | Decidir en bloque, marcas, filtro, deshacer, ventana mínima y tema |
| `--programadas <resultados>` | Programar, sustituir, pausar, cambiar y quitar copias, su resultado y los avisos. Crea tareas de Windows y las quita |
| `--dialogos <resultados>` | Todos los avisos y confirmaciones |
| `--medir <resultados>` | Arranque, RAM y CPU |

- **Distribuible:** descomprime el `.zip` en una carpeta temporal y repite con esos `.exe` `--cli` y `--flujo`. Hecho con la 0.1.9 descargada de GitHub (`--cli`, `--flujo` y `--bloque`), sin fallos. Con la 0.1.11, `--cli`, `--flujo` y `--programadas` sobre el `.zip` anterior a publicar; el publicado es otra compilación del mismo código.
- **Actualización:** compila con `-p:Version=0.1.0` en una carpeta temporal y actualiza desde GitHub. Hecho con la 0.1.9: por la terminal, con «Actualizar ahora» y con «Al cerrar». De la 0.1.9 a la 0.1.10, y después a la 0.1.11, lo hizo el usuario en su equipo. También con el programa abierto (espera) y con un paquete incompleto (no cambia nada).

## Rendimiento medido (2026-12-31, un equipo)

| Caso | Primera copia | Sin cambios | 50 cambios |
|---|---|---|---|
| Disco local, 20.000 archivos | 38,7 s | 0,28 s | 0,53 s |
| SFTP en el mismo equipo, 600 archivos | 6,8 s | 0,7 s | 3,4 s |

### Hilos (2027-01-01, un equipo)

Segundos en copiar los mismos archivos, media de dos pasadas: `Motor.Pruebas.exe --hilos <local|smb|sftp> <archivos>`. SMB y SFTP, contra el propio equipo: con una red real pueden cambiar.

| Conexión | 1 | 2 | 4 | 6 | 8 | 12 |
|---|---|---|---|---|---|---|
| Disco local, 400 archivos | 2,7 | 1,8 | 0,9 | 0,7 | 0,6 | 0,5 |
| SMB, 300 archivos | 8,2 | 4,0 | 2,5 | 2,3 | 2,4 | 2,0 |
| SFTP, 30 archivos | 13,6 | 3,6 | 2,3 | 1,5 | 1,7 | 1,6 |

## Sin probar

Las copias programadas tras un apagado, una suspensión o con la pantalla bloqueada, pulsar su aviso, dos equipos reales, SMB y SFTP a través de una red, un NAS, cortes de red reales, cortes de corriente, las preguntas de `copia.exe` en una terminal y el manejo manual de las ventanas.
