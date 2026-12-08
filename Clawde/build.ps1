$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& (Join-Path $PSScriptRoot '..\Arena\build.ps1')
if ($LASTEXITCODE -ne 0) { exit 1 }
Set-Location $PSScriptRoot
$src = (Get-ChildItem -Path $PSScriptRoot -Filter *.cs).Name
& $csc /nologo /optimize+ /unsafe /target:winexe /platform:x64 /out:Clawde.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll $src ..\Arena\Shared.cs ..\Arena\Gfx.cs
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host 'Built Clawde.exe'
