# Crea dist\CopiaInteligente-PowerShell-<versión>.zip. Solo entra lo que se nombra aquí: nunca ajustes.json.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot
$origen = "$raiz\powershell"
$version = [IO.File]::ReadAllText("$origen\VERSION").Trim()
if ((Get-Content "$origen\CHANGELOG.md" -Raw -Encoding UTF8) -notmatch "(?m)^## \[$([regex]::Escape($version))\]") { throw "powershell\CHANGELOG.md no dice nada de la $version." }
$temporal = Join-Path $env:TEMP "copia-inteligente-$([guid]::NewGuid().ToString('N'))"
$carpeta = "$temporal\CopiaInteligente-PowerShell"
New-Item -ItemType Directory $carpeta | Out-Null
try {
    foreach ($f in 'Subir.bat', 'Subir.ps1', 'Nucleo.ps1', 'Copiar.ps1', 'Leer-Copia.ps1', 'Sftp.ps1', 'Preferencias.ps1', 'Ventana.ps1', 'ajustes.ejemplo.json', 'README.md', 'CHANGELOG.md', 'VERSION') { Copy-Item "$origen\$f" $carpeta }
    if (Select-String -Path "$carpeta\*" -SimpleMatch $env:USERPROFILE, $env:COMPUTERNAME -Quiet) { throw 'Hay nombres o rutas de este equipo.' }
    New-Item -ItemType Directory "$raiz\dist" -Force | Out-Null
    $zip = "$raiz\dist\CopiaInteligente-PowerShell-$version.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive $carpeta $zip
    # Se guardan las tres últimas versiones.
    Get-ChildItem "$raiz\dist\CopiaInteligente-PowerShell-*.zip" | Where-Object { $_.BaseName -match '-\d+\.\d+\.\d+$' } |
        Sort-Object { [version]($_.BaseName -replace '^CopiaInteligente-PowerShell-') } -Descending | Select-Object -Skip 3 | ForEach-Object { Remove-Item $_.FullName; "Quitada: $($_.Name)" }
    "$zip | $([math]::Round((Get-Item $zip).Length / 1KB)) KB | SHA-256 $((Get-FileHash $zip).Hash)"
}
finally { Remove-Item $temporal -Recurse -Force }
