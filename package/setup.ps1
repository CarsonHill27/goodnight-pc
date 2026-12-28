# What "Set up Goodnight PC.cmd" runs. -Helper Yes or No answers its one question beforehand.
param([ValidateSet('Yes', 'No')][string]$Helper)
$ErrorActionPreference = 'Stop'
try {
    if (-not [Environment]::Is64BitOperatingSystem -or $env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { throw 'Goodnight PC needs an Intel or AMD PC with 64-bit Windows.' }
    Write-Host "`nGoodnight PC setup`n"
    if (-not $Helper) {
        Write-Host 'There is an optional helper. It shows the CPU temperature, holds back the CPU and'
        Write-Host 'graphics at night, and controls some Corsair memory lights. It needs administrator'
        Write-Host "rights and the PawnIO hardware driver. Some games' anti-cheat may object to such"
        Write-Host "drivers. Everything else works without it, and you can add it later.`n"
        $Helper = if ((Read-Host 'Add the helper? (y/n)') -match '^\s*y') { 'Yes' } else { 'No' }
    }
    & "$PSScriptRoot\install.ps1"
    if ($Helper -eq 'Yes') {
        Write-Host 'Adding the helper. Windows will ask for permission.'
        & powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\setup-helper.ps1"
        if ($LASTEXITCODE) { Write-Host "`nThe helper wasn't added. Everything else works. Run setup again to retry." }
    }
    Write-Host "`nDone. Look for the sun beside the clock."
}
catch { Write-Host "`nSetup stopped: $_"; exit 1 }
