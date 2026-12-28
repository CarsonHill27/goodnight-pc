# Setup of the admin helper: CPU temperature, overnight CPU and graphics limits, memory lights.
# Run it normally. It gets the files ready as you, then Windows asks once for permission for the rest.
# -RetireGigabyte also stops GIGABYTE Control Center from starting, because it paints the same lights. It stays installed.
param([string]$Files, [string]$User, [switch]$Remove, [switch]$RetireGigabyte)
$ErrorActionPreference = 'Stop'
$name = 'GoodnightPC.Helper'
$notes = 'HKLM:\SOFTWARE\GoodnightPC'
$home_ = Join-Path $env:ProgramFiles 'GoodnightPC'   # only admins can change files here, which is what keeps this safe
$log = Join-Path $env:TEMP 'GoodnightPC-setup.log'
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole('Administrators')

if (-not $admin) {
    $extra = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden', '-File', "`"$PSCommandPath`"")
    if ($Remove) { $extra += '-Remove' }
    else {
        $out = "$PSScriptRoot\helper"
        if (-not (Test-Path "$out\GoodnightHelper.exe")) {
            $out = Join-Path $env:TEMP 'GoodnightHelper-build'
            Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
            dotnet publish "$PSScriptRoot\src\Helper" -c Release -o $out --nologo -v q
            if ($LASTEXITCODE) { throw 'The build failed.' }
        }
        if ($RetireGigabyte) { $extra += '-RetireGigabyte' }
        $extra += '-Files', "`"$out`"", '-User', [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    }
    Remove-Item $log -ErrorAction SilentlyContinue
    $p = Start-Process powershell.exe -Verb RunAs -ArgumentList $extra -PassThru -Wait
    if (Test-Path $log) { Get-Content $log }
    exit $p.ExitCode
}

function Write-Step($text) { "$(Get-Date -Format HH:mm:ss) $text" | Out-File $log -Append -Encoding utf8 }
try {
    if (Get-Service $name -ErrorAction SilentlyContinue) { Stop-Service $name -Force; Write-Step 'old helper stopped' }
    if ($Remove) {
        sc.exe delete $name | Out-Null
        Remove-Item $home_ -Recurse -Force -ErrorAction SilentlyContinue
        if ((Get-ItemProperty $notes -ErrorAction SilentlyContinue).GigabyteRetired -and (Get-ScheduledTask GCC -ErrorAction SilentlyContinue)) {
            Enable-ScheduledTask GCC | Out-Null; Start-ScheduledTask GCC
            Write-Step 'GIGABYTE Control Center is back'
        }
        Remove-Item $notes -Recurse -Force -ErrorAction SilentlyContinue
        Write-Step 'helper removed (the PawnIO driver is separate, remove it in Windows settings)'
        exit 0
    }
    if ($User -notmatch '^S-1-5-21-[\d-]+$') { throw 'No user was given.' }

    if (Test-Path "$env:ProgramFiles\PawnIO") { Write-Step 'PawnIO driver already there' }
    elseif (-not (Get-Command winget -ErrorAction SilentlyContinue)) { Write-Step "PawnIO driver not installed: Windows' app installer is missing. The CPU temperature stays empty without it" }
    else {
        winget install --id namazso.PawnIO --exact --version 2.2.0 --source winget --silent --accept-package-agreements --accept-source-agreements --disable-interactivity | Out-Null
        Write-Step "PawnIO driver install finished with code $LASTEXITCODE"
    }

    New-Item -ItemType Directory -Force $home_ | Out-Null
    for ($i = 0; Get-Process GoodnightHelper -ErrorAction SilentlyContinue; $i++) { if ($i -gt 20) { throw 'The old helper is still running.' }; Start-Sleep -Milliseconds 250 }
    Remove-Item "$home_\*" -Recurse -Force
    Copy-Item "$Files\*" $home_ -Recurse -Force
    Write-Step "files copied to $home_"

    $run = "`"$home_\GoodnightHelper.exe`" $User"
    if (Get-Service $name -ErrorAction SilentlyContinue) { sc.exe config $name binPath= $run.Replace('"', '\"') start= auto | Out-Null }
    else { New-Service -Name $name -BinaryPathName $run -DisplayName 'Goodnight PC helper' -Description 'Reads the CPU temperature and applies Goodnight PC''s overnight limits.' -StartupType Automatic | Out-Null }
    sc.exe failure $name reset= 86400 actions= restart/5000/restart/5000/restart/60000 | Out-Null
    Start-Service $name
    Write-Step "helper is $((Get-Service $name).Status)"

    if ($RetireGigabyte) { # -Remove turns it back on
        if (Get-ScheduledTask GCC -ErrorAction SilentlyContinue) { Disable-ScheduledTask GCC | Out-Null }
        Get-Process GCC -ErrorAction SilentlyContinue | Stop-Process -Force
        if (-not (Test-Path $notes)) { New-Item $notes -Force | Out-Null }
        Set-ItemProperty $notes GigabyteRetired 1 -Type DWord
        Write-Step 'GIGABYTE Control Center closed, and no longer starts with Windows'
    }
    exit 0
}
catch { Write-Step "FAILED: $_"; exit 1 }
