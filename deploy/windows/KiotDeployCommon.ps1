# Shared helpers for kiot-lite Windows deployment scripts (PowerShell 5.1+ compatible)

function Get-KiotRepoRoot {
    return (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
}

function Read-EnvMap {
    param([string]$EnvPath)
    $map = @{}
    if (-not (Test-Path $EnvPath)) {
        return $map
    }
    foreach ($line in Get-Content -Path $EnvPath -Encoding UTF8) {
        $trimmed = $line.Trim()
        if ([string]::IsNullOrWhiteSpace($trimmed) -or $trimmed.StartsWith('#')) {
            continue
        }
        $idx = $trimmed.IndexOf('=')
        if ($idx -lt 1) {
            continue
        }
        $k = $trimmed.Substring(0, $idx).Trim()
        $v = $trimmed.Substring($idx + 1).Trim()
        if (($v.StartsWith('"') -and $v.EndsWith('"')) -or ($v.StartsWith("'") -and $v.EndsWith("'"))) {
            if ($v.Length -ge 2) {
                $v = $v.Substring(1, $v.Length - 2)
            }
        }
        $map[$k] = $v
    }
    return $map
}

function New-RandomAlphanumericSecret {
    param([int]$Length = 32)
    $chars = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"
    $bytes = New-Object byte[] $Length
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
    }
    finally {
        $rng.Dispose()
    }
    $sb = New-Object System.Text.StringBuilder $Length
    foreach ($b in $bytes) {
        [void]$sb.Append($chars[$b % $chars.Length])
    }
    return $sb.ToString()
}

function Test-DockerDaemon {
    try {
        $null = & docker info 2>&1
        return ($LASTEXITCODE -eq 0)
    }
    catch {
        return $false
    }
}

function Ensure-DockerReady {
    param([int]$TimeoutSeconds = 90)
    if (Test-DockerDaemon) {
        return $true
    }

    $dockerDesktop = Join-Path $env:ProgramFiles "Docker\Docker\Docker Desktop.exe"
    if (-not (Test-Path $dockerDesktop)) {
        throw "Khong tim thay Docker Desktop. Vui long cai dat Docker Desktop for Windows truoc."
    }

    Start-Process -FilePath $dockerDesktop | Out-Null
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 3
        if (Test-DockerDaemon) {
            return $true
        }
    }
    return $false
}

function Test-KiotHealth {
    param(
        [int]$Port = 8080,
        [int]$TimeoutSec = 2
    )
    try {
        $resp = Invoke-WebRequest -Uri "http://127.0.0.1:$Port/health" -UseBasicParsing -TimeoutSec $TimeoutSec
        return ($resp.StatusCode -eq 200)
    }
    catch {
        return $false
    }
}

function Wait-KiotHealth {
    param(
        [int]$Port = 8080,
        [int]$TimeoutSeconds = 120
    )
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if (Test-KiotHealth -Port $Port -TimeoutSec 3) {
            return $true
        }
        Start-Sleep -Seconds 2
    }
    return $false
}

function Find-BrowserExe {
    $candidates = @(
        (Join-Path ${env:ProgramFiles(x86)} "Microsoft\Edge\Application\msedge.exe"),
        (Join-Path $env:ProgramFiles "Microsoft\Edge\Application\msedge.exe"),
        (Join-Path $env:ProgramFiles "Google\Chrome\Application\chrome.exe"),
        (Join-Path ${env:ProgramFiles(x86)} "Google\Chrome\Application\chrome.exe"),
        (Join-Path $env:LocalAppData "Google\Chrome\Application\chrome.exe")
    )
    foreach ($p in $candidates) {
        if (-not [string]::IsNullOrWhiteSpace($p) -and (Test-Path $p)) {
            return $p
        }
    }
    return $null
}

function Find-TailscaleExe {
    $cmd = Get-Command tailscale -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }
    $defaultPath = Join-Path $env:ProgramFiles "Tailscale\tailscale.exe"
    if (Test-Path $defaultPath) {
        return $defaultPath
    }
    return $null
}

function Resolve-GoogleDriveBackupDir {
    param([string]$ConfiguredDir)
    if (-not [string]::IsNullOrWhiteSpace($ConfiguredDir)) {
        return $ConfiguredDir
    }

    $driveCandidates = @()
    foreach ($drive in (Get-PSDrive -PSProvider FileSystem -ErrorAction SilentlyContinue)) {
        if ($drive.Root -match '^[D-Z]:\\$') {
            $driveCandidates += (Join-Path $drive.Root "My Drive")
            $driveCandidates += (Join-Path $drive.Root ("Drive c" + [char]0x1EE7 + "a t" + [char]0x00F4 + "i"))
        }
    }
    $driveCandidates += (Join-Path $env:USERPROFILE "Google Drive\My Drive")
    $driveCandidates += (Join-Path $env:USERPROFILE "My Drive")

    foreach ($root in $driveCandidates) {
        if (Test-Path $root) {
            return (Join-Path $root "KiotLite_Backups")
        }
    }
    return $null
}
