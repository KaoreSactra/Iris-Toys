# Publica o Iris Toys, instala para o usuario atual e liga o inicio com o Windows.
# Usa o .NET 10 ja instalado. Rode de novo para atualizar.
# Para instalar sem iniciar com o Windows: install.ps1 -NoStartup
param([switch]$NoStartup)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$target = Join-Path $env:LOCALAPPDATA 'Programs\IrisToys'
$exe = Join-Path $target 'IrisToys.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Instale o SDK do .NET 10 antes.' }

# Fecha qualquer Iris Toys aberto (instalado ou de "dotnet run"): so um roda por vez.
$running = Get-Process IrisToys -ErrorAction SilentlyContinue
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
}

dotnet publish (Join-Path $root 'src\IrisToys\IrisToys.csproj') -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o $target
if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar.' }

$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Iris Toys.lnk'))
$shortcut.TargetPath = $exe
$shortcut.WorkingDirectory = $target
$shortcut.Save()

# Mesmo valor que a opcao "Iniciar com o Windows" do app grava.
if ($NoStartup) {
    Remove-ItemProperty -Path $runKey -Name IrisToys -ErrorAction SilentlyContinue
}
else {
    Set-ItemProperty -Path $runKey -Name IrisToys -Value "`"$exe`""
}

Start-Process $exe
Write-Host "Instalado em $target"
if (-not $NoStartup) { Write-Host 'Vai iniciar junto com o Windows.' }
