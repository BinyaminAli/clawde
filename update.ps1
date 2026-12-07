# Update an installed Clawde to the latest version on GitHub (same repo and branch it was installed from).
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$info = Join-Path $PSScriptRoot 'repo.txt'
$repo = 'BinyaminAli/clawde'; $branch = 'main'
if (Test-Path $info) { $l = Get-Content $info; $repo = $l[0]; if ($l.Count -gt 1) { $branch = $l[1] } }
$script = Join-Path $env:TEMP 'clawde-install.ps1'
Invoke-WebRequest -UseBasicParsing "https://raw.githubusercontent.com/$repo/$branch/install.ps1" -OutFile $script
& powershell -NoProfile -ExecutionPolicy Bypass -File $script -Repo $repo -Branch $branch
