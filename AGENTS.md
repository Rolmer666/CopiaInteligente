# Instrucciones para agentes de IA

Las normas de trabajo, el mapa del código y los comandos están en [CLAUDE.md](CLAUDE.md) y valen para cualquier agente. Léelo siempre.

Lee además solo lo que toque tu tarea:

| Si vas a… | Lee |
|---|---|
| Cambiar el motor, los destinos o el formato de los archivos | [ARCHITECTURE.md](ARCHITECTURE.md) |
| Proponer otra forma de hacer algo | [DECISIONS.md](DECISIONS.md) |
| Tocar ajustes o `copia.md` | [CONFIGURATION.md](CONFIGURATION.md) |
| Tocar contraseñas, huellas o exclusiones | [SECURITY.md](SECURITY.md) |
| Probar | [TESTING.md](TESTING.md) |
| Elegir qué hacer después | [PROGRESS.md](PROGRESS.md) y [TODO.md](TODO.md) |

Al terminar un cambio: sube la versión en los cuatro `.csproj` de `src/`, anota el cambio en [CHANGELOG.md](CHANGELOG.md) y actualiza [PROGRESS.md](PROGRESS.md) y [TODO.md](TODO.md).
