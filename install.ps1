# Clawde installer / updater.
# Downloads the ready-made app from the latest GitHub release (nothing is compiled on your PC)
# and installs it to %LOCALAPPDATA%\Clawde. Re-run it at any time to update; the spider's memory files are kept.
#
#   irm https://raw.githubusercontent.com/BinyaminAli/clawde/main/install.ps1 | iex
#
param(
    [string]$Repo = 'BinyaminAli/clawde',
    [switch]$Startup,        # also start Clawde when you sign in to Windows
    [switch]$NoLaunch,
    [string]$Zip             # install from a local Clawde-win.zip instead of downloading
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$dest = Join-Path $env:LOCALAPPDATA 'Clawde'
$tmp = Join-Path $env:TEMP ('clawde-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmp | Out-Null

$file = Join-Path $tmp 'Clawde-win.zip'
if ($Zip) { Copy-Item $Zip $file }
else {
    Write-Host "Downloading the latest Clawde release from $Repo..."
    Invoke-WebRequest -UseBasicParsing "https://github.com/$Repo/releases/latest/download/Clawde-win.zip" -OutFile $file
}
$pkg = Join-Path $tmp 'pkg'
Expand-Archive $file -DestinationPath $pkg -Force
if (-not (Test-Path (Join-Path $pkg 'Clawde\Clawde.exe'))) { throw 'The download does not contain Clawde\Clawde.exe.' }

Write-Host 'Stopping any running spider...'
Get-Process Clawde, ArenaHub -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 800

# copy the new app over the old one; memory (*.json) and logs already in the install folder are left alone
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item (Join-Path $pkg '*') $dest -Recurse -Force
Set-Content -Path (Join-Path $dest 'repo.txt') -Value $Repo -Encoding ASCII

$exe = Join-Path $dest 'Clawde\Clawde.exe'
Get-ChildItem $dest -Recurse -Include *.exe | Unblock-File -ErrorAction SilentlyContinue
$sh = New-Object -ComObject WScript.Shell
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Clawde.lnk'
$l = $sh.CreateShortcut($menu); $l.TargetPath = $exe; $l.WorkingDirectory = (Split-Path $exe); $l.Description = 'Clawde, a desktop spider'; $l.Save()
$auto = Join-Path ([Environment]::GetFolderPath('Startup')) 'Clawde.lnk'
if ($Startup) { $l = $sh.CreateShortcut($auto); $l.TargetPath = $exe; $l.WorkingDirectory = (Split-Path $exe); $l.Save() }

Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Installed to $dest (Start menu: Clawde)."
if (-not $NoLaunch) { Start-Process $exe -WorkingDirectory (Split-Path $exe) }
