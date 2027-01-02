# Preferencias de la interfaz. Nunca se usan como autorización para escribir.
function Read-Preferences($path) {
    $prefs = @{ Destino=''; Extracciones=$false; Proyectos=@(); Acciones=@{}; Lideres=@{} }
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { return $prefs }
    try {
        $data = [IO.File]::ReadAllText($path) | ConvertFrom-Json
        if ($data.Version -ne 1 -or $data.Origen -ne $origen -or $data.Sesion -cne $sesion) { return $prefs }
        $prefs.Destino = [string]$data.Destino
        $prefs.Extracciones = $data.Extracciones -eq $true
        $prefs.Proyectos = @($data.Proyectos)
        foreach ($prop in $data.Acciones.PSObject.Properties) {
            if ($prop.Value -eq 'Omitir' -or $acciones.Contains([string]$prop.Value)) {
                $prefs.Acciones[$prop.Name] = $prop.Value
            }
        }
        foreach ($prop in $data.Lideres.PSObject.Properties) { $prefs.Lideres[$prop.Name] = [string]$prop.Value }
    } catch { Add-Notice "No se pudieron leer las preferencias: $_" }
    return $prefs
}

function Save-Preferences($path,$prefs) {
    try {
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        $prefs.Version = 1
        $prefs.Origen = $origen
        $prefs.Sesion = $sesion
        [IO.File]::WriteAllText($path,($prefs | ConvertTo-Json -Depth 4))
    } catch { Add-Notice "No se guardaron las preferencias: $_" }
}

function Start-ProjectScan($available,$path,$root,$exe,$sessionName,$shared) {
    $worker = [powershell]::Create()
    $code = {
        param($available,$Destino,$root,$winscp,$sesion,$progress)
        $ErrorActionPreference = 'Stop'
        . "$root\Sftp.ps1"
        . "$root\Nucleo.ps1"
        . "$root\Copiar.ps1"
        . "$root\Leer-Copia.ps1"
        if (!(Test-NasPath $Destino)) { throw 'Ruta del NAS no válida.' }
        $issues = @{}
        $tree = Get-RemoteTree @() $available $issues
        Get-ProjectRules $available $tree $issues
    }
    $null = $worker.AddScript($code.ToString()).AddArgument($available).AddArgument($path).AddArgument($root).AddArgument($exe).AddArgument($sessionName).AddArgument($shared)
    return @{ Worker=$worker; Handle=$worker.BeginInvoke() }
}

function Select-Projects($available,$prefs,$destination,[bool]$include) {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $form = [Windows.Forms.Form]::new()
    $timer = [Windows.Forms.Timer]::new()
    $state = @{ Job=$null; Ready=$false; Rules=@{} }
    $root = $PSScriptRoot
    function Add-PanelControl($type,$text,$x,$y,$w,$h,$anchor='Top,Left') {
        $control = New-Object "System.Windows.Forms.$type"
        $control.SetBounds($x,$y,$w,$h)
        $control.Anchor = $anchor
        $control.Text = $text
        $form.Controls.Add($control)
        return $control
    }
    try {
        $form.Text = "Copia inteligente   ·   $([Environment]::MachineName)"
        $form.StartPosition = 'CenterScreen'
        $form.Font = [Drawing.Font]::new('Segoe UI',10)
        $form.ClientSize = [Drawing.Size]::new(1080,635)
        $form.MinimumSize = [Drawing.Size]::new(940,510)
        $form.BackColor = [Drawing.Color]::FromArgb(245,248,251)
        $title = Add-PanelControl Label 'Proyectos del NAS' 18 12 355 38
        $title.Font = [Drawing.Font]::new('Segoe UI',16,[Drawing.FontStyle]::Bold)
        $status = Add-PanelControl Label '' 370 16 690 32 'Top,Left,Right'
        $status.TextAlign = 'MiddleRight'
        $bar = Add-PanelControl ProgressBar '' 370 49 690 5 'Top,Left,Right'
        $bar.Visible = $false
        $target = Add-PanelControl TextBox $destination 20 57 893 32 'Top,Left,Right'
        $reload = Add-PanelControl Button 'Actualizar' 926 54 134 34 'Top,Right'
        $filter = Add-PanelControl ComboBox '' 20 103 220 32
        $filter.DropDownStyle = 'DropDownList'
        $filter.Items.AddRange([object[]]@('Todos los proyectos','Puedo subir','Disponible','Bloqueado'))
        $filter.SelectedIndex = 0
        $mark = Add-PanelControl Button 'Marcar visibles' 251 100 145 33
        $clear = Add-PanelControl Button 'Desmarcar todo' 405 100 150 33
        $extras = Add-PanelControl CheckBox 'Incluir extracciones' 820 102 240 30 'Top,Right'
        $extras.Checked = $include
        $grid = Add-PanelControl DataGridView '' 20 147 1040 342 'Top,Bottom,Left,Right'
        $grid.AllowUserToAddRows = $false
        $grid.AllowUserToDeleteRows = $false
        $grid.AllowUserToResizeRows = $false
        $grid.RowHeadersVisible = $false
        $grid.SelectionMode = 'FullRowSelect'
        $grid.MultiSelect = $false
        $grid.BackgroundColor = [Drawing.Color]::White
        $grid.BorderStyle = 'None'
        $grid.CellBorderStyle = 'SingleHorizontal'
        $grid.GridColor = [Drawing.Color]::FromArgb(228,234,240)
        $grid.DefaultCellStyle.SelectionBackColor = [Drawing.Color]::FromArgb(218,237,254)
        $grid.DefaultCellStyle.SelectionForeColor = [Drawing.Color]::Black
        $grid.RowTemplate.Height = 34
        $grid.ColumnHeadersHeight = 36
        $grid.AutoSizeColumnsMode = 'Fill'
        $box = [Windows.Forms.DataGridViewCheckBoxColumn]::new()
        $box.Name = 'Elegir'
        $box.AutoSizeMode = 'None'
        $box.Width = 40
        $null = $grid.Columns.Add($box)
        foreach ($name in 'Proyecto','Estado','Líder NAS','copia.md','Tipo','Sentido') {
            $i = $grid.Columns.Add($name,$name)
            $grid.Columns[$i].ReadOnly = $true
            $grid.Columns[$i].FillWeight = @(0,190,110,145,100,85,110)[$i]
        }
        foreach ($project in $available) {
            $last = if ($destination -ceq $prefs.Destino -and $prefs.Lideres[$project.Name]) { "Anterior: $($prefs.Lideres[$project.Name])" } else { '' }
            $i = $grid.Rows.Add([object[]]@(($project.Name -in $prefs.Proyectos),$project.Name,'Consultando',$last,'','',''))
            $grid.Rows[$i].Tag = $project
        }
        $detail = Add-PanelControl Label '' 20 500 1040 62 'Bottom,Left,Right'
        $detail.BackColor = [Drawing.Color]::White
        $detail.Padding = [Windows.Forms.Padding]::new(9)
        $count = Add-PanelControl Label '' 20 582 480 32 'Bottom,Left'
        $cancel = Add-PanelControl Button 'Cancelar' 729 578 126 38 'Bottom,Right'
        $cancel.DialogResult = 'Cancel'
        $form.CancelButton = $cancel
        $ok = Add-PanelControl Button 'Comparar selección' 865 578 195 38 'Bottom,Right'
        $ok.BackColor = [Drawing.Color]::FromArgb(13,91,130)
        $ok.ForeColor = [Drawing.Color]::White
        $ok.FlatStyle = 'Flat'
        $ok.DialogResult = 'OK'
        $ok.Enabled = $false
        $updateCount = {
            $n = 0
            $hidden = 0
            foreach ($row in $grid.Rows) {
                if ($row.Cells[0].Value) { $n++; if (!$row.Visible) { $hidden++ } }
            }
            $count.Text = "$n seleccionados de $($grid.Rows.Count)   ·   $hidden fuera del filtro"
            $ok.Enabled = $state.Ready -and $n -gt 0
        }
        $showDetail = {
            $detail.Text = 'Selecciona una fila para consultar las reglas del proyecto.'
            if ($state.Ready -and $grid.CurrentRow) {
                $name = $grid.CurrentRow.Tag.Name
                $detail.Text = "$name   ·   $($state.Rules[$name].Info)"
            }
        }
        $applyFilter = {
            $grid.CurrentCell = $null
            foreach ($row in $grid.Rows) {
                $row.Visible = $filter.SelectedIndex -eq 0 -or $row.Cells[2].Value -eq $filter.SelectedItem
            }
            $first = $grid.Rows.GetFirstRow([Windows.Forms.DataGridViewElementStates]::Visible)
            if ($first -ge 0) { $grid.CurrentCell = $grid.Rows[$first].Cells[1] }
            & $updateCount
            & $showDetail
        }
        $grid.Add_SelectionChanged($showDetail)
        $grid.Add_CurrentCellDirtyStateChanged({
            if ($grid.IsCurrentCellDirty) { $null = $grid.CommitEdit([Windows.Forms.DataGridViewDataErrorContexts]::Commit) }
        })
        $grid.Add_CellValueChanged({param($sender,$eventArgs) if ($eventArgs.ColumnIndex -eq 0) { & $updateCount }})
        $filter.Add_SelectedIndexChanged($applyFilter)
        $mark.Add_Click({foreach ($row in $grid.Rows) { if ($row.Visible) { $row.Cells[0].Value = $true } }})
        $clear.Add_Click({foreach ($row in $grid.Rows) { $row.Cells[0].Value = $false }})
        $target.Add_TextChanged({
            $state.Ready = $false
            $filter.SelectedIndex = 0
            $filter.Enabled = $false
            foreach ($row in $grid.Rows) {
                $row.Cells[2].Value = 'Pendiente'
                $row.Cells[2].Style.ForeColor = [Drawing.Color]::Gray
                foreach ($i in 3..6) { $row.Cells[$i].Value = '' }
            }
            $status.Text = 'Pulsa Actualizar para consultar el nuevo destino.'
            & $showDetail
            & $updateCount
        })
        $start = {
            $path = $target.Text.Trim().TrimEnd('/')
            if (!(Test-NasPath $path)) { $status.Text = 'Introduce una ruta absoluta válida del NAS.'; return }
            $state.Ready = $false
            $reload.Enabled = $false
            $filter.Enabled = $false
            $target.ReadOnly = $true
            Set-Progress 'Consultando copia.md en el NAS'
            $status.Text = $progress.Text
            $detail.Text = 'Puedes marcar proyectos mientras se consultan las carpetas principales.'
            & $updateCount
            $state.Job = Start-ProjectScan $available $path $root $winscp $sesion $progress
            $bar.Visible = $true
            $timer.Start()
        }
        $timer.Interval = 180
        $timer.Add_Tick({
            $job = $state.Job
            if (!$job.Handle.IsCompleted) {
                $max = [Math]::Max(1,$progress.Max)
                $bar.Maximum = $max
                $bar.Value = [Math]::Min($max,$progress.Value)
                $status.Text = $progress.Text
                if ($progress.Max) { $status.Text += "   ·   $($progress.Value) de $($progress.Max)" }
                return
            }
            $bar.Visible = $false
            $timer.Stop()
            try {
                $result = $job.Worker.EndInvoke($job.Handle)
                $state.Rules = $result[0]
                $owned = 0
                $free = 0
                foreach ($row in $grid.Rows) {
                    $rule = $state.Rules[$row.Tag.Name]
                    if (!$rule) { throw 'Respuesta incompleta del NAS.' }
                    $cell = $row.Cells[2]
                    if (!$rule.Blocked) {
                        $owned++; $cell.Value = 'Puedo subir'; $cell.Style.ForeColor = [Drawing.Color]::DarkGreen
                    } elseif ($rule.CanClaim) {
                        $free++; $cell.Value = 'Disponible'; $cell.Style.ForeColor = [Drawing.Color]::SteelBlue
                    } else {
                        $cell.Value = 'Bloqueado'; $cell.Style.ForeColor = [Drawing.Color]::Firebrick
                    }
                    $row.Cells[3].Value = $rule.Status
                    $row.Cells[4].Value = $rule.Remote
                    $row.Cells[5].Value = $rule.Tipo
                    $row.Cells[6].Value = $rule.Sentido
                }
                $status.Text = "$owned para subir   ·   $free libres   ·   $($grid.Rows.Count-$owned-$free) bloqueados   ·   $(Get-Date -Format HH:mm:ss)"
                $state.Ready = $true
                $filter.Enabled = $true
                & $applyFilter
            } catch {
                $status.Text = 'No se pudo completar la consulta. Pulsa Actualizar para reintentar.'
                $detail.Text = $_.Exception.Message
            } finally {
                $job.Worker.Dispose()
                $state.Job = $null
                $target.ReadOnly = $false
                $reload.Enabled = $true
            }
        })
        $reload.Add_Click($start)
        $form.Add_Shown($start)
        if ($form.ShowDialog() -ne 'OK' -or !$state.Ready) { return }
        $chosen = @(foreach ($row in $grid.Rows) { if ($row.Cells[0].Value) { $row.Tag } })
        return @{ Projects=$chosen; Destination=$target.Text.Trim().TrimEnd('/'); Include=$extras.Checked; Rules=$state.Rules }
    } finally {
        $timer.Dispose()
        if ($state.Job) { $state.Job.Worker.Dispose() }
        $form.Dispose()
    }
}
