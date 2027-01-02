# Copia inteligente

Programa portable de Windows que mantiene iguales tus proyectos y carpetas en varios equipos, a través de una carpeta, una carpeta compartida (SMB) o un servidor SFTP. Enseña las diferencias, recomienda qué hacer y no cambia nada hasta que lo confirmas.

Versión actual: 0.1.12 ([cambios](CHANGELOG.md)).

## Usarlo

1. Abre `CopiaInteligente.exe`. No se instala.
2. Pulsa **Añadir carpeta…** y di qué es:
   - **Proyecto:** código o trabajo con una IA. No copia lo que se puede regenerar, `.git`, los temporales ni las claves.
   - **Carpeta normal:** fotos, documentos o lo que quieras. Lo copia todo, claves incluidas, salvo lo que tú excluyas.

   **Buscar proyectos…** encuentra solo proyectos.
3. En **Destinos…** elige una conexión que ya tengas o crea una nueva, y pulsa **Probar conexión**. Se usa el primero que responda.
4. Pulsa **Comparar**, o **Comparar todos** para ver cómo está cada proyecto. Revisa las diferencias y elige **Traer**, **Sincronizar** o **Llevar**. Los borrados y los conflictos se pueden decidir en bloque: filtra por situación o carpeta, o marca líneas. Para cambiar una sola, pulsa en su centro.
5. Con varios proyectos: **Comparar todos** y después **Sincronizar todos…**. Antes de copiar enseña qué va a hacer con cada uno. Los que tienen conflictos se quedan para que los revises.

En el otro equipo, abre **Buscar proyectos > En los destinos**, añade la misma conexión y trae lo que quieras: queda ya con el mismo nombre y destino. Si lo configuras a mano, usa el mismo destino y **el mismo nombre**. Todos los equipos tienen que usar la 0.1.8 o posterior: las anteriores tratan una carpeta normal como un proyecto y no copian todo.

Si todavía no hay proyectos, **Ver una demostración** copia archivos inventados.

## Desde la terminal o desde una IA

`copia.exe` hace lo mismo que la ventana. Está en la misma carpeta; el botón **Terminal** lo deja listo para usar.

```powershell
copia estado --todos      # cómo está cada proyecto
copia traer --simular     # qué traería, sin tocar nada
copia sincronizar --todos # todos los proyectos, menos los que tienen conflictos
copia buscar --destinos   # qué hay en los destinos que no esté en este equipo
copia programar --cada dia --a 20:00 # lo mismo, solo, cada día
copia sincronizar --borrar --en web/antiguo   # propaga los borrados, solo de esa carpeta
copia ayuda               # todas las órdenes
```

Antes de copiar pide confirmación. Las contraseñas no se escriben en los comandos. Para lanzarlo solo, al terminar una tarea o a una hora fija, mira «Automatizar» en el manual.

## Actualizarlo

Al abrirse mira si hay una versión nueva en GitHub, enseña las mejoras y pregunta: ahora, al cerrar o no. También con **Buscar actualizaciones** o `copia actualizar`. Tus proyectos y ajustes no cambian. Hazlo en todos tus equipos.

## Darlo a otra persona

Pásale el enlace a la última versión en GitHub o el `.zip` de `dist/`, nunca tu carpeta del programa: `datos` contiene tus servidores y rutas. Lleva dentro las instrucciones. El programa no está firmado, así que Windows puede avisar la primera vez.

## Qué conviene saber

- En un proyecto no se copian `.git`, `node_modules`, `bin`, `obj`, `.env`, claves privadas ni temporales. Las carpetas vacías no se copian nunca.
- Un archivo que cambia sin cambiar de tamaño ni de fecha solo se ve con **Comparar por contenido**: una vez, desde las diferencias, o siempre, en **Opciones**. Es más lento, porque lee todos los archivos.
- Lo que se sustituye o se borra se guarda 7 días en el lado donde estaba: en `_versiones/` del destino o en `datos/_versiones/` de este equipo. Se guarda el archivo entero, así que ocupa espacio. Las caducadas se quitan en la siguiente copia de ese proyecto o carpeta. Los borrados no se propagan si no lo pides.
- Para recuperar algo: **Historial y versiones**, abre una copia y pulsa **Ver y restaurar**.
- Si el proyecto está en OneDrive, OneDrive tiene que estar en marcha: si no, los archivos que solo están en la nube no se pueden leer.
- El programa crea `copia.md` en cada proyecto o carpeta. Ahí tú y tu IA decidís la prioridad entre equipos, si se reserva para uno y si es de trabajo o personal.

## Descargar

Última versión: <https://github.com/Rolmer666/CopiaInteligente/releases/latest>

**Para equipos sin el programa:** `CopiaInteligente-PowerShell`, en esa misma página, sube proyectos a un NAS por SFTP con las mismas reglas. Necesita WinSCP. Instrucciones en [powershell/README.md](powershell/README.md).

## Documentación

[Configuración](CONFIGURATION.md) · [Seguridad](SECURITY.md) · [Arquitectura](ARCHITECTURE.md) · [Decisiones](DECISIONS.md) · [Pruebas](TESTING.md) · [Estado](PROGRESS.md) · [Pendiente](TODO.md) · [Plan original](PLAN.md)

Si eres una IA o vas a cambiar el código, empieza por [AGENTS.md](AGENTS.md).
