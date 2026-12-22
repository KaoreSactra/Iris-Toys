# Publica o Iris Toys e instala para o usuario atual (usa o .NET 10 ja instalado).
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$target = Join-Path $env:LOCALAPPDATA 'Programs\IrisToys'
$exe = Join-Path $target 'IrisToys.exe'

Get-Process IrisToys -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 500

dotnet publish (Join-Path $root 'src\IrisToys\IrisToys.csproj') -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o $target
if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar.' }

$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Iris Toys.lnk'))
$shortcut.TargetPath = $exe
$shortcut.Save()

Start-Process $exe
Write-Host "Instalado em $target"
