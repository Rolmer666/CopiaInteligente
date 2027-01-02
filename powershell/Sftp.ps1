# Estado compartido con las ventanas. Cada runspace recibe el mismo $progress.
function New-Progress {
    return [hashtable]::Synchronized(@{
        Text=''; Detail=''; Value=0; Max=0; Close=$false; Cancel=$false; CanCancel=$false; Window=$null
        Notices=[Collections.ArrayList]::Synchronized([Collections.ArrayList]::new())
    })
}

function Set-Progress([string]$text,[int]$max=0) {
    $progress.Value = 0
    $progress.Max = $max
    $progress.Detail = ''
    $progress.Text = $text
}

function Add-Notice([string]$text) {
    if (!$progress.Notices.Contains($text)) { $null = $progress.Notices.Add($text) }
}

function Assert-NotCancelled {
    if ($progress.CanCancel -and $progress.Cancel) { throw [OperationCanceledException]::new('Cancelado.') }
}

function Invoke-Sftp($commands) {
    Assert-NotCancelled
    $pattern = '^(ls|get|put|mkdir|mv|rm) [^"]*"([^"]+)"'
    $progress.Value = 0
    $progress.Max = @($commands -match $pattern).Count
    $progress.Detail = 'Conectando con el NAS...'
    $started = 0
    $scriptFile = [IO.Path]::GetTempFileName()
    $log = "$scriptFile.xml"
    try {
        $lines = @('option batch abort','option confirm on',"open $sesion",'option echo on') + $commands + 'exit'
        [IO.File]::WriteAllLines($scriptFile,$lines,[Text.UTF8Encoding]::new($true))
        # Con echo, WinSCP escribe cada orden justo antes de ejecutarla.
        $output = & $winscp "/script=$scriptFile" "/xmllog=$log" | ForEach-Object {
            if ($_ -match $pattern) {
                $progress.Value = $started
                $progress.Detail = $Matches[2]
                $started++
                Assert-NotCancelled
            }
            $_
        }
        if ($LASTEXITCODE -ne 0) {
            $tail = ($output | Select-Object -Last 12) -join "`r`n"
            throw "WinSCP ha interrumpido la operación. Si ya empezó la subida, vuelve a comparar.`r`n`r`n$tail"
        }
        $progress.Value = $progress.Max
        $xml = New-Object System.Xml.XmlDocument
        $xml.Load($log)
        return ,$xml
    } finally {
        Remove-Item -LiteralPath $scriptFile,$log -Force -ErrorAction SilentlyContinue
    }
}

# Listar solo directorios necesarios, agrupando cada nivel en una conexion.
function Get-RemoteTree($files,$projectsToCheck=@(),$scanErrors=$null) {
    $children = @{}
    # Consultar también la raíz de proyectos sin archivos locales.
    foreach ($project in $projectsToCheck) {
        if (!$children.ContainsKey('')) { $children[''] = @{} }
        $children[''][$project.Name] = $true
        $children[$project.Name] = @{}
    }
    foreach ($file in $files) {
        $path = $file.DirectoryName.Substring($origen.Length+1).Replace('\','/')
        if (!$children.ContainsKey($path)) { $children[$path] = @{} }
        while ($path.Length) {
            $parent = $path.Substring(0,[Math]::Max(0,$path.LastIndexOf('/')))
            if (!$children.ContainsKey($parent)) { $children[$parent] = @{} }
            if ($children[$parent].ContainsKey($path)) { break }
            $children[$parent][$path] = $true
            $path = $parent
        }
    }
    $tree = @{}
    $level = @('')
    $depth = 0
    while ($level.Count) {
        $depth++
        Set-Progress "Consultando carpetas del NAS, nivel $depth"
        $commands = foreach ($dir in $level) { 'ls "{0}/"' -f ($Destino+'/'+$dir).TrimEnd('/') }
        $xml = Invoke-Sftp @($commands)
        $lists = $xml.SelectNodes('//*[local-name()="ls"]')
        if ($lists.Count -ne $level.Count) { throw 'Listado remoto incompleto.' }
        $next = [Collections.Generic.List[string]]::new()
        for ($i=0; $i -lt $level.Count; $i++) {
            $dir = $level[$i]
            $list = $lists[$i]
            if ($list.result.success -ne 'true' -or !$list.SelectSingleNode('*[local-name()="files"]')) {
                throw "No se pudo comparar $dir"
            }
            foreach ($entry in $list.SelectNodes('*[local-name()="files"]/*[local-name()="file"]')) {
                $name = $entry.filename.value
                if ($name -in '.','..') { continue }
                $rel = ($dir+'/'+$name).TrimStart('/')
                if ($tree.ContainsKey($rel)) {
                    if ($null -ne $scanErrors) {
                        $scanErrors[$rel.Split('/')[0]] = "Nombres ambiguos en el NAS: $rel"
                        continue
                    }
                    throw "Nombres ambiguos en el NAS: $rel"
                }
                $tree[$rel] = $entry
                if ($children[$dir].ContainsKey($rel)) {
                    # WinSCP puede identificar directorios como D o d.
                    if ($entry.type.value -cnotin @('D','d')) {
                        if ($null -ne $scanErrors) { $scanErrors[$rel] = 'El elemento remoto no es una carpeta.'; continue }
                        throw "Se esperaba una carpeta en el NAS en '$rel'. Tipo recibido: '$($entry.type.value)'."
                    }
                    if ($rel -cnotin $children[$dir].Keys) {
                        if ($null -ne $scanErrors) { $scanErrors[$rel] = "Diferencia de mayúsculas con $rel"; continue }
                        $localName = $children[$dir].Keys | Where-Object { $_ -eq $rel }
                        throw "Diferencia de mayúsculas. Local '$localName', NAS '$rel'."
                    }
                    $next.Add($rel)
                }
            }
        }
        $level = $next
    }
    return $tree
}

function Test-NasPath([string]$path) {
    return $path -match '^/[^/]' -and $path -notmatch '["%*?\[\]\\\x00-\x1f]|/\.\.?(/|$)|//'
}

# Una sola sesión de descarga para los copia.md de todas las carpetas.
function Get-ProjectRules($projects,$tree,$scanErrors=@{}) {
    $paths = @{}
    $rules = @{}
    try {
        $commands = @(foreach ($project in $projects) {
            $name = $project.Name
            $entry = $tree["$name/copia.md"]
            if ($scanErrors[$name] -or !$entry -or $entry.type.value -cne '-') { continue }
            $paths[$name] = New-TempPath
            'get -transfer=binary -resumesupport=off "{0}/{1}/{2}" "{3}"' -f $Destino,$name,$entry.filename.value,$paths[$name]
        })
        if ($commands.Count) {
            Set-Progress 'Leyendo copia.md de los proyectos'
            try { $null = Invoke-Sftp $commands }
            catch {
                # Un fallo en lote no debe convertir una descarga parcial en configuración válida.
                foreach ($name in $paths.Keys) { $scanErrors[$name] = 'Descarga incompleta. Actualiza el panel.' }
            }
        }
        foreach ($project in $projects) {
            $name = $project.Name
            if ($scanErrors[$name]) {
                $rules[$name] = [pscustomobject]@{
                    Status='No verificado'; Remote='Error'; Info=$scanErrors[$name]
                    Blocked=$true; CanClaim=$false; CanRelease=$false
                }
            } else {
                $rules[$name] = Get-CopiaRules $project $tree -downloaded $paths[$name]
            }
        }
        return $rules
    } finally {
        foreach ($file in $paths.Values) { Remove-Item -LiteralPath $file -Force -ErrorAction SilentlyContinue }
    }
}

