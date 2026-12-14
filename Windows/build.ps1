# Сборка Ledge для Windows: один самодостаточный Ledge.exe в папке dist\.
# Нужен .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0
#
#   powershell -ExecutionPolicy Bypass -File build.ps1          # собрать
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Run     # собрать и запустить
#   powershell -ExecutionPolicy Bypass -File build.ps1 -Arm64   # для Windows на ARM

param(
    [switch]$Run,
    [switch]$Arm64,
    [switch]$SkipTests,
    [string]$Version = ''
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$rid = if ($Arm64) { 'win-arm64' } else { 'win-x64' }
$out = Join-Path $PSScriptRoot 'dist'

if (-not $SkipTests) {
    Write-Host '→ тесты' -ForegroundColor Cyan
    dotnet test Ledge.Tests\Ledge.Tests.csproj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'тесты не прошли' }
}

Write-Host "→ сборка ($rid)" -ForegroundColor Cyan
# Старая копия держит Ledge.exe открытым — закрываем её.
Get-Process Ledge -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out*" } | Stop-Process -Force

$publish = @(
    'publish', 'Ledge\Ledge.csproj', '-c', 'Release', '-r', $rid, '--self-contained', 'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:EnableCompressionInSingleFile=true',
    '-p:DebugType=none',
    '-o', $out, '--nologo'
)
if ($Version) { $publish += "-p:Version=$Version" }
dotnet @publish
if ($LASTEXITCODE -ne 0) { throw 'сборка не удалась' }

$exe = Join-Path $out 'Ledge.exe'
Write-Host "готово: $exe" -ForegroundColor Green

if ($Run) { Start-Process $exe }
