# Lectura de este equipo, comparación, bloqueo y subida. Sin ventanas.
$control = '_copia-inteligente'
$versiones = '_versiones'
$bloqueos = [Collections.Generic.List[string]]::new()

function New-TempPath { return Join-Path ([IO.Path]::GetTempPath()) ('copia-'+[guid]::NewGuid().ToString('N')+'.tmp') }
function Get-UnixTime([datetime]$utc) { return ([DateTimeOffset]$utc).ToUnixTimeSeconds() }

# Escribe con un nombre temporal y lo cambia al final: un corte no deja el archivo a medias.
function New-WriteCommands([string]$file,[string]$folder,[string]$name,[bool]$exists) {
    $temp = "$folder/.copia-tmp-$([guid]::NewGuid().ToString('N'))"
    'put -transfer=binary -preservetime -resumesupport=off "{0}" "{1}"' -f $file,$temp
    if ($exists) { 'mv "{0}/{1}" "{2}-viejo"' -f $folder,$name,$temp }
    'mv "{0}" "{1}/{2}"' -f $temp,$folder,$name
    if ($exists) { 'rm "{0}-viejo"' -f $temp }
}

# ---------- Bloqueo, el mismo que usa la aplicación ----------

# Crea lo que falte de las carpetas internas. Devuelve lo que ya había.
function Initialize-NasFolders($names) {
    $list = {
        param($folders)
        $found = @{}
        $xml = Invoke-Sftp @($folders | ForEach-Object { 'ls "{0}/"' -f "$Destino/$_".TrimEnd('/') })
        $i = 0
        foreach ($ls in $xml.SelectNodes('//*[local-name()="ls"]')) {
            foreach ($node in $ls.SelectNodes('*[local-name()="files"]/*[local-name()="file"]')) { $found["$(@($folders)[$i])/$($node.filename.value)".TrimStart('/')] = $true }
            $i++
        }
        $found
    }
    $there = & $list @('')
    $inside = @($control,$versiones | Where-Object { $there[$_] })
    if ($inside.Count) { foreach ($x in (& $list $inside).Keys) { $there[$x] = $true } }
    if ($there["$control/autores"]) { foreach ($x in (& $list @("$control/autores")).Keys) { $there[$x] = $true } }
    $needed = @($control,"$control/bloqueos","$control/autores",$versiones) + @($names | ForEach-Object { "$versiones/$_" })
    $commands = @($needed | Where-Object { !$there[$_] } | ForEach-Object { 'mkdir "{0}/{1}"' -f $Destino,$_ })
    $id = New-TempPath
    try {
        if (!$there["$control/id.txt"]) {
            [IO.File]::WriteAllText($id,[guid]::NewGuid().ToString('N'))
            $commands += New-WriteCommands $id "$Destino/$control" 'id.txt' $false
        }
        if ($commands.Count) { $null = Invoke-Sftp $commands }
    } finally { Remove-Item -LiteralPath $id -Force -ErrorAction SilentlyContinue }
    return $there
}

function Read-NasLock([string]$path) {
    $file = New-TempPath
    try {
        $null = Invoke-Sftp @('get -transfer=binary -resumesupport=off "{0}" "{1}"' -f $path,$file)
        return [IO.File]::ReadAllText($file) | ConvertFrom-Json
    } catch { return } finally { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
}

function Enter-NasLock($names) {
    Set-Progress 'Reservando los proyectos para esta copia'
    $there = Initialize-NasFolders $names
    foreach ($name in $names) {
        $path = "$Destino/$control/bloqueos/$name.json"
        $temp = "$Destino/$control/bloqueos/.copia-tmp-$([guid]::NewGuid().ToString('N'))"
        $file = New-TempPath
        try {
            [IO.File]::WriteAllText($file,([ordered]@{
                Equipo=[Environment]::MachineName; Proceso=$PID
                Inicio=(Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('o')
                Desde=[datetime]::UtcNow.ToString('o'); Id=[guid]::NewGuid().ToString('N')
            } | ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
            # El servidor no deja renombrar sobre un archivo que existe: solo uno de los dos lo consigue.
            $take = 'mv "{0}" "{1}"' -f $temp,$path
            try { $null = Invoke-Sftp @(('put -transfer=binary -resumesupport=off "{0}" "{1}"' -f $file,$temp),$take) }
            catch {
                $lock = Read-NasLock $path
                if (Test-DeadLock $lock) {
                    try { $null = Invoke-Sftp @(('rm "{0}"' -f $path),$take) } catch { throw "Otro equipo acaba de empezar a copiar $name." }
                } else {
                    try { $null = Invoke-Sftp @('rm "{0}"' -f $temp) } catch { Add-Notice "Queda un archivo temporal en el NAS: $temp" }
                    if (!$lock) { throw "No se ha podido bloquear $name. Puede que otro equipo lo esté copiando. Vuelve a probar." }
                    throw "$($lock.Equipo) está copiando $name desde $(([DateTimeOffset]::Parse([string]$lock.Desde,[Globalization.CultureInfo]::InvariantCulture,'AssumeUniversal')).LocalDateTime.ToString('dd/MM HH:mm'))."
                }
            }
            $bloqueos.Add($path)
        } finally { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
    }
    return $there
}

# Quita solo los bloqueos que ha puesto este programa.
function Exit-NasLock {
    if (!$bloqueos.Count) { return }
    try { $null = Invoke-Sftp @($bloqueos | ForEach-Object { 'rm "{0}"' -f $_ }) }
    catch {
        foreach ($path in $bloqueos) { try { $null = Invoke-Sftp @('rm "{0}"' -f $path) } catch { Add-Notice "Comprueba si queda este bloqueo en el NAS: $path" } }
    }
    $bloqueos.Clear()
}

# ---------- Comparar ----------

function Get-LocalFiles($folder,$rule,[bool]$root=$true) {
    Assert-NotCancelled
    $progress.Detail = $folder.FullName
    foreach ($item in Get-ChildItem -LiteralPath $folder.FullName -Force) {
        if ($item.LinkType) { continue }
        if ($item.PSIsContainer) { if ($item.Name -in $omitidas -or (Test-ExcludedFolder $item.Name $rule.Exclude)) { continue } }
        elseif (($root -and $item.Name -eq 'copia.md') -or (Test-ExcludedFile $item.Name $rule.Exclude)) { continue }
        if ($item.Name -match '[%\[\]\x00-\x1f]') { Add-Notice "Nombre no admitido, se omite: $($item.FullName)"; continue }
        if ($item.PSIsContainer) { Get-LocalFiles $item $rule $false } else { $item }
    }
}

# Solo las diferencias. Lo que coincide se apunta en $states como última copia común.
function Get-Comparison($files,$tree,$states) {
    foreach ($file in $files) {
        $rel = $file.FullName.Substring($origen.Length+1).Replace('\','/')
        $project,$path = $rel -split '/',2
        $entry = $tree[$rel]
        $there = $null
        $date = $null
        if ($entry) {
            if ($entry.type.value -cne '-' -or $entry.filename.value -cne $file.Name -or !$entry.modification.value -or !$entry.size.value) {
                Add-Notice "Conflicto de nombre, tipo o metadatos. Se omite $rel"
                continue
            }
            $date = [DateTimeOffset]::Parse($entry.modification.value)
            $there = @{ Tamano=[long]$entry.size.value; Fecha=$date.ToUnixTimeSeconds() }
        }
        $here = @{ Tamano=$file.Length; Fecha=Get-UnixTime $file.LastWriteTimeUtc }
        $state = Get-FileState $here $there $states[$project][$path]
        if ($state -eq 'Igual') {
            if ($here.Fecha -eq $there.Fecha -and $here.Tamano -eq $there.Tamano) {
                $states[$project][$path] = @{ TamLocal=$here.Tamano; FechaLocal=$here.Fecha; TamRemoto=$there.Tamano; FechaRemota=$there.Fecha }
            }
            continue
        }
        [pscustomobject]@{
            Estado=$state
            Archivo=$rel
            Local=$file.LastWriteTime
            NAS=$(if ($date) { $date.LocalDateTime })
            BytesLocal=$file.Length
            BytesNAS=$(if ($there) { $there.Tamano })
        }
    }
}

function Select-UploadPlan($plan,$choices) {
    foreach ($row in $plan) {
        $choice = $choices[$row.Archivo.Split('/')[0]]
        if ($choice -and $acciones.Contains($choice) -and $row.Estado -in $acciones[$choice]) { $row }
    }
}

# ---------- Subir ----------

function New-FolderCommands($paths,$base,$known) {
    foreach ($path in $paths) {
        $dir = ''
        $parts = $path.Split('/')
        for ($i=0; $i -lt $parts.Length-1; $i++) {
            $dir = "$dir/$($parts[$i])".TrimStart('/')
            if (!$known.ContainsKey($dir)) { 'mkdir "{0}/{1}"' -f $base,$dir; $known[$dir] = $true }
        }
    }
}

# Guarda en _versiones lo que se va a sustituir. Devuelve el nombre de la carpeta de cada proyecto.
function Save-Versions($rows,$tree,[DateTimeOffset]$when) {
    $stamps = @{}
    if (!$rows.Count) { return $stamps }
    $folder = Join-Path ([IO.Path]::GetTempPath()) ('copia-'+[guid]::NewGuid().ToString('N'))
    $null = [IO.Directory]::CreateDirectory($folder)
    try {
        Set-Progress 'Guardando las versiones que se van a sustituir'
        $n = 0
        $old = @(foreach ($row in $rows) { [pscustomobject]@{ Row=$row; File=Join-Path $folder "$n"; Path=($row.Archivo -split '/',2)[1]; Project=$row.Archivo.Split('/')[0] }; $n++ })
        $null = Invoke-Sftp @($old | ForEach-Object { 'get -transfer=binary -preservetime -resumesupport=off "{0}/{1}" "{2}"' -f $Destino,$_.Row.Archivo,$_.File })
        $commands = @(foreach ($group in $old | Group-Object Project) {
            $name = $group.Name
            $stamp = "$($when.ToString('yyyy-MM-dd_HHmmss'))_$([Environment]::MachineName -replace '[^\p{L}\p{Nd}-]','-')_$([guid]::NewGuid().ToString('N').Substring(0,4))"
            $stamps[$name] = $stamp
            $base = "$Destino/$versiones/$name/$stamp"
            $table = foreach ($x in $group.Group) {
                if ((Get-Item -LiteralPath $x.File).Length -ne $x.Row.BytesNAS) { throw "$($x.Row.Archivo) ha cambiado en el NAS. Vuelve a comparar." }
                [pscustomobject]@{ Ruta=$x.Path; Vieja=[DateTimeOffset]$x.Row.NAS; Nueva=[DateTimeOffset]$x.Row.Local; Huella=(Get-FileHash -LiteralPath $x.File).Hash.ToLowerInvariant() }
            }
            $table = @($table | Sort-Object Ruta)
            $card = Join-Path $folder "$stamp.md"
            'mkdir "{0}"' -f $base
            'mkdir "{0}/archivos"' -f $base
            foreach ($complete in $false,$true) {
                $file = "$card$complete"
                [IO.File]::WriteAllText($file,(New-VersionCard $name $Destino $when $table $complete))
            }
            # La ficha va antes que los archivos: si se corta, se sabe qué es la carpeta.
            New-WriteCommands "$($card)False" $base 'LEEME-IA.md' $false
            New-FolderCommands @($group.Group.Path) "$base/archivos" @{}
            foreach ($x in $group.Group) { 'put -transfer=binary -preservetime -resumesupport=off "{0}" "{1}/archivos/{2}"' -f $x.File,$base,$x.Path }
            New-WriteCommands "$($card)True" $base 'LEEME-IA.md' $true
        })
        $null = Invoke-Sftp $commands
        return $stamps
    } finally { Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue }
}

function Format-Some([string]$what,$paths) {
    $paths = @($paths)
    if (!$paths.Count) { return '' }
    $more = if ($paths.Count -gt 20) { " y $($paths.Count-20) más" } else { '' }
    return " · $what ($($paths.Count)): $((@($paths | Select-Object -First 20 | ForEach-Object { ConvertTo-Code $_ })) -join ', ')$more"
}

# Anota la copia en copia.md y qué equipo ha subido cada archivo, para que la aplicación lo enseñe.
function Write-NasHistory($selection,$plan,$tree,$there,$stamps,[DateTimeOffset]$when,[double]$seconds) {
    Set-Progress 'Anotando la copia en el historial'
    $folder = Join-Path ([IO.Path]::GetTempPath()) ('copia-'+[guid]::NewGuid().ToString('N'))
    $null = [IO.Directory]::CreateDirectory($folder)
    try {
        $groups = @($selection | Group-Object { $_.Archivo.Split('/')[0] })
        $get = 'get -transfer=binary -resumesupport=off "{0}/{1}" "{2}"'
        $null = Invoke-Sftp @(foreach ($group in $groups) {
            $name = $group.Name
            $get -f $Destino,"$name/$($tree["$name/copia.md"].filename.value)",(Join-Path $folder "$name.md")
            if ($there["$control/autores/$name.json"]) { $get -f $Destino,"$control/autores/$name.json",(Join-Path $folder "$name.json") }
        })
        $culture = [Globalization.CultureInfo]::InvariantCulture
        $utc = $when.UtcDateTime.ToString('yyyy-MM-dd HH:mm:ss',$culture)
        $pc = ConvertTo-Code ([Environment]::MachineName)
        $commands = @(foreach ($group in $groups) {
            $name = $group.Name
            $bytes = ($group.Group | Measure-Object BytesLocal -Sum).Sum
            $version = if ($stamps[$name]) { ConvertTo-Code $stamps[$name] } else { '—' }
            $row = "| $utc | $pc | $([Environment]::OSVersion.VersionString) | $programa | $(ConvertTo-Code $Destino) | $($group.Count) | 0 | 0 | 0 | 0 | $([Math]::Ceiling($bytes/1024)) | $($seconds.ToString('0.0',$culture)) | $version |"
            $path = { ($_.Archivo -split '/',2)[1] }
            $rest = @($plan | Where-Object { $_.Archivo.StartsWith("$name/",[StringComparison]::OrdinalIgnoreCase) -and $_.Archivo -notin $group.Group.Archivo } | ForEach-Object $path)
            $record = "- $utc · $pc · llevar"+(Format-Some 'conflictos' ($group.Group | Where-Object Estado -eq 'Conflicto' | ForEach-Object $path))+(Format-Some 'sin tocar' $rest)
            $file = Join-Path $folder "$name.md"
            [IO.File]::WriteAllText($file,(Add-HistoryEntry ([IO.File]::ReadAllText($file)) $row $record))
            New-WriteCommands $file "$Destino/$name" $tree["$name/copia.md"].filename.value $true

            $file = Join-Path $folder "$name.json"
            $had = Test-Path -LiteralPath $file
            try {
                $authors = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::OrdinalIgnoreCase)
                if ($had) { foreach ($x in ([IO.File]::ReadAllText($file) | ConvertFrom-Json).PSObject.Properties) { $authors[$x.Name] = $x.Value } }
                foreach ($x in $group.Group) {
                    $time = [DateTimeOffset]::FromUnixTimeSeconds((Get-UnixTime $x.Local.ToUniversalTime())).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",$culture)
                    $authors[($x.Archivo -split "/",2)[1]] = [ordered]@{ Equipo=[Environment]::MachineName; Tamano=$x.BytesLocal; Fecha=$time }
                }
                [IO.File]::WriteAllText($file,($authors | ConvertTo-Json -Depth 4 -Compress))
                New-WriteCommands $file "$Destino/$control/autores" "$name.json" $had
            } catch { Add-Notice "No se pudo anotar quién ha subido los archivos de ${name}: $_" }
        })
        $null = Invoke-Sftp $commands
    } finally { Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue }
}

function Invoke-Upload($selection,$projects,$rules,$plan,$states,[string]$stateFolder) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $when = [DateTimeOffset]::Now
    $names = @($selection | ForEach-Object { $_.Archivo.Split('/')[0] } | Select-Object -Unique)
    try {
        $there = Enter-NasLock $names
        # Con el bloqueo puesto, releer ambos lados. Cancelar todo si cambia una fila elegida.
        $current = @(foreach ($row in $selection) {
            $item = Get-Item -LiteralPath (Join-Path $origen $row.Archivo) -Force
            if ($item.PSIsContainer -or $item.LinkType) { throw 'El origen ha cambiado.' }
            $item
        })
        $tree = Get-RemoteTree $current
        foreach ($project in $projects) {
            if ($project.Name -notin $names) { continue }
            $latest = Get-CopiaRules $project $tree
            if ($latest.Leader -ne [Environment]::MachineName -or $latest.Blocked -or (ConvertTo-Json $latest -Compress) -cne (ConvertTo-Json $rules[$project.Name] -Compress)) {
                throw "Han cambiado las reglas de copia de $($project.Name). Vuelve a comparar. $($latest.Info)"
            }
        }
        $check = @(Get-Comparison $current $tree $states)
        if ((ConvertTo-Json -InputObject @($selection) -Compress) -cne (ConvertTo-Json -InputObject $check -Compress)) {
            throw 'La comparación ha cambiado. Vuelve a revisar los archivos.'
        }
        $stamps = Save-Versions @($selection | Where-Object { $null -ne $_.BytesNAS }) $tree $when
        Set-Progress 'Subiendo archivos al NAS'
        $known = @{}
        foreach ($key in $tree.Keys) { $known[$key] = $true }
        $commands = @(New-FolderCommands @($selection | ForEach-Object Archivo) $Destino $known)
        $commands += @(foreach ($row in $selection) {
            $at = $row.Archivo.LastIndexOf('/')
            New-WriteCommands (Join-Path $origen $row.Archivo) "$Destino/$($row.Archivo.Substring(0,$at))" $row.Archivo.Substring($at+1) ($null -ne $row.BytesNAS)
        })
        $result = Invoke-Sftp $commands
        if ($result.SelectNodes('//*[local-name()="upload"][*[local-name()="result"]/@success="true"]').Count -ne @($selection).Count) {
            throw 'No se pudieron verificar todas las subidas. Vuelve a comparar.'
        }
        foreach ($row in $selection) {
            $name,$path = $row.Archivo -split '/',2
            $time = Get-UnixTime $row.Local.ToUniversalTime()
            $states[$name][$path] = @{ TamLocal=$row.BytesLocal; FechaLocal=$time; TamRemoto=$row.BytesLocal; FechaRemota=$time }
        }
        foreach ($name in $names) { Save-State (Get-StatePath $stateFolder $name) $states[$name] }
        try { Write-NasHistory $selection $plan $tree $there $stamps $when $clock.Elapsed.TotalSeconds }
        catch { Add-Notice "Los archivos están subidos, pero no se pudo anotar la copia en el historial: $_" }
    } finally { Exit-NasLock }
    $text = "Archivos subidos: $(@($selection).Count)"
    if ($stamps.Count) { $text += ". Las versiones sustituidas están en $versiones" }
    return $text
}
