# Installs Goodnight PC for this user, with a desktop icon. Uses the ready-made copy beside this script, or builds one.
param([switch]$TakeOver)
$ErrorActionPreference = 'Stop'
$app = Join-Path $env:LOCALAPPDATA 'Programs\GoodnightPC'
$exe = Join-Path $app 'GoodnightPC.exe'
$out = Join-Path ([IO.Path]::GetTempPath()) 'GoodnightPC-build'
if (Test-Path "$PSScriptRoot\app\GoodnightPC.exe") { $out = "$PSScriptRoot\app" }
else {
    dotnet publish "$PSScriptRoot\src\Goodnight" -c Release -o $out --nologo -v q
    if ($LASTEXITCODE) { throw 'The build failed.' }
}
# Ask a running copy to close, which also hands the fans over. One that doesn't is closed without its crash guard restarting it.
$running = [bool](Get-Process GoodnightPC -ErrorAction SilentlyContinue)
if ($running) {
    Start-Process "$out\GoodnightPC.exe" '--quit' -Wait
    for ($i = 0; $i -lt 32 -and (Get-Process GoodnightPC -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }
}
if (Get-Process GoodnightPC -ErrorAction SilentlyContinue) {
    New-Item -ItemType File -Force "$env:LOCALAPPDATA\GoodnightPC\closed-on-purpose" | Out-Null
    Get-Process GoodnightPC -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep 1
}
New-Item -ItemType Directory -Force $app | Out-Null
Copy-Item "$out\GoodnightPC.exe" $exe -Force
Copy-Item "$PSScriptRoot\uninstall.ps1", "$PSScriptRoot\setup-helper.ps1" $app -Force
Unblock-File "$app\*" # it was your choice to run setup, so Windows needn't ask again for the app itself
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GoodnightPC'
New-Item $entry -Force | Out-Null
$details = @{ DisplayName = 'Goodnight PC'; DisplayIcon = $exe; DisplayVersion = (Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0]; InstallLocation = $app
    UninstallString = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$app\uninstall.ps1`"" }
foreach ($d in $details.GetEnumerator()) { Set-ItemProperty $entry $d.Key $d.Value }
foreach ($d in 'NoModify', 'NoRepair') { Set-ItemProperty $entry $d 1 -Type DWord }
$shell = New-Object -ComObject WScript.Shell
$places = @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))
foreach ($place in $places) {
    $s = $shell.CreateShortcut((Join-Path $place 'Goodnight PC.lnk'))
    $s.TargetPath = $exe; $s.Arguments = ''; $s.WorkingDirectory = $app; $s.IconLocation = "$exe,0"
    $s.Description = 'Make the PC dark and quiet for the night'; $s.Save()
}
# Explorer starts it, so it doesn't depend on this window staying open.
$start = $exe
if ($TakeOver -or $running) { # an update goes straight back to the icon by the clock
    $start = Join-Path ([IO.Path]::GetTempPath()) 'Goodnight PC start.lnk'
    $s = $shell.CreateShortcut($start); $s.TargetPath = $exe; $s.Arguments = if ($TakeOver) { '--take-over' } else { '--background' }; $s.WorkingDirectory = $app; $s.Save()
}
explorer.exe $start
"Installed $exe"
