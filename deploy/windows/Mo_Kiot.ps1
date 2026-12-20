$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "KiotDeployCommon.ps1")

$repoRoot = Get-KiotRepoRoot
$envMap = Read-EnvMap -EnvPath (Join-Path $repoRoot ".env")
$appPort = 8080
if ($envMap.ContainsKey("APP_PORT") -and [int]::TryParse($envMap["APP_PORT"], [ref]$appPort) -eq $false) {
    $appPort = 8080
}

$targetUrl = "http://127.0.0.1:$appPort"

function Open-KiotAppWindow {
    param([string]$Url)
    $browser = Find-BrowserExe
    if ($browser) {
        Start-Process -FilePath $browser -ArgumentList "--app=$Url"
    }
    else {
        Start-Process $Url
    }
}

# Neu he thong da san sang -> mo thang ngay khong hien cua so cho
if (Test-KiotHealth -Port $appPort -TimeoutSec 2) {
    Open-KiotAppWindow -Url $targetUrl
    exit 0
}

# Hien cua so thong bao than thien cho nguoi dung khong ranh IT trong luc Docker dang khoi dong
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$form = New-Object System.Windows.Forms.Form
$form.Text = "Kiot-Lite"
$form.Size = New-Object System.Drawing.Size(380, 130)
$form.StartPosition = "CenterScreen"
$form.FormBorderStyle = "FixedDialog"
$form.ControlBox = $false
$form.TopMost = $true

$label = New-Object System.Windows.Forms.Label
$label.AutoSize = $false
$label.Size = New-Object System.Drawing.Size(340, 60)
$label.Location = New-Object System.Drawing.Point(20, 22)
$label.Font = New-Object System.Drawing.Font("Segoe UI", 10)
$label.Text = "Dang khoi dong phan mem ban hang...`nVui long doi 15 - 45 giay."
$form.Controls.Add($label)
$form.Show()
[System.Windows.Forms.Application]::DoEvents()

try {
    Set-Location $repoRoot
    if (-not (Ensure-DockerReady -TimeoutSeconds 90)) {
        $form.Close()
        [System.Windows.Forms.MessageBox]::Show(
            "Khong khoi dong duoc Docker Desktop. Vui long mo Docker Desktop hoac khoi dong lai may.",
            "Kiot-Lite",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Warning
        ) | Out-Null
        exit 1
    }

    & docker compose up -d --no-build | Out-Null
    $deadline = (Get-Date).AddSeconds(90)
    $ready = $false
    while ((Get-Date) -lt $deadline) {
        [System.Windows.Forms.Application]::DoEvents()
        if (Test-KiotHealth -Port $appPort -TimeoutSec 2) {
            $ready = $true
            break
        }
        Start-Sleep -Seconds 2
    }

    $form.Close()
    if ($ready) {
        Open-KiotAppWindow -Url $targetUrl
    }
    else {
        [System.Windows.Forms.MessageBox]::Show(
            "Phan mem khoi dong qua lau. Hay thu bam lai icon sau 30 giay.",
            "Kiot-Lite",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Warning
        ) | Out-Null
        exit 1
    }
}
catch {
    $form.Close()
    [System.Windows.Forms.MessageBox]::Show(
        "Loi khoi dong: $($_.Exception.Message)",
        "Kiot-Lite",
        [System.Windows.Forms.MessageBoxButtons]::OK,
        [System.Windows.Forms.MessageBoxIcon]::Error
    ) | Out-Null
    exit 1
}
