# Clawde installer / updater.
# Downloads the latest source from GitHub, compiles it with the C# compiler that ships with Windows (.NET Framework 4),
# and installs it to %LOCALAPPDATA%\Clawde. Re-run it at any time to update; the spider's memory files are kept.
#
#   irm https://raw.githubusercontent.com/BinyaminAli/clawde/main/install.ps1 | iex
#
param(
    [string]$Repo = 'BinyaminAli/clawde',
    [string]$Branch = 'main',
    [switch]$Startup,        # also start Clawde when you sign in to Windows
    [switch]$NoLaunch,
    [string]$SourceZip       # install from a local source zip instead of downloading (testing)
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$dest = Join-Path $env:LOCALAPPDATA 'Clawde'
$tmp = Join-Path $env:TEMP ('clawde-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmp | Out-Null

$zip = Join-Path $tmp 'src.zip'
if ($SourceZip) { Copy-Item $SourceZip $zip }
else {
    Write-Host "Downloading $Repo ($Branch)..."
    Invoke-WebRequest -UseBasicParsing "https://github.com/$Repo/archive/refs/heads/$Branch.zip" -OutFile $zip
}
Expand-Archive $zip -DestinationPath $tmp -Force
$src = Get-ChildItem $tmp -Directory | Select-Object -First 1

Write-Host 'Stopping any running spider...'
Get-Process Clawde, ArenaHub -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 800

New-Item -ItemType Directory -Force $dest | Out-Null
foreach ($d in 'Arena', 'Clawde') {
    New-Item -ItemType Directory -Force (Join-Path $dest $d) | Out-Null
    # copy source over the old copy; memory (*.json) and logs already in the install folder are left alone
    Copy-Item (Join-Path $src.FullName "$d\*") (Join-Path $dest $d) -Recurse -Force
}
foreach ($f in 'install.ps1', 'update.ps1', 'README.md') {
    $p = Join-Path $src.FullName $f
    if (Test-Path $p) { Copy-Item $p $dest -Force }
}
Set-Content -Path (Join-Path $dest 'repo.txt') -Value "$Repo`n$Branch" -Encoding ASCII

Write-Host 'Compiling...'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $dest 'Clawde\build.ps1')
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$exe = Join-Path $dest 'Clawde\Clawde.exe'
$sh = New-Object -ComObject WScript.Shell
$menu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Clawde.lnk'
$l = $sh.CreateShortcut($menu); $l.TargetPath = $exe; $l.WorkingDirectory = (Split-Path $exe); $l.Description = 'Clawde, a desktop spider'; $l.Save()
$auto = Join-Path ([Environment]::GetFolderPath('Startup')) 'Clawde.lnk'
if ($Startup) { $l = $sh.CreateShortcut($auto); $l.TargetPath = $exe; $l.WorkingDirectory = (Split-Path $exe); $l.Save() }

Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Installed to $dest (Start menu: Clawde)."
if (-not $NoLaunch) { Start-Process $exe -WorkingDirectory (Split-Path $exe) }
