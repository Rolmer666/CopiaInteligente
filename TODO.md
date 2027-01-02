# Pendiente

## Antes de usarlo con proyectos importantes

- [ ] Probar la versión en PowerShell contra el NAS real y desde el equipo donde se va a usar
- [ ] Mirar y traer desde el NAS real con «En los destinos»
- [ ] Poner la última versión a mano en los equipos que sigan con la 0.1.8 o anterior
- [ ] Sincronizar una carpeta de prueba entre dos equipos reales
- [ ] Tener una copia programada varios días, con apagados y suspensiones de por medio
- [ ] Probar SMB y SFTP contra el servidor real, y medir ahí los hilos recomendados

## Mejoras posibles, sin decidir

- [ ] Elegir una licencia para el repositorio: sin ella nadie puede reutilizar el código
- [ ] Firmar los `.exe`, para que Windows no avise
- [ ] Versión en PowerShell: decidir si la reserva debe seguir siendo obligatoria para subir, o pedir hora de fin para que nadie deje un proyecto bloqueado
- [ ] Publicar en Microsoft Store (estaría bien, sin prisa). Quita el aviso de SmartScreen, pero una empresa puede bloquear también la Store. Pide un MSIX, desactivar ahí el actualizador, un alias fijo para `copia.exe` y las copias programadas, y guardar los ajustes donde no se pierdan al desinstalar
- [ ] Iconos en `.svg` y elegir el icono a mano
- [ ] Entrar en SFTP con clave en vez de contraseña
- [ ] Averiguar por qué las operaciones pequeñas por SFTP son lentas
