# Removes Goodnight PC for this user. Windows' list of installed apps runs this too.
$ErrorActionPreference = 'Stop'
$app = Join-Path $env:LOCALAPPDATA 'Programs\GoodnightPC'
$data = Join-Path $env:LOCALAPPDATA 'GoodnightPC'
$exe = Join-Path $app 'GoodnightPC.exe'
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
try {
    $settings = if (Test-Path "$data\settings.json") { Get-Content "$data\settings.json" -Raw -Encoding UTF8 | ConvertFrom-Json }
    if ($settings.Night) { throw 'Night settings are on. Press Good morning in Goodnight PC first, so everything comes back, then try again.' }

    if (Get-Process GoodnightPC -ErrorAction SilentlyContinue) {
        if (Test-Path $exe) { Start-Process $exe '--quit' -Wait }
        for ($i = 0; $i -lt 40 -and (Get-Process GoodnightPC -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }
        if (Get-Process GoodnightPC -ErrorAction SilentlyContinue) { throw "Goodnight PC didn't close. Quit it with a right-click on its icon beside the clock, then try again." }
    }
    if (Get-Service 'GoodnightPC.Helper' -ErrorAction SilentlyContinue) {
        Write-Host 'Removing the helper. Windows will ask for permission.'
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\setup-helper.ps1" -Remove
        if ($LASTEXITCODE) { throw "The helper wasn't removed." }
    }
    Remove-ItemProperty $run GoodnightPC -ErrorAction SilentlyContinue
    if ($settings.CamStartup) { Set-ItemProperty $run 'NZXT.CAM' $settings.CamStartup } # NZXT CAM looks after the cooler again
    foreach ($place in 'Desktop', 'Programs') { Remove-Item (Join-Path ([Environment]::GetFolderPath($place)) 'Goodnight PC.lnk') -ErrorAction SilentlyContinue }
    Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GoodnightPC' -Recurse -ErrorAction SilentlyContinue
    if (Test-Path $app) { Remove-Item $app -Recurse -Force }
    if (Test-Path $data) { # only what the app wrote there
        Remove-Item "$data\settings.json", "$data\settings.json.tmp", "$data\goodnight.log*", "$data\closed-on-purpose" -ErrorAction SilentlyContinue
        if (-not (Get-ChildItem $data -Force)) { Remove-Item $data }
    }
    Write-Host 'Goodnight PC is gone. OpenRGB and the PawnIO driver are separate; Windows settings can remove them.'
    if ($settings.HasCooler) { Write-Host 'Your fans stay at 70% until NZXT CAM or a restart changes them.' }
}
catch { Write-Host "Not removed: $_"; $failed = $true }
Read-Host 'Press Enter to close'
if ($failed) { exit 1 }
