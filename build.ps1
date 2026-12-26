# Baut das Programm samt .NET und danach die Installations-EXE nach dist\
# Voraussetzung: .NET 10 SDK und Inno Setup 6
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (Test-Path dist) { Remove-Item dist -Recurse -Force }
dotnet publish src\IconStudio -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o dist\app -v q --nologo
if ($LASTEXITCODE) { throw 'Programm konnte nicht gebaut werden' }
$iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 nicht gefunden' }
& $iscc /Qp installer\setup.iss
if ($LASTEXITCODE) { throw 'Installation konnte nicht gebaut werden' }
Get-ChildItem dist\*.exe | ForEach-Object { '{0}  {1:N1} MB' -f $_.Name, ($_.Length / 1MB) }
