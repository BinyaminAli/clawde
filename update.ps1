# Update Clawde to the latest ready-made release on GitHub. Works from an install folder or an unzipped release.
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$info = Join-Path $PSScriptRoot 'repo.txt'
$repo = 'BinyaminAli/clawde'
if (Test-Path $info) { $l = @(Get-Content $info); if ($l[0] -match '^[\w.-]+/[\w.-]+$') { $repo = $l[0] } }
$script = Join-Path $env:TEMP 'clawde-install.ps1'
Invoke-WebRequest -UseBasicParsing "https://raw.githubusercontent.com/$repo/main/install.ps1" -OutFile $script
& powershell -NoProfile -ExecutionPolicy Bypass -File $script -Repo $repo
