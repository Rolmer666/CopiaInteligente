# Copia-inteligente

Sincronizador de carpetas de proyectos para Windows. Qué leer según la tarea: `AGENTS.md`.

## Mapa
- `src/Motor/`: comparar, copiar, versiones, `copia.md`. Sin interfaz. `IAlmacen` es la interfaz de cada destino; `Carpeta` sirve para local y SMB; `Sftp`, para SFTP.
- `src/Comun/`: lo que comparten ventana y línea de comandos. `Ajustes.cs`: configuración, contraseñas y conexión por prioridad. `Todos.cs`: comparar y sincronizar todos. `Estado.cs`: estado de un proyecto encontrado. `Alta.cs`: añadir diciendo si es proyecto o carpeta normal. `DatosFicha.cs`: lo que dice `copia.md` para las listas. `Remotas.cs`: qué hay en los destinos y añadirlo. `Actualizador.cs`: versiones nuevas de GitHub. `Programacion.cs`: copias programadas con el Programador de tareas de Windows.
- `src/Cli/`: línea de comandos, `copia.exe`. Sus órdenes se definen en `src/Motor/Manual.cs`.
- `src/CopiaInteligente/`: ventana WPF, .NET 10. `Demo.cs`: demostración con archivos inventados.
- `powershell/`: versión en PowerShell 5.1 y WinSCP, solo para subir, con su `VERSION` y su `CHANGELOG.md`. `Nucleo.ps1` repite las reglas de `src/Motor`: si cambias una, cambia las dos.
- `pruebas/Motor.Pruebas/`: pruebas del motor en carpetas temporales.
- `dist/`: los dos `.exe` de la última versión y los `.zip` de las tres últimas. Los crea `distribuir/empaquetar.ps1`; ejecútalo al entregar una versión.
- `distribuir/`: ese script, `publicar.ps1`, que publica la versión en GitHub, el `LEEME.txt` del `.zip` y las licencias que los paquetes no traen.
- `boceto/boceto.html`: boceto navegable de la interfaz. `boceto/boceto-0.1.4.html` y siguientes: prototipos de esas versiones.

## Comandos (PowerShell, desde la raíz)
- Compilar: `dotnet publish src\CopiaInteligente -c Release -o "$env:LOCALAPPDATA\CopiaInteligente" -v q --nologo`, y lo mismo con `src\Cli`.
- Crear el distribuible (1 min): `powershell -ExecutionPolicy Bypass -File distribuir\empaquetar.ps1`
- Probar la línea de comandos: `Motor.Pruebas.exe --cli <ruta de copia.exe>`.
- Medir (unos 30 s, sin tocar la ventana): `& "$env:LOCALAPPDATA\CopiaInteligente\CopiaInteligente.exe" --medir <carpeta>`; deja `medidas.txt` y capturas.
- Probar la búsqueda: el mismo `.exe` con `--buscar <carpeta donde buscar> <carpeta de resultados>`.
- Probar las carpetas de los destinos: `--destinos <carpeta de resultados>`.
- Probar la pantalla de copia: `--sincronizar <carpeta de resultados>`.
- Probar proyectos y destinos: `--flujo <carpeta de resultados>`; con SFTP, ver `TESTING.md`.
- Probar las carpetas normales: `--carpetas <carpeta de resultados>`.
- Probar las decisiones en bloque y el tema: `--bloque <carpeta de resultados>`.
- Publicar la versión en GitHub, solo si el usuario lo pide: confirma los cambios con git y ejecuta `distribuir\publicar.ps1`.
- Probar las copias programadas: `--programadas <carpeta de resultados>` y `Motor.Pruebas.exe --programadas <ruta de copia.exe>`. Crean tareas de Windows y las quitan.
- Probar la versión en PowerShell: `powershell\pruebas\Probar.ps1`; con SFTP, ver `TESTING.md`. Empaquetarla sola: `distribuir\empaquetar-powershell.ps1`.
- Probar los avisos: `--dialogos <carpeta de resultados>`.
- Pruebas del motor (segundos): `dotnet run --project pruebas\Motor.Pruebas -c Release`. Rendimiento: añade `-- --rendimiento 3000`, `-- --rendimiento-sftp 600` o `-- --hilos local 400`.

## Reglas de trabajo
- IMPORTANTE: lee la configuración y las notas de `copia.md` justo antes de sincronizar y antes de decir qué se copia o se excluye. El usuario las cambia desde la aplicación: no te fíes de lo que recuerdes ni de lo que pusieras tú.
- Versiones: la 0.1.0 es la primera funcional; después se sube 0.0.1 cada vez, salvo decisión del usuario.
- Ventana y línea de comandos son dos caras de la misma moneda: lo nuevo va en las dos, con la lógica en `Motor` o `Comun`.
- No uses proyectos reales para probar copias: solo carpetas de prueba.
- Prueba solo las pantallas que modifiques. Todas, únicamente si el usuario lo pide.
- No lances subagentes para búsquedas simples: usa Grep o Glob.
- Busca antes de leer; lee solo el rango necesario, no archivos enteros.
- Filtra las salidas de Bash (`tail`, `grep`, modo silencioso).
- Si cambio de tarea, propón `/clear` antes de empezar.
- El repositorio es público: nada de nombres de equipos, rutas personales ni capturas con ellas.
- No escribas credenciales en ningún fichero, ni en comentarios.

## Compact instructions
Conserva: objetivo, decisiones, archivos modificados, errores abiertos
y siguiente paso. Descarta: salidas de comandos y exploración sin resultado.
