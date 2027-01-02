# Progreso y mensajes en ventana. El trabajo sigue en el hilo principal y la
# ventana vive en otro runspace, por lo que no se bloquea mientras actua WinSCP.
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

function Start-ProgressWindow([bool]$canCancel) {
    Stop-ProgressWindow
    $progress.Close = $false
    $progress.Cancel = $false
    $progress.CanCancel = $canCancel
    Set-Progress 'Preparando...'
    $space = [runspacefactory]::CreateRunspace()
    $space.ApartmentState = 'STA'
    $space.Open()
    $worker = [powershell]::Create()
    $worker.Runspace = $space
    $code = {
        param($progress)
        Add-Type -AssemblyName System.Windows.Forms
        Add-Type -AssemblyName System.Drawing
        $form = [Windows.Forms.Form]::new()
        $form.Text = 'Copia inteligente'
        $form.StartPosition = 'CenterScreen'
        $form.FormBorderStyle = 'FixedSingle'
        $form.MaximizeBox = $false
        $form.ClientSize = [Drawing.Size]::new(620,150)
        $form.Font = [Drawing.Font]::new('Segoe UI',10)
        $text = [Windows.Forms.Label]::new()
        $text.SetBounds(16,14,588,24)
        $bar = [Windows.Forms.ProgressBar]::new()
        $bar.SetBounds(16,44,588,20)
        $detail = [Windows.Forms.Label]::new()
        $detail.SetBounds(16,72,588,24)
        $detail.AutoEllipsis = $true
        $detail.UseMnemonic = $false
        $detail.ForeColor = [Drawing.Color]::DimGray
        $cancel = [Windows.Forms.Button]::new()
        $cancel.Text = 'Cancelar'
        $cancel.SetBounds(494,106,110,32)
        $cancel.Visible = $progress.CanCancel
        $cancel.Add_Click({ $progress.Cancel = $true })
        $form.Controls.AddRange([Windows.Forms.Control[]]@($text,$bar,$detail,$cancel))
        # Cerrar equivale a cancelar. Durante la escritura no se interrumpe.
        $form.Add_FormClosing({
            param($sender,$eventArgs)
            if ($progress.Close) { return }
            $eventArgs.Cancel = $true
            if ($progress.CanCancel) { $progress.Cancel = $true }
        })
        $timer = [Windows.Forms.Timer]::new()
        $timer.Interval = 100
        $timer.Add_Tick({
            if ($progress.Close) { $timer.Stop(); $form.Close(); return }
            $max = [Math]::Max(1,$progress.Max)
            $bar.Maximum = $max
            $bar.Value = [Math]::Min($max,$progress.Value)
            $text.Text = $progress.Text
            if ($progress.Max) { $text.Text += "   ·   $($progress.Value) de $($progress.Max)" }
            if ($progress.Cancel) { $text.Text = 'Cancelando...'; $cancel.Enabled = $false }
            $detail.Text = $progress.Detail
        })
        $form.Add_Shown({ $form.Activate(); $timer.Start() })
        try { $null = $form.ShowDialog() } finally { $timer.Dispose(); $form.Dispose() }
    }
    $null = $worker.AddScript($code.ToString()).AddArgument($progress)
    $progress.Window = @{ Worker=$worker; Space=$space; Handle=$worker.BeginInvoke() }
}

function Stop-ProgressWindow {
    $window = $progress.Window
    if (!$window) { return }
    $progress.Window = $null
    $progress.Close = $true
    $progress.CanCancel = $false
    try { $null = $window.Worker.EndInvoke($window.Handle) } catch {}
    $window.Worker.Dispose()
    $window.Space.Dispose()
}

function Show-Message([string]$text,[string]$icon='Information') {
    $owner = [Windows.Forms.Form]::new()
    try {
        $owner.TopMost = $true
        $null = [Windows.Forms.MessageBox]::Show($owner,$text,'Copia inteligente','OK',$icon)
    } finally { $owner.Dispose() }
}

function Show-Notices($owner) {
    $form = [Windows.Forms.Form]::new()
    try {
        $form.Text = 'Archivos omitidos y avisos'
        $form.StartPosition = 'CenterParent'
        $form.ClientSize = [Drawing.Size]::new(800,340)
        $form.Font = [Drawing.Font]::new('Segoe UI',10)
        $box = [Windows.Forms.TextBox]::new()
        $box.Multiline = $true
        $box.ReadOnly = $true
        $box.ScrollBars = 'Both'
        $box.WordWrap = $false
        $box.Dock = 'Fill'
        $box.Text = $progress.Notices -join "`r`n"
        $box.Select(0,0)
        $form.Controls.Add($box)
        $null = $form.ShowDialog($owner)
    } finally { $form.Dispose() }
}
