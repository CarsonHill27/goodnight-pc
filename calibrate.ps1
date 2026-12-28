# Measures how slow the fans and pump can safely go. Takes about 20 minutes and puts the CPU under low-priority load.
# Goodnight PC is closed meanwhile and always started again at the end.
param([string]$Log = (Join-Path $env:TEMP 'GoodnightPC-calibration.txt'))
$exe = Join-Path $env:LOCALAPPDATA 'Programs\GoodnightPC\GoodnightPC.exe'
try {
    New-Item -ItemType File -Force "$env:LOCALAPPDATA\GoodnightPC\closed-on-purpose" | Out-Null
    Get-Process GoodnightPC -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep 1
    $env:GOODNIGHT_CALIBRATE = $Log
    dotnet test "$PSScriptRoot\tests\Goodnight.Tests" --no-build --nologo -v q --filter Calibration
}
finally {
    $link = Join-Path ([IO.Path]::GetTempPath()) 'Goodnight PC start.lnk'
    $s = (New-Object -ComObject WScript.Shell).CreateShortcut($link)
    $s.TargetPath = $exe; $s.Arguments = '--background'; $s.WorkingDirectory = Split-Path $exe; $s.Save()
    explorer.exe $link
}
