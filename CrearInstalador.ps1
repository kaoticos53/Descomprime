# CrearInstalador.ps1
# Este script automatiza la generación de la publicación auto-contenida (win-x64)
# y compila el instalador gráfico setup.exe usando Inno Setup.

Write-Host "=== Generando Publicacion Auto-Contenida (Single File Release) ===" -ForegroundColor Cyan
dotnet publish DescomprimirUI\DescomprimirUI.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false

if ($LASTEXITCODE -ne 0) {
    Write-Host "Error durante la compilacion de publicacion." -ForegroundColor Red
    exit 1
}

Write-Host "`n=== Buscando Compilador de Inno Setup ===" -ForegroundColor Cyan
$iscc = "C:\Users\ricardo\AppData\Local\Programs\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) {
    $iscc = "C:\Program Files\Inno Setup 6\ISCC.exe"
}
if (-not (Test-Path $iscc)) {
    $iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
}
if (-not (Test-Path $iscc)) {
    $cmd = Get-Command ISCC -ErrorAction SilentlyContinue
    if ($cmd) {
        $iscc = $cmd.Source
    }
}

if (-not (Test-Path $iscc)) {
    Write-Host "No se pudo encontrar el compilador ISCC.exe de Inno Setup en el equipo." -ForegroundColor Red
    Write-Host "Por favor instala Inno Setup (versión 6 o 7) o añade ISCC.exe a tus variables de entorno PATH." -ForegroundColor Yellow
    exit 1
}

Write-Host "Compilador encontrado en: $iscc" -ForegroundColor Gray

# Limpiar instalador previo si existe para prevenir bloqueos de archivo (Error 32)
$setupExe = "DescomprimirUI_Setup.exe"
if (Test-Path $setupExe) {
    try {
        Remove-Item $setupExe -Force -ErrorAction Stop
    }
    catch {
        Write-Host "ADVERTENCIA: No se pudo sobrescribir '$setupExe'. Asegúrate de que el instalador no esté ejecutándose en otro proceso." -ForegroundColor Yellow
    }
}

Write-Host "Compilando instalador grafico..." -ForegroundColor Gray

# Ejecutar compilación de Inno Setup
& $iscc installer.iss

if ($LASTEXITCODE -ne 0) {
    Write-Host "Error durante la compilacion del instalador grafico." -ForegroundColor Red
    exit 1
}

Write-Host "`n=== Instalador Creado Correctamente! ===" -ForegroundColor Green
Write-Host "Se ha generado el archivo ejecutable: DescomprimirUI_Setup.exe" -ForegroundColor Green
Write-Host "Puedes ejecutar este instalador en cualquier ordenador para instalar la app gráficamente." -ForegroundColor Green
