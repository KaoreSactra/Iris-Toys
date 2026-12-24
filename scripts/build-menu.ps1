# Recompila src\IrisMenu\IrisMenu.dll (item do menu novo do Windows 11).
# So e preciso ao mudar o IrisMenu.cpp: a DLL pronta fica no repositorio.
# Usa o clang++ (llvm-mingw) que vem com o Windhawk; outro pode ser passado em -Compiler.
# Ao mudar a DLL ou o manifesto, suba tambem a Version do AppxManifest.xml.
param([string]$Compiler = "$env:ProgramFiles\Windhawk\Compiler\bin\clang++.exe")

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Compiler)) { throw "Compilador nao encontrado: $Compiler" }
$source = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\IrisMenu'

Push-Location $source
try {
    & $Compiler -target x86_64-w64-mingw32 -std=c++17 -Os -Wall -Wextra -DUNICODE -D_UNICODE -shared -static -s `
        -fno-exceptions -fno-rtti '-Wl,--no-insert-timestamp' IrisMenu.cpp IrisMenu.def -o IrisMenu.dll `
        -lole32 -lshlwapi -ladvapi32 -luuid
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao compilar a DLL.' }
}
finally { Pop-Location }
Get-Item (Join-Path $source 'IrisMenu.dll') | Select-Object Name, Length
