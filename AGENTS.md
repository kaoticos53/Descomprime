# AGENTS.md - Guía del Proyecto para Agentes de IA

Este documento proporciona las directrices, arquitectura, convenciones y comandos esenciales para que cualquier agente de inteligencia artificial (o desarrollador) trabaje de manera autónoma, precisa y coherente en este repositorio.

---

## 1. Visión General del Proyecto

**Descomprime** es una suite de herramientas para Windows diseñada para la **descompresión recursiva e inteligente** de archivos comprimidos (`.zip`, `.rar`, `.7z`, `.tar`, `.gz`, `.bz2`, `.xz`, `.iso`, etc.), gestionando automáticamente partes divididas (multi-volumen), verificando espacio en disco previo a la extracción, aplanando o estructurando carpetas según el contenido raíz del archivo y organizando los ficheros procesados en una carpeta `done/`.

El repositorio cuenta con dos implementaciones principales:
1. **DescomprimirUI (`DescomprimirUI/`)**: Aplicación de escritorio gráfica moderna desarrollada en **.NET 10.0 Windows Forms** con arquitectura asíncrona, motor nativo C# basado en `SharpCompress` y Win32 API.
2. **Descomprimir.ps1**: Script standalone para **PowerShell** con soporte CLI automatizado que utiliza `7-Zip` (`7z.exe`).

---

## 2. Pila Tecnológica y Prerrequisitos

- **Lenguaje Principal**: C# 13 / .NET 10.0 (`net10.0-windows`)
- **Framework UI**: Windows Forms (`<UseWindowsForms>true</UseWindowsForms>`)
- **Librería de Compresión**: `SharpCompress` (v0.50.4+)
- **Scripting & Automatización**: PowerShell 5.1+ / PowerShell 7+
- **Instalador / Packaging**: Inno Setup 6 (`ISCC.exe`)
- **Herramienta Externa (solo para el script .ps1)**: 7-Zip (`7z.exe`)

---

## 3. Estructura del Repositorio

```text
Descomprime/
├── .gitignore                     # Configuración de exclusiones de git (.NET, obj/bin, temporales)
├── AGENTS.md                      # Esta guía técnica estandarizada para agentes de IA
├── CrearInstalador.ps1            # Script de automatización: compila Release y genera el Setup con Inno Setup
├── Descomprimir.ps1               # Script PowerShell independiente para descompresión CLI con 7-Zip
├── DescomprimirUI_Setup.exe       # Instalador final compilado listo para distribución
├── installer.iss                  # Definición del asistente de instalación Inno Setup
├── test_parser.ps1                # Script auxiliar de pruebas para el parser de PowerShell
├── DescomprimirUI/                # Proyecto C# .NET Windows Forms
│   ├── DescomprimirUI.csproj      # Configuración del proyecto .NET (.NET 10, SharpCompress)
│   ├── Program.cs                 # Punto de entrada de la aplicación (incluye flag --test para modo headless)
│   ├── MainForm.cs                # Ventana principal, menús y eventos asíncronos
│   ├── SettingsForm.cs            # Diálogo modal de configuración y preferencias
│   ├── SettingsManager.cs         # Gestor de persistencia JSON y registro de Windows
│   ├── ThemeManager.cs            # Paletas de color (Oscuro/Claro/Sistema) y renderizado de menús
│   ├── DecompressorEngine.cs      # Motor de orquestación de descompresión desacoplado
│   ├── Controls/                  # Controles gráficos desacoplados
│   │   └── FlatProgressBar.cs     # Barra de progreso plana GDI+ de alto rendimiento
│   ├── Models/                    # DTOs y modelos de datos
│   │   ├── LogLevel.cs            # Enum de niveles de log
│   │   ├── ArchiveItemInfo.cs     # Metadatos de elementos internos de comprimidos
│   │   ├── DecompressionProgressInfo.cs # DTO de progreso detallado
│   │   └── SettingsModel.cs       # AppSettings, AppTheme, AppLogLevel
│   └── Helpers/                   # Utilidades de negocio especializadas
│       ├── DiskSpaceHelper.cs     # Win32 GetDiskFreeSpaceEx + UNC
│       ├── MultiVolumeArchiveHelper.cs # Detección de extensiones, partes y multi-volumen
│       ├── ArchiveStructureHelper.cs   # Detección de single_root y resolución de colisiones
│       └── FileSystemHelper.cs    # Movimiento cross-drive y borrado seguro de carpetas
└── DescomprimirUI.Tests/          # Proyecto de pruebas unitarias xUnit (.NET 10)
    ├── DescomprimirUI.Tests.csproj
    ├── MultiVolumeArchiveHelperTests.cs
    ├── ArchiveStructureHelperTests.cs
    └── DiskSpaceHelperTests.cs
```

---

## 4. Arquitectura y Componentes Clave

### A. `DescomprimirUI/DecompressorEngine.cs`
- **Responsabilidad**: Motor desacoplado de descompresión recursiva.
- **Eventos**:
  - `OnLog`: Registro en tiempo real con niveles (`Info`, `Warning`, `Error`, `Success`, `Header`).
  - `OnProgress`: Progreso general de ficheros procesados `(procesados, total)`.
  - `OnDetailedProgress`: Progreso detallado por archivo (bytes procesados, velocidad, porcentaje del archivo actual).
- **Funcionalidades Clave**:
  - `GetFreeSpaceBytes(string path)`: Llamada a la API Win32 `kernel32.dll!GetDiskFreeSpaceEx` para compatibilidad con rutas locales y UNC de red.
  - `IsSecondaryPart(FileInfo file)`: Identificación de archivos multi-volumen secundarios (`.part02.rar`, `.7z.002`, `.r01`, `.z01`, etc.) para omitirlos de la lista principal pero agruparlos al mover a `done/`.
  - `FindAllParts(string primaryFilePath)`: Búsqueda de todas las partes asociadas a un archivo multi-volumen.
  - `RunDecompressionAsync(...)`: Orquestador asíncrono con soporte de `CancellationToken`, pausa y reanudación en tiempo real (`ManualResetEventSlim`), cálculo de tamaño descomprimido estimado y verificación de espacio con buffer de seguridad (por defecto 50 MB) y auto-pausa interactiva si falta espacio.
  - `Pause()` / `Resume()`: Métodos para suspender y reanudar la descompresión sin perder el progreso ni corromper archivos.
  - **Lógica de Carpeta Raíz Única (`single_root`)**:
    - Si el archivo comprimido contiene una única carpeta raíz que agrupa todo el contenido, se extrae directamente en la carpeta de destino para evitar anidamientos redundantes (`Destino/CarpetaUnica/...`).
    - Si el archivo contiene múltiples archivos/carpetas en su raíz, se crea una subcarpeta con el nombre del archivo comprimido (`Destino/NombreArchivo/...`).

### B. `DescomprimirUI/MainForm.cs`
- **Responsabilidad**: Interfaz de usuario gráfica con soporte de temas dinámicos (Oscuro/Claro/Sistema), barra de menús (`MenuStrip`), atajos de teclado y despacho seguro de hilos (`BeginInvoke`).

### C. `DescomprimirUI/SettingsForm.cs`, `ThemeManager.cs` y `SettingsManager.cs`
- **Responsabilidad**:
  - `SettingsModel.cs`: Define `AppTheme` (`Dark`, `Light`, `System`), `AppLogLevel` (`Verbose`, `Summary`, `WarningsAndErrors`, `ErrorsOnly`) y `AppSettings`.
  - `SettingsManager.cs`: Serialización/deserialización en `%LocalAppData%\DescomprimirUI\settings.json` y detección en el registro de Windows de `AppsUseLightTheme`.
  - `ThemeManager.cs`: Paletas de color, estilos para controles y `CustomThemeMenuRenderer` para pintar menús modernos.
  - `SettingsForm.cs`: Ventana modal para configurar temas, niveles de detalle de logs y opciones generales.

### D. `Descomprimir.ps1`
- **Responsabilidad**: Implementación en PowerShell para entornos sin interfaz gráfica o automatización por scripts / tareas programadas.
- **Parámetros**:
  - `-SourceDir`: Carpeta de origen a escanear recursivamente.
  - `-DestDir`: Carpeta de destino donde se extraerán los ficheros.
  - `-BufferMB`: Margen de seguridad en MB para espacio en disco (default: 50).

---

## 5. Reglas de Negocio y Algoritmos Críticos

1. **Detección de Partes Secundarias**:
   - Nunca intentar descomprimir directamente un archivo que sea parte secundaria (`.part2.rar`, `.7z.002`, etc.); solo debe iniciarse desde la parte principal (`.part1.rar`, `.7z.001`, `.rar`).
   - Al finalizar con éxito, **todas las partes** (`.part1.rar`, `.part2.rar`, etc.) deben moverse juntas a la subcarpeta `done/` correspondiente dentro del origen.
2. **Preservación de Datos**:
   - **NUNCA** eliminar los archivos originales comprimidos. Siempre deben moverse a `done/`.
   - Si en `done/` ya existe un archivo con el mismo nombre, generar un sufijo numérico incremental seguro (`archivo_1.zip`, `archivo_2.zip`).
3. **Gestión de Errores y Espacio en Disco**:
   - Si no hay suficiente espacio en disco (`EspacioLibre < TamañoDescomprimido + BufferMB`), abortar la descompresión de ese archivo específico y notificar un error claro sin corromper los archivos ya extraídos.
4. **Manejo de Nombres y Rutas**:
   - Soportar rutas largas de Windows (`\\?\`), caracteres especiales y espacios.

---

## 6. Comandos de Desarrollo, Compilación y Pruebas

### Compilar y Ejecutar la UI
```powershell
# Compilación en modo Debug
dotnet build DescomprimirUI/DescomprimirUI.csproj

# Ejecutar la aplicación gráfica
dotnet run --project DescomprimirUI/DescomprimirUI.csproj
```

### Ejecutar Pruebas Headless del Motor C#
`Program.cs` incluye un flag `--test` para ejecutar el motor sin abrir la ventana de Windows Forms:
```powershell
dotnet run --project DescomprimirUI/DescomprimirUI.csproj -- --test
```

### Compilar Publicación Release Auto-Contenida (Single File)
```powershell
dotnet publish DescomprimirUI/DescomprimirUI.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:PublishReadyToRun=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false
```

### Generar Instalador Gráfico (Setup.exe)
```powershell
# Ejecuta la publicación .NET y compila el instalador con Inno Setup
.\CrearInstalador.ps1
```

### Ejecutar Script PowerShell
```powershell
.\Descomprimir.ps1 -SourceDir "C:\Ruta\Origen" -DestDir "C:\Ruta\Destino" -BufferMB 50
```

---

## 7. Guía de Estilo y Convenciones para Agentes

- **C#**:
  - Utilizar nombres descriptivos en PascalCase para métodos, clases y propiedades; camelCase para variables locales y campos privados con prefijo `_` (ej. `_cancellationTokenSource`).
  - Respetar el paradigma `async/await` evitando llamadas bloqueantes (`.Result` o `.Wait()`) en el hilo de UI.
  - Asegurar que cualquier interacción con controles de Windows Forms desde callbacks o eventos de background use `BeginInvoke` o `Invoke`.
  - Liberar streams y lectores de archivos usando sentencias `using` o `await using`.
- **PowerShell**:
  - Utilizar verbos aprobados de PowerShell (`Get-`, `Test-`, `Start-`, `Move-`).
  - Utilizar `$ErrorActionPreference = "Stop"` o bloques `try/catch` para capturar errores de I/O de manera determinista.
- **Seguridad**:
  - No registrar información sensible en los logs.
  - Validar siempre la existencia de carpetas antes de operaciones de lectura/escritura.

---

## 8. Consideraciones para Modificaciones Futuras

- Al añadir soporte para nuevos formatos de archivo, verificar que estén contemplados tanto en las extensiones permitidas de `DecompressorEngine.cs` como en `Descomprimir.ps1`.
- Si se añaden nuevas dependencias NuGet, revisar si afectan la publicación single-file o si requieren empaquetado de librerías nativas (`IncludeNativeLibrariesForSelfExtract`).
- Si se modifica la versión de la aplicación, actualizarla simultáneamente en:
  1. `installer.iss` (`#define MyAppVersion "X.Y.Z"`)
  2. `DescomprimirUI.csproj` (`<Version>X.Y.Z</Version>`)
