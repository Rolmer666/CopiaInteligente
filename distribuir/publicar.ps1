# Publica en GitHub la versión actual: sube el código, crea el .zip y lo publica con sus mejoras de CHANGELOG.md.
# El programa se actualiza desde ahí. Antes: confirma los cambios con git y pasa las pruebas.
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot
$gh = (Get-Command gh -ErrorAction SilentlyContinue).Source
if (-not $gh) { $gh = "$env:ProgramFiles\GitHub CLI\gh.exe" }
$version = ([xml](Get-Content "$raiz\src\CopiaInteligente\CopiaInteligente.csproj")).Project.PropertyGroup.Version | Where-Object { $_ }
function Confirm-Paso($que) { if ($LASTEXITCODE -ne 0) { throw $que } }

foreach ($p in Get-ChildItem "$raiz\src\*\*.csproj") { if ((Get-Content $p.FullName -Raw) -notmatch "<Version>$([regex]::Escape($version))</Version>") { throw "$($p.Name) tiene otra versión." } }
$m = [regex]::Match((Get-Content "$raiz\CHANGELOG.md" -Raw -Encoding UTF8), "(?ms)^## \[$([regex]::Escape($version))\][^\n]*\n(.*?)(?=^## \[|\z)")
$mejoras = $m.Groups[1].Value.Trim()
if (-not $mejoras) { throw "CHANGELOG.md no dice nada de la $version." }

Push-Location $raiz
$notas = Join-Path $env:TEMP "mejoras-$([guid]::NewGuid().ToString('N')).md"
try {
    if (git status --porcelain) { throw 'Hay cambios sin confirmar en git.' }
    $repo = & $gh repo view --json nameWithOwner --jq .nameWithOwner; Confirm-Paso 'No se ve el repositorio. Entra con: gh auth login'
    if (-not (Select-String -Path "$raiz\src\Comun\Actualizador.cs" -SimpleMatch "Repositorio = `"$repo`"" -Quiet)) { throw "Actualizador.cs no apunta a $repo." }
    if ((& $gh release list --limit 100 --json tagName --jq '.[].tagName') -contains "v$version") { throw "La $version ya está publicada." }

    & "$PSScriptRoot\empaquetar.ps1"
    $zip = "$raiz\dist\CopiaInteligente-$version.zip"
    # La versión en PowerShell va en la misma publicación, con su propio número.
    $zipPs = "$raiz\dist\CopiaInteligente-PowerShell-$([IO.File]::ReadAllText("$raiz\powershell\VERSION").Trim()).zip"
    [IO.File]::WriteAllText($notas, $mejoras, (New-Object Text.UTF8Encoding $false))
    git push -q origin HEAD; Confirm-Paso 'No se ha podido subir el código.'
    # Primero en borrador: los programas no la ven hasta que el .zip está entero.
    & $gh release create "v$version" $zip $zipPs --draft --title $version --notes-file $notas --target (git rev-parse HEAD); Confirm-Paso 'No se ha podido crear la versión.'
    $subidos = (& $gh release view "v$version" --json assets | ConvertFrom-Json).assets
    foreach ($z in $zip, $zipPs) {
        $publicada = ($subidos | Where-Object name -eq (Split-Path $z -Leaf)).digest
        if ($publicada -ne "sha256:$((Get-FileHash $z).Hash.ToLower())") { throw "$(Split-Path $z -Leaf) no coincide con el subido. La $version se queda en borrador." }
    }
    & $gh release edit "v$version" --draft=false --latest; Confirm-Paso 'No se ha podido publicar.'
}
finally { Pop-Location; if (Test-Path $notas) { Remove-Item $notas } }
