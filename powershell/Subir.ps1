# Copia inteligente para PowerShell: sube proyectos a un NAS por SFTP con las reglas de copia.md.
[CmdletBinding()]
param(
    [string]$Destino,
    [switch]$IncluirExtracciones,
    [switch]$SoloComparar
)

$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Nucleo.ps1"
. "$PSScriptRoot\Copiar.ps1"
. "$PSScriptRoot\Leer-Copia.ps1"
. "$PSScriptRoot\Preferencias.ps1"
. "$PSScriptRoot\Sftp.ps1"
. "$PSScriptRoot\Ventana.ps1"
$programa = "PowerShell $([IO.File]::ReadAllText("$PSScriptRoot\VERSION").Trim())"
$winscp = Join-Path ${env:ProgramFiles(x86)} 'WinSCP\WinSCP.com'
$omitidas = @()
$progress = New-Progress
$done = @()

# La sesión y las rutas son de cada equipo: van en ajustes.json, que no se publica.
function Read-Settings([string]$path) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'Falta ajustes.json. Copia ajustes.ejemplo.json con ese nombre y escribe la sesión de WinSCP y la carpeta del NAS.' }
    try { $data = [IO.File]::ReadAllText($path) | ConvertFrom-Json } catch { throw "ajustes.json no se entiende: $_" }
    if (!$data.Sesion -or $data.Sesion -match '["%\x00-\x1f]') { throw 'ajustes.json: falta «Sesion» o tiene caracteres no válidos.' }
    if ($data.Sesion -match '://|:.*@') { throw 'ajustes.json: «Sesion» es el nombre de una sesión guardada en WinSCP, sin direcciones ni contraseñas.' }
    $folder = if ($data.Carpeta) { [IO.Path]::GetFullPath([Environment]::ExpandEnvironmentVariables($data.Carpeta)).TrimEnd('\') } else { Split-Path -Parent $PSScriptRoot }
    if (!(Test-Path -LiteralPath $folder -PathType Container)) { throw "ajustes.json: no existe la carpeta $folder" }
    return @{ Sesion=$data.Sesion; Destino=[string]$data.Destino; Carpeta=$folder }
}

$accionesReserva = 'Ser líder','Cambiar hora de fin','Liberar liderazgo'

# Columnas del resumen y estado que cuenta cada una.
$columnas = [ordered]@{ Nuevos='Nuevo'; 'Cambiados aquí'='Cambiado aquí'; 'Cambiados en el NAS'='Cambiado en el NAS'; Conflictos='Conflicto'; 'Borrados en el NAS'='Borrado en el NAS' }

function Get-ProjectSummary($projects,$plan,$rules=@{}) {
    foreach ($project in $projects | Sort-Object Name) {
        $item = [ordered]@{ Proyecto=$project.Name; LiderNAS=$rules[$project.Name].Status }
        $rows = @($plan | Where-Object { $_.Archivo.Split('/')[0] -eq $project.Name })
        foreach ($title in $columnas.Keys) { $item[$title] = @($rows | Where-Object Estado -eq $columnas[$title]).Count }
        $item.Total = $rows.Count
        $item.Copia = $rules[$project.Name].Info
        [pscustomobject]$item
    }
}

# Resumen de todo lo que se va a escribir en el NAS. Vacío si no hay nada que aplicar.
function Get-ConfirmationText($summary,$choices,[datetime]$until) {
    $lines = @()
    $total = 0
    $risk = 0
    foreach ($item in $summary) {
        $choice = $choices[$item.Proyecto]
        if ($choice -in $accionesReserva) {
            $lines += "$($item.Proyecto): $($choice.ToLower())$(if ($choice -ne 'Liberar liderazgo') { " hasta $($until.ToString('dd/MM/yyyy HH:mm'))" })"
            continue
        }
        if (!$choice -or !$acciones.Contains($choice)) { continue }
        $parts = @()
        foreach ($title in $columnas.Keys) {
            $n = $item.$title
            if (!$n -or $columnas[$title] -notin $acciones[$choice]) { continue }
            $parts += "$n $($title.ToLower())"
            $total += $n
            if ($title -notin 'Nuevos','Cambiados aquí') { $risk += $n }
        }
        if ($parts.Count) { $lines += "$($item.Proyecto): $($parts -join ', ')" }
    }
    if (!$lines.Count) { return '' }
    # Limitar la altura para que los botones no queden fuera de la pantalla.
    if ($lines.Count -gt 25) { $lines = @($lines[0..23]) + "... y $($lines.Count-24) proyectos más" }
    $text = "Destino: $Destino`r`n`r`n$($lines -join "`r`n")`r`n`r`nArchivos que se suben: $total."
    if ($risk) { $text += "`r`nAtención: $risk pisan cambios del NAS o reponen archivos borrados allí." }
    return "$text`r`nLo que se sustituye se guarda en $versiones.`r`n`r`n¿Aplicar estos cambios?"
}

# $reservation.Hasta: propuesta al abrir y hora elegida al aceptar.
function Select-ProjectActions($summary,$rules,$saved=@{},$reservation=@{ Hasta=Get-DefaultEnd }) {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $form = [Windows.Forms.Form]::new()
    try {
        $form.Text = "Subida por proyecto - $Destino"
        $form.StartPosition = 'CenterScreen'
        $form.ClientSize = [Drawing.Size]::new(1240,460)
        $form.MinimumSize = [Drawing.Size]::new(800,350)
        $form.Font = [Drawing.Font]::new('Segoe UI',10)
        $label = [Windows.Forms.Label]::new()
        $label.Dock = 'Top'
        $label.Height = 64
        $label.Padding = [Windows.Forms.Padding]::new(10)
        $label.Text = "Este PC: $([Environment]::MachineName). Solo el líder puede subir. Cambia las reservas antes de elegir las subidas.`r`nConflicto: distinto en los dos lados, o distinto y sin copia anterior con la que comparar. Lo que se sustituye se guarda en $versiones."
        if ($done.Count) {
            $label.Height = 86
            $label.Text += "`r`nAplicado: $($done -join '   |   ')"
        }
        $grid = [Windows.Forms.DataGridView]::new()
        $grid.Dock = 'Fill'
        $grid.AllowUserToAddRows = $false
        $grid.AllowUserToDeleteRows = $false
        $grid.RowHeadersVisible = $false
        $grid.AutoSizeColumnsMode = 'Fill'
        $grid.ColumnHeadersHeightSizeMode = 'AutoSize'
        $grid.RowTemplate.Height = 32
        $grid.EditMode = 'EditOnEnter'
        foreach ($title in @('Proyecto')+@($columnas.Keys)) {
            $index = $grid.Columns.Add($title,$title)
            $grid.Columns[$index].ReadOnly = $true
        }
        $grid.Columns[0].FillWeight = 230
        $action = [Windows.Forms.DataGridViewComboBoxColumn]::new()
        $action.HeaderText = 'Acción'
        $action.FillWeight = 210
        $null = $action.Items.Add('Omitir')
        $pick = $grid.Columns.Add($action)
        $col = $grid.Columns.Add("Copia","copia.md")
        $grid.Columns[$col].ReadOnly = $true
        $grid.Columns[$col].FillWeight = 190
        $grid.Columns[$col].DefaultCellStyle.WrapMode = "True"
        $leaderCol = $grid.Columns.Add('LiderNAS','Líder en el NAS')
        $grid.Columns[$leaderCol].ReadOnly = $true
        $grid.Columns[$leaderCol].DisplayIndex = 1
        $grid.Columns[$leaderCol].FillWeight = 175
        $grid.Columns[$leaderCol].DefaultCellStyle.WrapMode = "True"
        $grid.AutoSizeRowsMode = "AllCells"
        foreach ($item in $summary) {
            $rule = $rules[$item.Proyecto]
            $index = $grid.Rows.Add([object[]](@($item.Proyecto)+@($columnas.Keys | ForEach-Object { $item.$_ })+@('Omitir',$item.Copia,$item.LiderNAS)))
            $options = $grid.Rows[$index].Cells[$pick].Items
            if ($rule.CanClaim) { $null = $options.Add('Ser líder') }
            if ($rule.CanRelease) {
                if (!$rule.Blocked -and $item.Total) { $options.AddRange([object[]]@($acciones.Keys)) }
                $options.AddRange([object[]]@('Cambiar hora de fin','Liberar liderazgo'))
            }
            $previous = $saved[$item.Proyecto]
            # Lo que puede pisar el NAS se elige cada vez.
            if ($previous -in 'Solo nuevos','Nuevos y cambiados aquí' -and $options.Contains($previous)) {
                $grid.Rows[$index].Cells[$pick].Value = $previous
            }
            if ($options.Count -eq 1) {
                $grid.Rows[$index].ReadOnly = $true
                $grid.Rows[$index].DefaultCellStyle.ForeColor = [Drawing.Color]::Gray
            }
        }
        $when = [Windows.Forms.FlowLayoutPanel]::new()
        $when.Dock = 'Bottom'
        $when.Height = 40
        $when.Padding = [Windows.Forms.Padding]::new(6,4,0,0)
        $caption = [Windows.Forms.Label]::new()
        $caption.Text = 'Las reservas que pongas o cambies ahora acaban el:'
        $caption.AutoSize = $true
        $caption.Margin = [Windows.Forms.Padding]::new(3,6,3,0)
        $picker = [Windows.Forms.DateTimePicker]::new()
        $picker.Format = 'Custom'
        $picker.CustomFormat = 'dd/MM/yyyy  HH:mm'
        $picker.Width = 180
        $picker.Value = $reservation.Hasta
        $when.Controls.AddRange([Windows.Forms.Control[]]@($caption,$picker))
        $buttons = [Windows.Forms.FlowLayoutPanel]::new()
        $buttons.Dock = 'Bottom'
        $buttons.Height = 46
        $buttons.FlowDirection = 'RightToLeft'
        foreach ($caption in 'Cancelar','Aplicar acciones') {
            $button = [Windows.Forms.Button]::new()
            $button.Text = $caption
            $button.AutoSize = $true
            $button.DialogResult = if ($caption -eq 'Cancelar') { 'Cancel' } else { 'OK' }
            $buttons.Controls.Add($button)
        }
        if ($progress.Notices.Count) {
            $notices = [Windows.Forms.Button]::new()
            $notices.Text = "Ver avisos ($($progress.Notices.Count))"
            $notices.AutoSize = $true
            $notices.Add_Click({ Show-Notices $form })
            $buttons.Controls.Add($notices)
        }
        $form.Add_Shown({ $form.Activate() })
        $form.CancelButton = $buttons.Controls[0]
        $form.Controls.AddRange([Windows.Forms.Control[]]@($grid,$label,$when,$buttons))
        # Unica confirmacion. Responder No devuelve a la ventana con las acciones intactas.
        $state = @{ Choices=@{} }
        $form.Add_FormClosing({
            param($sender,$eventArgs)
            if ($form.DialogResult -ne 'OK') { return }
            $eventArgs.Cancel = $true
            if (!$grid.EndEdit()) { return }
            $choices = @{}
            foreach ($row in $grid.Rows) { $choices[$row.Cells[0].Value] = $row.Cells[$pick].Value }
            $until = $picker.Value.AddSeconds(-$picker.Value.Second)
            if (@($choices.Values | Where-Object { $_ -in 'Ser líder','Cambiar hora de fin' }).Count -and $until -le (Get-Date)) {
                $null = [Windows.Forms.MessageBox]::Show($form,'La hora de fin de la reserva ya ha pasado. Elige otra.',$form.Text)
                return
            }
            $text = Get-ConfirmationText $summary $choices $until
            if ($text) {
                $icon = if ($text -match 'Atención:') { 'Warning' } else { 'Question' }
                $answer = [Windows.Forms.MessageBox]::Show($form,$text,'Confirmar cambios en el NAS','YesNo',$icon,'Button2')
                if ($answer -ne 'Yes') { return }
            }
            $state.Choices = $choices
            $reservation.Hasta = $until
            $eventArgs.Cancel = $false
        })
        if ($form.ShowDialog() -ne 'OK') { return @{} }
        return $state.Choices
    } finally { $form.Dispose() }
}

try {
    if (!(Test-Path -LiteralPath $winscp -PathType Leaf)) { throw "No se encuentra $winscp" }
    $settings = Read-Settings "$PSScriptRoot\ajustes.json"
    $origen = $settings.Carpeta
    $sesion = '"{0}"' -f $settings.Sesion
    if (!$PSBoundParameters.ContainsKey('Destino')) { $Destino = $settings.Destino }
    $datos = Join-Path $env:LOCALAPPDATA 'CopiaInteligente-PowerShell'
    $prefsPath = Join-Path $datos 'preferencias.json'
    $prefs = Read-Preferences $prefsPath
    if (!$PSBoundParameters.ContainsKey('Destino') -and $prefs.Destino) { $Destino = $prefs.Destino }
    if (!$PSBoundParameters.ContainsKey('IncluirExtracciones')) { $IncluirExtracciones = $prefs.Extracciones }
    $available = @(Get-ChildItem -LiteralPath $origen -Directory |
        Where-Object { !$_.LinkType -and !(Test-ExcludedFolder $_.Name) -and $_.Name -notmatch '[%\[\]\x00-\x1f]|^[_.]' } |
        Sort-Object Name | Select-Object Name,FullName)
    $inputOptions = Select-Projects $available $prefs $Destino $IncluirExtracciones
    if (!$inputOptions) { return }
    $Destino = $inputOptions.Destination
    if (!$inputOptions.Include) { $omitidas += 'extracciones' }
    $projects = @($inputOptions.Projects | Where-Object { $_.Name -notin $omitidas })
    if (!$projects.Count) { Show-Message 'No hay proyectos seleccionados para comparar.'; return }
    if (!(Test-NasPath $Destino) -or $origen -match '[%\[\]]') {
        throw 'Revisa las rutas. Usa una carpeta absoluta del NAS sin comodines ni variables.'
    }


    if ($prefs.Destino -cne $Destino) { $prefs.Acciones = @{}; $prefs.Lideres = @{} }
    $prefs.Destino = $Destino
    $prefs.Extracciones = $inputOptions.Include
    $prefs.Proyectos = @($projects | ForEach-Object { $_.Name })
    $rules = $inputOptions.Rules
    foreach ($key in $rules.Keys) { $prefs.Lideres[$key] = $rules[$key].Status }
    do {
        Start-ProgressWindow $true
        if (!$rules) {
            $roots = Get-RemoteTree @() $projects
            $rules = Get-ProjectRules $projects $roots
        }
        foreach ($project in $projects) {
            $rule = $rules[$project.Name]
            $prefs.Lideres[$project.Name] = $rule.Status
            if ($rule.Blocked) { $prefs.Acciones.Remove($project.Name) }
        }
        Save-Preferences $prefsPath $prefs
        Set-Progress 'Leyendo archivos locales' $projects.Count
        $files = @(foreach ($project in $projects) {
            if (!$rules[$project.Name].Blocked) { Get-LocalFiles $project $rules[$project.Name] }
            $progress.Value++
        })
        $tree = if ($files.Count) { Get-RemoteTree $files } else { @{} }
        $states = @{}
        foreach ($project in $projects) { $states[$project.Name] = Read-State (Get-StatePath $datos $project.Name) }
        Assert-NotCancelled
        Set-Progress 'Comparando archivos'
        $plan = @(Get-Comparison $files $tree $states)
        foreach ($project in $projects) { if ($states[$project.Name].Count) { Save-State (Get-StatePath $datos $project.Name) $states[$project.Name] } }
        $summary = @(Get-ProjectSummary $projects $plan $rules)
        Assert-NotCancelled
        Stop-ProgressWindow
        if ($SoloComparar) {
            $summary | Out-GridView -Title 'Solo consulta por proyecto. No se subira nada.' -Wait
            return
        }
        $reservation = @{ Hasta=Get-DefaultEnd }
        $choices = Select-ProjectActions $summary $rules $prefs.Acciones $reservation
        if (!$choices.Count) { return }
        foreach ($item in $summary) {
            $choice = $choices[$item.Proyecto]
            if ($item.Total -and ($choice -eq 'Omitir' -or ($choice -and $acciones.Contains($choice)))) {
                $prefs.Acciones[$item.Proyecto] = $choice
            }
        }
        Save-Preferences $prefsPath $prefs
        $changes = @($projects | Where-Object { $choices[$_.Name] -in $accionesReserva })
        $selection = @(Select-UploadPlan $plan $choices)
        if (!$changes.Count -and !$selection.Count) { Show-Message 'No se ha seleccionado nada para aplicar.'; return }
        # Todo lo elegido ya se ha confirmado en la ventana.
        Start-ProgressWindow $false
        if ($selection.Count) { $done += Invoke-Upload $selection $projects $rules $plan $states $datos }
        foreach ($project in $changes) {
            $done += Set-NasLeader $project $rules[$project.Name] ($choices[$project.Name] -eq 'Liberar liderazgo') $reservation.Hasta
        }
        $rules = $null
        Stop-ProgressWindow
    } while ($changes.Count)
    if ($progress.Notices.Count) { $done += @('','Avisos:')+@($progress.Notices | Select-Object -First 10) }
    Show-Message ($done -join "`r`n")
} catch {
    Stop-ProgressWindow
    # PowerShell envuelve la excepción si se cancela con WinSCP en marcha.
    if ($progress.Cancel) { exit 0 }
    $text = $_.Exception.Message
    if ($done.Count) { $text += "`r`n`r`nYa aplicado:`r`n$($done -join "`r`n")" }
    Show-Message $text 'Error'
    exit 2
} finally { Stop-ProgressWindow }
