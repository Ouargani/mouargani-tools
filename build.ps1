$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $compiler)) { throw '.NET Framework C# compiler is required.' }
$stage = Join-Path $env:TEMP ('MouarganiBuild-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
$sources = @(Join-Path $PSScriptRoot 'src\MouarganiTools.cs'; Join-Path $PSScriptRoot 'src\Visuals.cs')
$refs = @('/nologo','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Core.dll')
$testExe = Join-Path $stage 'BuildTest.exe'
& $compiler @refs /target:exe ('/out:' + $testExe) @sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
& $testExe --self-test
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
$icon = Join-Path $stage 'Mouargani.ico'
& $testExe --make-icon $icon
if ($LASTEXITCODE -ne 0) { throw 'Icon generation failed.' }
$exe = Join-Path $stage 'MouarganiTools.exe'
& $compiler @refs /target:winexe ('/win32icon:' + $icon) ('/out:' + $exe) @sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
& robocopy.exe $stage $dist MouarganiTools.exe /R:1 /W:1 /NFL /NDL /NJH /NJS | Out-Null
if ($LASTEXITCODE -gt 7) { throw 'Copy failed.' }
Get-FileHash (Join-Path $dist 'MouarganiTools.exe') -Algorithm SHA256
