# Prueba la versión en PowerShell en una carpeta temporal, sin tocar proyectos ni el NAS.
#   Probar.ps1                                              reglas, comparadas con el código del motor
#   Probar.ps1 -Servidor <Motor.Pruebas.exe> -Parte <x>     subidas a un SFTP local: nuevo, cambios, bloqueo o flujo (con ventanas)
#   Probar.ps1 -Servidor <...> -Parte aplicacion -Copia <copia.exe>   cruce con la aplicación en la misma carpeta
#   Probar.ps1 -Capturas <carpeta>                          ventana de acciones, con datos inventados
param([string]$Servidor,[ValidateSet("nuevo","cambios","bloqueo","aplicacion","flujo")][string]$Parte="nuevo",[string]$Copia,[string]$Capturas)
$ErrorActionPreference = 'Stop'
$codigo = Split-Path $PSScriptRoot
foreach ($f in 'Nucleo','Copiar','Leer-Copia','Preferencias','Sftp','Ventana') { . "$codigo\$f.ps1" }
# De Subir.ps1 solo las funciones: el resto abre ventanas.
$ast = [Management.Automation.Language.Parser]::ParseFile("$codigo\Subir.ps1",[ref]$null,[ref]$null)
foreach ($f in $ast.FindAll({ param($x) $x -is [Management.Automation.Language.FunctionDefinitionAst] },$false)) { . ([scriptblock]::Create($f.Extent.Text)) }
. ([scriptblock]::Create(($ast.FindAll({ param($x) $x -is [Management.Automation.Language.AssignmentStatementAst] -and $x.Left.Extent.Text -in '$columnas','$accionesReserva' },$false).Extent.Text -join "`n")))
$programa = 'PowerShell pruebas'
$winscp = Join-Path ${env:ProgramFiles(x86)} 'WinSCP\WinSCP.com'
$omitidas = @('extracciones')
$progress = New-Progress
$yo = [Environment]::MachineName
$cuenta = @{ Bien=0; Mal=0 }
function Test-Si([string]$que,$ok) { if ($ok) { $cuenta.Bien++ } else { $cuenta.Mal++; "FALLO: $que" } }
function Test-Falla([string]$que,[string]$texto,[scriptblock]$hace) {
    try { $null = & $hace; Test-Si "$que (no ha fallado)" $false } catch { Test-Si "$que [$($_.Exception.Message)]" ($_.Exception.Message -like "*$texto*") }
}
function Get-Config([string]$lineas) { return Read-CopiaText "$marca`n# Copia de ``web```n`n$inicioConfig`n## Configuración`n`n$lineas`n$finConfig`n" }

# ---------- Reglas ----------

$motor = Join-Path (Split-Path $codigo) 'src\Motor'
if (Test-Path $motor) {
    $cs = [IO.File]::ReadAllText("$motor\Exclusiones.cs")
    $lista = { param($patron) @([regex]::Matches([regex]::Match($cs,$patron,'Singleline').Groups[1].Value,'"([^"]+)"') | ForEach-Object { $_.Groups[1].Value }) }
    Test-Si 'mismas carpetas excluidas' ("$(& $lista 'CarpetasIniciales = \[(.*?)\];')" -ceq "$carpetasExcluidas")
    Test-Si 'mismos archivos excluidos' ("$(@(& $lista 'Claves = \[(.*?)\];')+@(& $lista '\.\. Claves,(.*?)\];'))" -ceq "$archivosExcluidos")
    Test-Si 'mismas plantillas permitidas' ("$(& $lista 'Permitidos = \[(.*?)\];')" -ceq "$archivosPermitidos")
    $cs = [IO.File]::ReadAllText("$motor\Fichas.cs")
    foreach ($t in $marca,$cabeceraHistorial,$separadorHistorial,$tituloRegistro,'Todavía no se ha sincronizado.') { Test-Si "el motor escribe «$t»" $cs.Contains($t) }
    $cs = [IO.File]::ReadAllText("$motor\Configuracion.cs")
    foreach ($t in @($inicioConfig,$finConfig)+$claves) { Test-Si "el motor lee «$t»" $cs.Contains("`"$t`"") }
}
foreach ($x in '.env','.env.local','a.PEM','id_rsa.pub','~$informe.docx','x.tmp','Thumbs.db','.copia-tmp-1') { Test-Si "no viaja $x" (Test-ExcludedFile $x) }
foreach ($x in '.env.example','env.txt','clave.keys','a.cs') { Test-Si "viaja $x" (!(Test-ExcludedFile $x)) }
Test-Si 'excluir también' ((Test-ExcludedFile 'a.log' @('*.log','salida/')) -and (Test-ExcludedFolder 'Salida' @('*.log','salida/')) -and !(Test-ExcludedFile 'salida' @('salida/')) -and !(Test-ExcludedFile 'a1.x' @('a[1].x')))

$c = Get-Config "- Tipo: trabajo`n- **Reservado para:** ``PC UNO`` hasta 2030-05-01`n- Excluir también: borradores/, *.log`nuna línea suelta"
Test-Si 'reserva con espacios y solo día' ($c.Reserva -eq 'PC UNO' -and $c.Hasta -eq [datetime]'2030-05-02')
Test-Si 'vale hasta el final del día' ((Get-ReservationOwner $c ([datetime]'2030-05-01 23:59')) -eq 'PC UNO' -and !(Get-ReservationOwner $c ([datetime]'2030-05-02')))
Test-Si 'exclusiones y proyecto' ("$($c.Excluir)" -eq 'borradores/ *.log' -and $c.Proyecto -eq 'web')
$c = Get-Config '- Reservado para: OTRO hasta mañana'
Test-Si 'fecha que no se entiende: vigente y con aviso' ((Get-ReservationOwner $c) -eq 'OTRO' -and $c.Avisos.Count -eq 1)
Test-Si 'sin reserva' (!(Get-ReservationOwner (Get-Config '- Reservado para: ninguno')))
Test-Si 'hora propuesta' ((Get-DefaultEnd ([datetime]'2030-05-01 09:00')) -eq [datetime]'2030-05-01 20:00' -and (Get-DefaultEnd ([datetime]'2030-05-01 19:30')) -eq [datetime]'2030-05-02 20:00')
Test-Si 'otro copia.md' ($null -eq (Read-CopiaText "# Receta`n`nhola"))
Test-Si 'a mano y sin marcas' ((Read-CopiaText "- Reservado para: X").Reserva -eq 'X')

$a = @{ Tamano=1; Fecha=10 }; $b = @{ Tamano=2; Fecha=20 }; $d = @{ Tamano=3; Fecha=30 }
$u = @{ TamLocal=1; FechaLocal=10; TamRemoto=1; FechaRemota=10 }
foreach ($x in @($a,$null,$null,'Nuevo'),@($a,$null,$u,'Borrado en el NAS'),@($a,$a,$null,'Igual'),@($a,$b,$null,'Conflicto'),@($b,$a,$u,'Cambiado aquí'),@($a,$b,$u,'Cambiado en el NAS'),@($b,$d,$u,'Conflicto'),@($b,$b,$u,'Igual')) {
    Test-Si "estado $($x[3])" ((Get-FileState $x[0] $x[1] $x[2]) -eq $x[3])
}
$t = Add-HistoryEntry "## Historial`r`n`r`nTodavía no se ha sincronizado.`r`n" '| 2 a |' '- 2 a'
$t = Add-HistoryEntry $t '| 2 b |' '- 2 b'
Test-Si 'el historial se acumula, lo último primero' ($t.IndexOf('| 2 b |') -gt 0 -and $t.IndexOf('| 2 b |') -lt $t.IndexOf('| 2 a |') -and $t.IndexOf('- 2 b') -lt $t.IndexOf('- 2 a') -and !$t.Contains('Todavía'))
Test-Si 'bloqueo muerto' ((Test-DeadLock @{ Equipo=$yo; Proceso=$PID; Inicio='2001-01-01T00:00:00Z' }) -and !(Test-DeadLock @{ Equipo='OTRO'; Proceso=1; Inicio='2001-01-01T00:00:00Z' }) -and !(Test-DeadLock @{ Equipo=$yo; Proceso=$PID; Inicio=(Get-Process -Id $PID).StartTime.ToUniversalTime().ToString('o') }))

# ---------- Subidas reales contra un SFTP de este mismo equipo ----------

if ($Servidor) {
    $raiz = Join-Path ([IO.Path]::GetTempPath()) "copia-ps-$([guid]::NewGuid().ToString('N'))"
    $origen = "$raiz\aqui"; $nas = "$raiz\nas"; $datos = "$raiz\datos"; $web = "$origen\web"
    foreach ($x in "$web\sub dir","$web\node_modules",$nas,$datos,"$raiz\otro","$raiz\prog\datos") { $null = New-Item -ItemType Directory $x }
    $info = [Diagnostics.ProcessStartInfo]::new($Servidor,'--servidor')
    $info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.RedirectStandardInput = $true; $info.RedirectStandardOutput = $true
    $proceso = [Diagnostics.Process]::Start($info)
    try {
        $puerto,$clave = $proceso.StandardOutput.ReadLine().Trim() -split ' '
        $sesion = "sftp://prueba:$clave@127.0.0.1:$puerto/ -hostkey=`"*`""
        $Destino = '/'+($nas.Substring(0,1).ToLower())+$nas.Substring(2).Replace('\','/')
        function Set-Texto([string]$f,[string]$t) { [IO.File]::WriteAllText($f,$t) }
        # Lo mismo que hace Subir.ps1, sin ventanas.
        function Get-Vista {
            $script:proyectos = @([pscustomobject]@{ Name='web'; FullName=$web })
            $script:reglas = Get-ProjectRules $proyectos (Get-RemoteTree @() $proyectos)
            $script:estados = @{ web=Read-State (Get-StatePath $datos 'web') }
            $ficheros = @(Get-LocalFiles $proyectos[0] $reglas.web)
            $script:plan = @(Get-Comparison $ficheros (Get-RemoteTree $ficheros) $estados)
            Save-State (Get-StatePath $datos 'web') $estados.web
        }
        function Invoke-Subida([string]$accion) {
            $elegido = @(Select-UploadPlan $plan @{ web=$accion })
            Invoke-Upload $elegido $proyectos $reglas $plan $estados $datos
        }
        function Get-Estado([string]$f) { return ($plan | Where-Object Archivo -eq "web/$f").Estado }

        Set-Texto "$web\a.txt" 'a1'; Set-Texto "$web\b.txt" 'b1'; Set-Texto "$web\sub dir\ñ c.txt" 'c1'; Set-Texto "$web\.env" 'x'; Set-Texto "$web\node_modules\m.js" 'm'
        if ($Parte -notin "nuevo","flujo") {
            # Como si ya se hubiera subido: iguales en los dos lados y reservado para este equipo.
            $null = New-Item -ItemType Directory "$nas\web\sub dir"
            foreach ($x in 'a.txt','b.txt','sub dir\ñ c.txt') { Copy-Item "$web\$x" "$nas\web\$x" }
            Set-ReservationFile "$nas\web\copia.md" 'web' $yo
            Get-Vista
            Test-Si 'punto de partida' ($plan.Count -eq 0 -and $estados.web.Count -eq 3)
        }

        if ($Parte -eq 'nuevo') {
            Get-Vista
            Test-Si 'sin reserva no se sube' ($reglas.web.Blocked -and $reglas.web.CanClaim)
            Test-Falla 'hora de fin pasada' 'ya ha pasado' { Set-NasLeader $proyectos[0] $reglas.web $false (Get-Date).AddMinutes(-1) }
            $null = Set-NasLeader $proyectos[0] $reglas.web $false '2099-01-01 20:00'
            Get-Vista
            Test-Si "reserva con hora de fin: $($reglas.web.Status)" ($reglas.web.Status -eq "$yo hasta 2099-01-01 20:00")
            Test-Si 'líder' ($reglas.web.CanRelease -and !$reglas.web.Blocked)
            Test-Si 'tres nuevos, sin claves ni dependencias' ($plan.Count -eq 3 -and !@($plan | Where-Object Estado -ne 'Nuevo').Count)
            $null = Invoke-Subida 'Solo nuevos'
            Test-Si 'han llegado' ([IO.File]::ReadAllText("$nas\web\sub dir\ñ c.txt") -eq 'c1' -and !(Test-Path "$nas\web\.env"))
            Get-Vista
            Test-Si 'al día' ($plan.Count -eq 0)
            $null = Set-NasLeader $proyectos[0] $reglas.web $false '2099-02-02 18:30'
            Get-Vista
            Test-Si "cambiar la hora: $($reglas.web.Status)" ($reglas.web.Status -eq "$yo hasta 2099-02-02 18:30" -and !$reglas.web.Blocked)
            Set-ReservationFile "$nas\web\copia.md" 'web' "$yo hasta 2020-01-01 10:00"
            Get-Vista
            Test-Si 'al acabar la reserva queda libre' ($reglas.web.Blocked -and $reglas.web.CanClaim -and !$reglas.web.Leader)
            Test-Si 'sin bloqueos ni temporales' (!(Get-ChildItem $nas -Recurse -Force | Where-Object { $_.Name -like '.copia-tmp-*' -or $_.FullName -like '*\bloqueos\*' }))
        }

        if ($Parte -eq 'flujo') {
            # Subir.ps1 de principio a fin con sus ventanas: una copia con la sesión de prueba, y un reloj que pulsa los botones.
            $copiaPs = "$raiz\programa"
            $null = New-Item -ItemType Directory $copiaPs
            Copy-Item "$codigo\*.ps1","$codigo\VERSION" $copiaPs
            [IO.File]::WriteAllText("$copiaPs\ajustes.json",(@{ Sesion='prueba'; Destino=$Destino; Carpeta=$origen } | ConvertTo-Json))
            $texto = [IO.File]::ReadAllText("$copiaPs\Subir.ps1")
            foreach ($x in @('''"{0}"'' -f $settings.Sesion','$env:PRUEBA_SESION'),@('[Windows.Forms.MessageBox]::Show($form,$text,''Confirmar cambios en el NAS'',''YesNo'',$icon,''Button2'')','''Yes''')) {
                if (!$texto.Contains($x[0])) { throw "Subir.ps1 ha cambiado: $($x[0])" }
                $texto = $texto.Replace($x[0],$x[1])
            }
            [IO.File]::WriteAllText("$copiaPs\Subir.ps1",$texto,[Text.UTF8Encoding]::new($true))
            [IO.File]::AppendAllText("$copiaPs\Ventana.ps1","`r`nfunction Show-Message([string]`$text,[string]`$icon='Information') { [IO.File]::AppendAllText(`"`$env:PRUEBA_SALIDA`",`"`${icon}: `$text`") }",[Text.UTF8Encoding]::new($false))
            $guion = @'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
$accion = @('Ser líder','Solo nuevos'); $vez = @{ N=0 }
$reloj = [Windows.Forms.Timer]::new(); $reloj.Interval = 400
$reloj.Add_Tick({
    foreach ($f in @([Windows.Forms.Application]::OpenForms)) {
        $g = $f.Controls | Where-Object { $_ -is [Windows.Forms.DataGridView] }
        if (!$g) { continue }
        if ($f.Text -like 'Copia inteligente*') {
            $boton = $f.Controls | Where-Object Text -eq 'Comparar selección'
            if (!$boton.Enabled -and $g.Rows[0].Cells[2].Value -eq 'Consultando') { $g.Rows[0].Cells[0].Value = $true }
            elseif ($boton.Enabled) { $m = [Drawing.Bitmap]::new($f.Width,$f.Height); $f.DrawToBitmap($m,[Drawing.Rectangle]::new(0,0,$f.Width,$f.Height)); $m.Save("$env:PRUEBA_SALIDA.png"); $f.DialogResult = 'OK' }
        } elseif ($f.Text -like 'Subida por proyecto*' -and $vez.N -lt 2) {
            $g.Rows[0].Cells[6].Value = $accion[$vez.N]; $vez.N++; $f.DialogResult = 'OK'
        }
    }
})
$reloj.Start()
& "$env:PRUEBA_PROGRAMA\Subir.ps1"
'@
            [IO.File]::WriteAllText("$raiz\guion.ps1",$guion,[Text.UTF8Encoding]::new($true))
            $antes = $env:LOCALAPPDATA
            $env:PRUEBA_SESION = $sesion; $env:PRUEBA_SALIDA = "$raiz\salida"; $env:PRUEBA_PROGRAMA = $copiaPs; $env:LOCALAPPDATA = $datos
            try {
                $p = Start-Process powershell.exe -ArgumentList "-NoProfile -STA -ExecutionPolicy Bypass -File `"$raiz\guion.ps1`"" -PassThru -WindowStyle Hidden -RedirectStandardError "$raiz\errores"
                if (!$p.WaitForExit(75000)) { $p.Kill(); Test-Si 'acaba a tiempo' $false }
            } finally { $env:LOCALAPPDATA = $antes; $env:PRUEBA_SESION = $null }
            $s = if (Test-Path "$raiz\salida") { [IO.File]::ReadAllText("$raiz\salida") }
            Test-Si "recorrido completo: $s $([IO.File]::ReadAllText("$raiz\errores",[Text.Encoding]::GetEncoding(850)))" ($s -match 'Líder en el NAS: \S+ hasta \d{4}-' -and $s -match 'Archivos subidos: 3' -and $s -notmatch 'Error' -and (Test-Path "$nas\web\sub dir\ñ c.txt"))
            if ($Capturas -and (Test-Path "$raiz\salida.png")) { $null = [IO.Directory]::CreateDirectory($Capturas); Copy-Item "$raiz\salida.png" "$Capturas\panel.png" }
        }

        if ($Parte -eq 'cambios') {
            Set-Texto "$web\a.txt" 'a2 aquí'; Set-Texto "$nas\web\b.txt" 'b2 en el NAS'; Remove-Item "$nas\web\sub dir\ñ c.txt"; Set-Texto "$web\d.txt" 'd1'
            Get-Vista
            Test-Si "estados: $($plan | ForEach-Object { $_.Archivo+'='+$_.Estado })" ((Get-Estado 'a.txt') -eq 'Cambiado aquí' -and (Get-Estado 'b.txt') -eq 'Cambiado en el NAS' -and (Get-Estado 'sub dir/ñ c.txt') -eq 'Borrado en el NAS' -and (Get-Estado 'd.txt') -eq 'Nuevo')
            $null = Invoke-Subida 'Nuevos y cambiados aquí'
            Test-Si 'sube lo de aquí y respeta el NAS' ([IO.File]::ReadAllText("$nas\web\a.txt") -eq 'a2 aquí' -and [IO.File]::ReadAllText("$nas\web\b.txt") -eq 'b2 en el NAS' -and !(Test-Path "$nas\web\sub dir\ñ c.txt") -and (Test-Path "$nas\web\d.txt"))
            $v = @(Get-ChildItem "$nas\_versiones\web" -Directory)
            Test-Si 'guarda la versión sustituida' ($v.Count -eq 1 -and [IO.File]::ReadAllText("$($v[0].FullName)\archivos\a.txt") -eq 'a1' -and [IO.File]::ReadAllText("$($v[0].FullName)\LEEME-IA.md").Contains('**Estado: completa.**'))
            Set-Texto "$web\a.txt" 'a3 aquí'; Set-Texto "$nas\web\a.txt" 'a3 en el NAS'
            Get-Vista
            Test-Si 'conflicto' ((Get-Estado 'a.txt') -eq 'Conflicto' -and !@(Select-UploadPlan $plan @{ web='Nuevos y cambiados aquí' }).Count)
        }

        if ($Parte -eq 'bloqueo') {
            Set-Texto "$web\a.txt" 'a3 aquí'
            Get-Vista
            # Alguien cambia algo entre la comparación y la subida.
            Set-Texto "$nas\web\a.txt" 'a4 en el NAS'
            Test-Falla 'cambio durante la revisión' 'ha cambiado' { Invoke-Subida 'Todo, aunque pise el NAS' }
            Test-Si 'no lo pisa y quita su bloqueo' ([IO.File]::ReadAllText("$nas\web\a.txt") -eq 'a4 en el NAS' -and !(Get-ChildItem "$nas\_copia-inteligente\bloqueos" -Force))
            # Bloqueo de la aplicación en otro equipo.
            $bloqueo = "$nas\_copia-inteligente\bloqueos\web.json"
            $json = '{"Equipo":"OTRO","Proceso":1,"Inicio":"2026-01-01T00:00:00Z","Desde":"2026-01-01T00:00:00Z","Id":"x"}'
            Set-Texto $bloqueo $json
            Get-Vista
            Test-Falla 'respeta el bloqueo de la aplicación' 'OTRO está copiando' { Invoke-Subida 'Todo, aunque pise el NAS' }
            Test-Si 'no quita un bloqueo ajeno' ([IO.File]::ReadAllText($bloqueo) -eq $json)
            Set-Texto $bloqueo $json.Replace('OTRO',$yo)
            $null = Invoke-Subida 'Todo, aunque pise el NAS'
            Test-Si 'un bloqueo propio y muerto no estorba' ([IO.File]::ReadAllText("$nas\web\a.txt") -eq 'a3 aquí' -and !(Test-Path $bloqueo))
            Set-Texto "$nas\web\copia.md" ([IO.File]::ReadAllText("$nas\web\copia.md") -replace 'Reservado para: .*','Reservado para: OTRO hasta 2099-01-01')
            Get-Vista
            Test-Si 'reserva ajena' ($reglas.web.Blocked -and !$reglas.web.CanClaim -and $reglas.web.Leader -eq 'OTRO')
        }

        if ($Parte -eq 'aplicacion') {
            # La aplicación mira la misma carpeta del NAS desde otra carpeta local.
            function Invoke-Copia([string]$orden) {
                $i = [Diagnostics.ProcessStartInfo]::new("$raiz\prog\copia.exe",$orden)
                $i.WorkingDirectory = "$raiz\otro"; $i.UseShellExecute = $false; $i.CreateNoWindow = $true
                $i.RedirectStandardInput = $true; $i.RedirectStandardOutput = $true; $i.RedirectStandardError = $true
                $i.StandardOutputEncoding = [Text.Encoding]::UTF8; $i.StandardErrorEncoding = [Text.Encoding]::UTF8
                $p = [Diagnostics.Process]::Start($i); $p.StandardInput.Close()
                $e = $p.StandardError.ReadToEndAsync(); $s = $p.StandardOutput.ReadToEnd(); $p.WaitForExit()
                return "$s$($e.Result)"
            }
            Copy-Item $Copia "$raiz\prog\copia.exe"
            Set-Texto "$web\a.txt" 'a2 aquí'
            Get-Vista
            $null = Invoke-Subida 'Nuevos y cambiados aquí'
            $s = Invoke-Copia "anadir `"$raiz\otro\web`" --destino `"$nas`" --nombre web --traer"
            Test-Si "la aplicación lo trae: $s" ((Test-Path "$raiz\otro\web\sub dir\ñ c.txt") -and [IO.File]::ReadAllText("$raiz\otro\web\a.txt") -eq 'a2 aquí')
            $s = Invoke-Copia 'historial web'
            $v = @(Get-ChildItem "$nas\_versiones\web" -Directory)
            Test-Si "la aplicación enseña esta copia y su versión: $s" ($v.Count -eq 1 -and $s -match 'llevar|subid' -and $s -match [regex]::Escape($yo))
            # El bloqueo de este programa también frena a la aplicación.
            Set-Texto "$raiz\otro\web\z.txt" 'z'
            $null = Enter-NasLock @('web')
            $s = Invoke-Copia 'llevar web --si'
            Test-Si "la aplicación respeta este bloqueo: $s" ($s -match 'está sincronizando|bloquead' -and !(Test-Path "$nas\web\z.txt"))
            Exit-NasLock
            $s = Invoke-Copia 'sincronizar web --si'
            Test-Si "la aplicación sincroniza sin conflictos: $s" ((Test-Path "$nas\web\z.txt") -and !(Get-ChildItem "$raiz\otro\web" -Recurse -Filter '*.conflicto-remoto-*'))
            Test-Si 'y conserva la línea de este programa' ([IO.File]::ReadAllText("$nas\web\copia.md") -match '\| PowerShell pruebas \|')
            Get-Vista
            Test-Si 'este programa entiende lo que ha escrito la aplicación' ($reglas.web.CanRelease -and $plan.Count -eq 0)
        }
        if ($progress.Notices.Count) { "Avisos: $($progress.Notices -join ' | ')" }
    } finally {
        $proceso.StandardInput.Close()
        if (!$proceso.WaitForExit(5000)) { $proceso.Kill() }
        Remove-Item $raiz -Recurse -Force
    }
}

# ---------- Ventana ----------

if ($Capturas -and !$Servidor) {
    $null = [IO.Directory]::CreateDirectory($Capturas)
    Add-Type -AssemblyName System.Windows.Forms,System.Drawing
    $Destino = '/share/Proyectos'
    $nombres = 'web','api','notas' | ForEach-Object { [pscustomobject]@{ Name=$_ } }
    $libre = [pscustomobject]@{ Status='Sin líder'; Info='NAS · Sin copia.md.'; Blocked=$true; CanClaim=$true; CanRelease=$false }
    $mio = [pscustomobject]@{ Status='SOBREMESA'; Info='NAS · copia.md presente.'; Blocked=$false; CanClaim=$false; CanRelease=$true }
    $r = @{ web=$mio; api=$mio; notas=$libre }
    $p = @('Nuevo','Nuevo','Cambiado aquí','Conflicto','Cambiado en el NAS','Borrado en el NAS' | ForEach-Object { [pscustomobject]@{ Archivo='web/x'; Estado=$_ } }) + [pscustomobject]@{ Archivo='api/y'; Estado='Cambiado aquí' }
    $resumen = @(Get-ProjectSummary $nombres $p $r)
    $reloj = [Windows.Forms.Timer]::new(); $reloj.Interval = 700
    $vista = @{}
    $reloj.Add_Tick({
        $reloj.Stop()
        $f = [Windows.Forms.Application]::OpenForms[0]
        $imagen = [Drawing.Bitmap]::new($f.Width,$f.Height)
        $f.DrawToBitmap($imagen,[Drawing.Rectangle]::new(0,0,$f.Width,$f.Height))
        $imagen.Save("$Capturas\acciones.png")
        $g = $f.Controls | Where-Object { $_ -is [Windows.Forms.DataGridView] }
        $vista.Opciones = @($g.Rows | ForEach-Object { $_.Cells[6].Items -join ',' })
        $vista.Valor = @($g.Rows | ForEach-Object { $_.Cells[6].Value })
        $f.Close()
    })
    $reloj.Start()
    $null = Select-ProjectActions $resumen $r @{ api='Nuevos y cambiados aquí'; web='Todo, aunque pise el NAS' }
    Test-Si "opciones: $($vista.Opciones -join ' / ')" ($vista.Opciones[0] -eq 'Omitir,Solo nuevos,Nuevos y cambiados aquí,Todo, aunque pise el NAS,Liberar liderazgo' -or ($vista.Opciones -contains 'Omitir,Ser líder' -and $vista.Opciones[0] -like '*Cambiar hora de fin,Liberar liderazgo'))
    Test-Si 'recuerda lo seguro, no lo que pisa el NAS' ("$($vista.Valor -join '|')" -eq 'Nuevos y cambiados aquí|Omitir|Omitir')
    $texto = Get-ConfirmationText $resumen @{ web='Todo, aunque pise el NAS'; notas='Ser líder' } '2030-05-01 20:00'
    Test-Si "confirmación: $texto" ($texto -match 'se suben: 6' -and $texto -match 'Atención: 3' -and $texto -match 'notas: ser líder hasta 01/05/2030 20:00')
}
"RESULTADO POWERSHELL: $($cuenta.Bien) bien, $($cuenta.Mal) fallos"
exit [int]($cuenta.Mal -gt 0)
