# Reglas de cada proyecto según los copia.md de este equipo y del NAS, y reservas.
function Read-CopiaFile([string]$path) {
    $item = Get-Item -LiteralPath $path -Force
    if ($item.LinkType -or $item.PSIsContainer) { throw 'copia.md debe ser un archivo normal.' }
    $config = Read-CopiaText ([IO.File]::ReadAllText($path,[Text.UTF8Encoding]::new($false,$true)))
    if (!$config) { throw 'copia.md no es de Copia inteligente.' }
    return $config
}

function Get-CopiaRules($project,$tree,[string]$keepFile,[string]$downloaded) {
    $name = $project.Name
    $rules = [pscustomobject]@{
        Info=''; Blocked=$false; Exclude=@()
        Leader=''; Status='Sin líder'; CanClaim=$false; CanRelease=$false; Hash=''
        Remote='Sin archivo'; Tipo=''; Sentido=''
    }
    $temp = $null
    try {
        $configs = [ordered]@{}
        $entry = $tree["$name/copia.md"]
        if (!$entry) {
            if (!$tree.ContainsKey($name)) { $rules.Remote = 'Sin carpeta' }
            $rules.Info = if ($tree.ContainsKey($name)) { 'NAS · Sin copia.md. ' } else { 'NAS · Proyecto inexistente. ' }
        } else {
            $rules.Info = 'NAS · No se pudo leer copia.md. '
            if ($entry.type.value -cne '-') { throw 'copia.md remoto no es un archivo normal.' }
            $rules.Remote = 'Error de lectura'
            if (!$downloaded) {
                $temp = New-TempPath
                $null = Invoke-Sftp @('get -transfer=binary -resumesupport=off "{0}/{1}/{2}" "{3}"' -f $Destino,$name,$entry.filename.value,$temp)
                $downloaded = $temp
            }
            $configs.NAS = Read-CopiaFile $downloaded
            $rules.Remote = 'Leído'
            $rules.Tipo = $configs.NAS.Tipo
            $rules.Sentido = $configs.NAS.Sentido
            $rules.Info = 'NAS · copia.md presente. '
            $rules.Hash = (Get-FileHash -LiteralPath $downloaded).Hash
            if ($keepFile) { [IO.File]::Copy($downloaded,$keepFile) }
        }
        $path = Join-Path $project.FullName 'copia.md'
        if (Test-Path -LiteralPath $path) { $configs.Local = Read-CopiaFile $path }
        foreach ($side in $configs.Keys) {
            $config = $configs[$side]
            $rules.Info += "$side · $($config.Tipo) · $($config.Sentido) "
            $reasons = @()
            if ($config.Proyecto -and $config.Proyecto -ne $name) { $reasons += "copia.md pertenece a $($config.Proyecto)" }
            if ($config.Sentido -eq 'solo traer') { $reasons += 'sentido: solo traer' }
            # La reserva que vale es la del NAS: cambiar el archivo local no la quita.
            if ($side -eq 'NAS') {
                $owner = Get-ReservationOwner $config
                if ($owner) {
                    $rules.Leader = $owner
                    $rules.Status = $config.ReservaTexto
                    if ($owner -ne [Environment]::MachineName) { $reasons += "reservado para $($config.ReservaTexto)" }
                }
            }
            if ($config.PorContenido) { $reasons += 'comparar por contenido solo lo hace la aplicación' }
            if ($config.Carpeta) { $reasons += 'las carpetas normales solo las copia la aplicación' }
            # Vale lo que excluya cualquiera de los dos lados.
            $rules.Exclude += $config.Excluir
            if ($config.Avisos) { $rules.Info += ($config.Avisos -join ' ')+' ' }
            if ($reasons.Count) {
                $rules.Blocked = $true
                $rules.Info += ($reasons -join ', ')+' '
            }
        }
        $rules.CanRelease = $rules.Leader -eq [Environment]::MachineName
        $rules.CanClaim = !$rules.Leader -and !$rules.Blocked
        if (!$rules.Leader) { $rules.Blocked = $true }
    } catch {
        $rules.Blocked = $true
        if (!$rules.Leader) { $rules.Status = 'No verificado' }
        $rules.Info += $_.Exception.Message
    } finally {
        if ($temp) { Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue }
    }
    return $rules
}

# Cambia solo la línea de la reserva. Si no hay copia.md crea uno mínimo.
function Set-ReservationFile($file,$name,$owner) {
    $bom = $false
    if ([IO.File]::Exists($file)) {
        $bytes = [IO.File]::ReadAllBytes($file)
        $bom = $bytes.Length -ge 3 -and $bytes[0] -eq 239 -and $bytes[1] -eq 187 -and $bytes[2] -eq 191
        $text = [IO.File]::ReadAllText($file)
        $from = $text.IndexOf($inicioConfig,[StringComparison]::Ordinal)
        $to = $text.IndexOf($finConfig,[StringComparison]::Ordinal)
        if ($from -lt 0 -or $to -lt $from) { throw 'No se encuentra la configuración.' }
        $line = [regex]::Match($text.Substring($from,$to-$from),'(?im)^[ \t]*[-*][ \t]*(\*\*)?Reservado para(\*\*)?:[^\r\n]*')
        $value = "- Reservado para: $owner"
        if ($line.Success) { $text = $text.Remove($from+$line.Index,$line.Length).Insert($from+$line.Index,$value) }
        else {
            $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
            $text = $text.Insert($to,$value+$nl)
        }
    } else {
        $text = @(
            $marca
            ('# Copia de `{0}`' -f $name)
            ''
            $inicioConfig
            '## Configuración'
            ''
            '- Clase: proyecto'
            '- Tipo: sin definir'
            "- Reservado para: $owner"
            '- Sentido permitido: cualquiera'
            '- Equipos por prioridad: ninguno'
            '- En conflicto: conservar ambos'
            '- Comparar por: tamaño y fecha'
            '- Excluir también: nada'
            $finConfig
            ''
            '## Historial'
            ''
            'Todavía no se ha sincronizado.'
            ''
        ) -join "`r`n"
    }
    [IO.File]::WriteAllText($file,$text,[Text.UTF8Encoding]::new($bom))
    $check = (Read-CopiaFile $file).ReservaTexto
    if ($check -ne $(if ($owner -eq 'ninguno') { '' } else { $owner })) { throw 'No se pudo validar la reserva.' }
}

# Reserva para este equipo hasta $until, o cambia la hora de una reserva propia.
function Set-NasLeader($project,$before,[bool]$release,[datetime]$until) {
    if (!$release -and $until -le (Get-Date)) { throw 'La hora de fin de la reserva ya ha pasado.' }
    $name = $project.Name
    $owner = if ($release) { 'ninguno' } else { "$([Environment]::MachineName) hasta $($until.ToString('yyyy-MM-dd HH:mm',[Globalization.CultureInfo]::InvariantCulture))" }
    $file = New-TempPath
    try {
        $tree = Get-RemoteTree @() @($project)
        if (!$tree.ContainsKey($name)) {
            if ($release -or $before.Hash) { throw 'El proyecto ya no existe en el NAS.' }
            $null = Invoke-Sftp @('mkdir "{0}/{1}"' -f $Destino,$name)
        }
        $null = Enter-NasLock @($name)
        $tree = Get-RemoteTree @() @($project)
        $now = Get-CopiaRules $project $tree $file
        if ($before.Hash -ne $now.Hash -or ($release -and !$now.CanRelease) -or (!$release -and !$now.CanClaim -and !$now.CanRelease)) {
            throw "La reserva de $name ha cambiado o está bloqueada. Vuelve a comparar."
        }
        Set-ReservationFile $file $name $owner
        $remoteName = if ($now.Hash) { $tree["$name/copia.md"].filename.value } else { 'copia.md' }
        $null = Invoke-Sftp @(New-WriteCommands $file "$Destino/$name" $remoteName ([bool]$now.Hash))
        $after = Get-CopiaRules $project (Get-RemoteTree @() @($project))
        if ($after.Hash -ne (Get-FileHash -LiteralPath $file).Hash) { throw "No se pudo verificar copia.md en $name." }
        return "$name · Líder en el NAS: $($after.Status)"
    } finally {
        Exit-NasLock
        Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue
    }
}
