# Copia inteligente para PowerShell

Sube proyectos a un NAS por SFTP con las mismas reglas que [Copia inteligente](https://github.com/Rolmer666/CopiaInteligente). Solo usa Windows PowerShell 5.1 y WinSCP. Sirve para equipos donde no está instalado el programa. Solo sube: para traer archivos hace falta el programa.

Si el equipo es de tu empresa, comprueba antes que permite ejecutar scripts y copiar esos archivos al NAS.

## Preparación

1. Instala WinSCP. Guarda en él la sesión SFTP del NAS y entra una vez para aceptar su huella.
2. Antes de extraer el `.zip`, ábrelo con el botón derecho > **Propiedades** y marca **Desbloquear**. Si no, Windows no deja ejecutar los scripts descargados.
3. Copia `ajustes.ejemplo.json` con el nombre `ajustes.json` y rellénalo:

   | Clave | Qué es |
   |---|---|
   | `Sesion` | Nombre de la sesión guardada en WinSCP. Aquí no van contraseñas |
   | `Destino` | Carpeta del NAS, por ejemplo `/share/Proyectos`. La misma que use el programa |
   | `Carpeta` | Carpeta de este equipo que contiene los proyectos, con `\\` en vez de `\`. Vacía: la que contiene a la del script |

4. Abre `Subir.bat`.

Cada proyecto debe llamarse igual aquí y en el NAS, también en mayúsculas y minúsculas.

## Subir

1. El primer panel enseña los proyectos y quién tiene reservado cada uno. Marca los que quieras y pulsa **Comparar selección**.
2. Solo sube el equipo que tiene la reserva. Si pone «Sin líder», elige **Ser líder**, indica abajo hasta cuándo y aplica. Se proponen las 20:00 de hoy. A esa hora la reserva acaba sola y cualquier equipo puede reservarlo. Puedes alargarla con **Cambiar hora de fin** o terminarla antes con **Liberar liderazgo**. Las reservas antiguas sin hora siguen hasta que su equipo las cambie o las libere. La hora se interpreta con el reloj de cada equipo.
3. Elige qué hacer con cada proyecto:

   | Acción | Nuevos | Cambiados aquí | Cambiados o borrados en el NAS, y conflictos |
   |---|---|---|---|
   | Omitir | No | No | No |
   | Solo nuevos | Sí | No | No |
   | Nuevos y cambiados aquí | Sí | Sí | No |
   | Todo, aunque pise el NAS | Sí | Sí | Sí |

4. Revisa el resumen y confirma. Antes de escribir se vuelve a comparar: si algo ha cambiado, no se sube nada.

La primera vez no hay una copia anterior con la que comparar, así que todo lo que sea distinto sale como conflicto. Lo que se sustituye queda en `_versiones`, en el NAS.

Para comparar sin subir nada: `powershell.exe -NoProfile -STA -ExecutionPolicy RemoteSigned -File .\Subir.ps1 -SoloComparar`

## En qué se diferencia del programa

| | Programa | PowerShell |
|---|---|---|
| Sentidos | Traer, llevar y sincronizar | Solo llevar |
| Reserva | Opcional | Obligatoria para subir |
| Borrados | Los enseña y puede aplicarlos | Nunca borra archivos del proyecto en el NAS |
| Conflictos | Puede guardar las dos versiones | Se omiten, o gana este equipo y la otra va a `_versiones` |
| Comparar por contenido y carpetas normales | Sí | No: esos proyectos salen bloqueados |
| Versiones de más de 7 días | Las borra | Las deja: las borra el programa en su siguiente copia |
| Nombres con `%`, `[` o `]` | Sí | Se omiten y se avisa |

Si un archivo cambia sin cambiar de tamaño ni de fecha, no se detecta.

## Si algo falla

| Mensaje | Qué hacer |
|---|---|
| «… está copiando …» | Otro equipo está con ese proyecto. Espera. Si se quedó colgado, el programa puede quitar el bloqueo |
| «No verificado» | No se ha podido leer `copia.md` en el NAS. No significa que esté libre |
| «Han cambiado las reglas» o «La comparación ha cambiado» | Vuelve a abrir `Subir.bat` y compara de nuevo |
| Se cortó a medias | Vuelve a comparar: sale lo que falta. Si falta un archivo en el NAS, la versión anterior está en `_versiones` |

Las preferencias y el recuerdo de la última subida están en `%LOCALAPPDATA%\CopiaInteligente-PowerShell`. Si borras esa carpeta, la siguiente comparación será como la primera.

## Archivos

| Archivo | Qué hace |
|---|---|
| `Subir.ps1` | Ventana de acciones y recorrido completo |
| `Nucleo.ps1` | Las reglas: exclusiones, `copia.md`, estados, historial |
| `Copiar.ps1` | Comparar, bloquear, guardar versiones y subir |
| `Leer-Copia.ps1` | Reglas de cada proyecto y reservas |
| `Sftp.ps1` | Órdenes de WinSCP |
| `Preferencias.ps1`, `Ventana.ps1` | Panel inicial, preferencias y progreso |
