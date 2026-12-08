$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& (Join-Path $PSScriptRoot '..\Arena\build.ps1')
if ($LASTEXITCODE -ne 0) { exit 1 }
Set-Location $PSScriptRoot
& $csc /nologo /optimize+ /unsafe /target:winexe /platform:x64 /out:Clawde.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll Clawde.cs Rival.cs Life.cs Growth.cs Brood.cs Male.cs Stalk.cs Bond.cs Thought.cs Family.cs Routine.cs WebDesign.cs Save.cs Journal.cs Traits.cs Kin.cs Photo.cs Species.cs Splash.cs Update.cs FlyPanel.cs ..\Arena\Shared.cs ..\Arena\Gfx.cs
if ($LASTEXITCODE -ne 0) { exit 1 }
Write-Host 'Built Clawde.exe'
