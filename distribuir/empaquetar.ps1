# Crea dist\CopiaInteligente-<versión>.zip, listo para entregar, y deja en dist\ los dos .exe.
# Solo entra lo que se nombra aquí: nunca la carpeta «datos».
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot
$version = ([xml](Get-Content "$raiz\src\CopiaInteligente\CopiaInteligente.csproj")).Project.PropertyGroup.Version
$temporal = Join-Path $env:TEMP "copia-inteligente-$([guid]::NewGuid().ToString('N'))"
$carpeta = "$temporal\CopiaInteligente"
New-Item -ItemType Directory "$carpeta\LICENCIAS" | Out-Null
try {
    foreach ($p in 'CopiaInteligente', 'Cli') {
        dotnet publish "$raiz\src\$p" -c Release -o "$temporal\exe" -v q --nologo
        if ($LASTEXITCODE -ne 0) { throw "No compila: $p" }
    }
    Copy-Item "$temporal\exe\CopiaInteligente.exe", "$temporal\exe\copia.exe" $carpeta

    # Los .exe no deben llevar dentro el nombre de quien los compila.
    foreach ($e in Get-ChildItem "$carpeta\*.exe") {
        $texto = [Text.Encoding]::GetEncoding(28591).GetString([IO.File]::ReadAllBytes($e.FullName))
        if ($texto.IndexOf("$env:USERPROFILE\", [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$($e.Name) contiene rutas de este equipo." }
    }

    $leeme = (Get-Content "$PSScriptRoot\LEEME.txt" -Raw -Encoding UTF8).Replace('{version}', $version)
    Set-Content "$carpeta\LEEME.txt" $leeme -Encoding UTF8 -NoNewline

    # Licencias: las de .NET y las de cada paquete que va dentro.
    $dotnet = Split-Path (Get-Command dotnet).Source
    Copy-Item "$dotnet\LICENSE.txt" "$carpeta\LICENCIAS\dotnet-LICENSE.txt"
    Copy-Item "$dotnet\ThirdPartyNotices.txt" "$carpeta\LICENCIAS\dotnet-ThirdPartyNotices.txt"
    $paquetes = (Get-Content "$env:LOCALAPPDATA\CopiaInteligente-obj\dev\project.assets.json" -Raw | ConvertFrom-Json).libraries.PSObject.Properties | Where-Object { $_.Value.type -eq 'package' }
    foreach ($q in $paquetes) {
        $origen = Join-Path "$env:USERPROFILE\.nuget\packages" $q.Value.path
        $nombre = $q.Name.Replace('/', '-')
        $hay = @(Get-ChildItem $origen -File | Where-Object { $_.Name -match '^(LICEN[SC]E|THIRD-PARTY-NOTICES)' })
        foreach ($l in $hay) { Copy-Item $l.FullName "$carpeta\LICENCIAS\$nombre-$($l.Name)" }
        $aparte = "$PSScriptRoot\licencias\$(($q.Name -split '/')[0])-LICENSE.txt"   # las que el paquete no trae
        if (Test-Path $aparte) { Copy-Item $aparte "$carpeta\LICENCIAS" } elseif ($hay.Count -eq 0) { throw "Falta la licencia de $nombre en distribuir\licencias." }
    }

    $zip = "$raiz\dist\CopiaInteligente-$version.zip"
    if (Test-Path $zip) { Remove-Item $zip }
    Compress-Archive $carpeta $zip
    Copy-Item "$carpeta\*.exe" "$raiz\dist"
    # Se guardan las tres últimas versiones.
    Get-ChildItem "$raiz\dist\CopiaInteligente-*.zip" | Where-Object { $_.BaseName -match '^CopiaInteligente-\d+\.\d+\.\d+$' } |
        Sort-Object { [version]($_.BaseName -replace '^CopiaInteligente-') } -Descending | Select-Object -Skip 3 | ForEach-Object { Remove-Item $_.FullName; "Quitada: $($_.Name)" }
    & "$PSScriptRoot\empaquetar-powershell.ps1"
    "$zip | $([math]::Round((Get-Item $zip).Length / 1MB)) MB | SHA-256 $((Get-FileHash $zip).Hash)"
}
finally { Remove-Item $temporal -Recurse -Force }
