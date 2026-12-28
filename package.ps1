# Makes the zip to give to other people: dist\Goodnight PC.zip. It needs nothing installed on their PC.
$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'
$work = Join-Path ([IO.Path]::GetTempPath()) 'GoodnightPC-package' # not in the project, which may be a synced folder
$top = Join-Path $work 'Goodnight PC'
$files = Join-Path $top 'files'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory -Force $files, $dist | Out-Null
dotnet publish "$PSScriptRoot\src\Goodnight" -c Release -o "$files\app" --self-contained true --nologo -v q
if ($LASTEXITCODE) { throw 'The app build failed.' }
# Not one single file: that would unpack parts of itself into a folder other programs can write to, and the helper runs as Windows itself.
dotnet publish "$PSScriptRoot\src\Helper" -c Release -o "$files\helper" --self-contained true --nologo -v q
if ($LASTEXITCODE) { throw 'The helper build failed.' }
Copy-Item "$PSScriptRoot\install.ps1", "$PSScriptRoot\setup-helper.ps1", "$PSScriptRoot\uninstall.ps1", "$PSScriptRoot\package\setup.ps1" $files
Copy-Item "$PSScriptRoot\package\licences" $files -Recurse
Copy-Item "$PSScriptRoot\package\Set up Goodnight PC.cmd", "$PSScriptRoot\package\README.txt" $top
Copy-Item "$PSScriptRoot\LICENSE" "$top\LICENSE.txt"
# Nothing about the PC it was built on may travel along..
$inside = Get-ChildItem "$PSScriptRoot\src\Goodnight\obj\Release" -Recurse -Filter GoodnightPC.dll
if (-not $inside) { throw 'The app itself is missing, so it could not be checked.' }
$private = @($env:USERNAME, $env:COMPUTERNAME) + @(git -C $PSScriptRoot config user.name; git -C $PSScriptRoot config user.email) | Where-Object { $_ -and $_.Length -gt 3 }
foreach ($file in @(Get-ChildItem $top -Recurse -File) + $inside) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    foreach ($text in [Text.Encoding]::UTF8.GetString($bytes), [Text.Encoding]::Unicode.GetString($bytes)) {
        foreach ($p in $private) { if ($text.IndexOf($p, [StringComparison]::OrdinalIgnoreCase) -ge 0) { throw "$($file.Name) contains private text ('$p')." } }
    }
}
Compress-Archive $top "$dist\Goodnight PC.zip" -Force
"{0:N0} MB: {1}" -f ((Get-Item "$dist\Goodnight PC.zip").Length / 1MB), "$dist\Goodnight PC.zip"
