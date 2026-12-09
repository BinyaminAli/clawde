$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Set-Location $PSScriptRoot
& $csc /nologo /optimize+ /target:winexe /platform:x64 /out:ArenaHub.exe /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /unsafe ArenaHub.cs Fauna.cs Weather.cs Garden.cs Shared.cs Gfx.cs
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host 'Built ArenaHub.exe'
