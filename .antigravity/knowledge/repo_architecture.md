# Arquitectura y Mapa del Repositorio Descomprime

**Documento**: Knowledge Item Persistente de Arquitectura  
**Ruta**: `.antigravity/knowledge/repo_architecture.md`  
**Última actualización**: 2026-08-20  
**Tecnología**: .NET 10.0 Windows Forms (C# 13) / PowerShell 5.1+

---

## 1. Mapa de Estructura de Directorios y Módulos

```text
Descomprime/
├── .antigravity/                  # Configuración de herramientas y memoria de IA
│   ├── mcp.json                   # Definición de servidores MCP (Memory y Ripgrep con persistencia)
│   ├── memory_store.json          # Almacén persistente en disco para la memoria MCP
│   └── knowledge/                 # Knowledge Items persistentes del repositorio
│       └── repo_architecture.md   # Este documento
├── .agents/                       # Customizaciones de agente (mcp_config.json)
├── AGENTS.md                      # Guía del proyecto y reglas para agentes de desarrollo
├── GEMINI.md                      # Reglas de optimización de tokens y persistencia
├── CrearInstalador.ps1            # Script de empaquetado: Compila Release single-file y genera Setup
├── Descomprimir.ps1               # Motor standalone CLI para PowerShell con 7-Zip
├── DescomprimirUI_Setup.exe       # Instalador distribuible Inno Setup 6
├── installer.iss                  # Script de instalación Inno Setup
├── docs/
│   └── KNOWLEDGE_ITEM.md          # Knowledge Item complementario en docs
├── DescomprimirUI/                # Aplicación gráfica de escritorio Windows Forms
│   ├── DescomprimirUI.csproj      # Proyecto .NET 10 (SharpCompress v0.50.4+)
│   ├── Program.cs                 # Punto de entrada de la aplicación y modo headless (--test)
│   ├── MainForm.cs                # Ventana principal, MenuStrip, doble barra de progreso, hilos UI
│   ├── SettingsForm.cs            # Diálogo modal de configuración estructurado en pestañas (TabControl)
│   ├── SettingsManager.cs         # Persistencia JSON (%LocalAppData%) y detección de registro de Windows
│   ├── ThemeManager.cs            # Esquemas de color y CustomThemeMenuRenderer
│   ├── DecompressorEngine.cs      # Motor limpio de orquestación y extracción con fallback de claves
│   ├── Controls/
│   │   └── FlatProgressBar.cs     # Barra de progreso plana GDI+ desacoplada
│   ├── Models/
│   │   ├── LogLevel.cs            # Enum de niveles de log
│   │   ├── ArchiveItemInfo.cs     # Metadatos de elementos internos
│   │   ├── DecompressionProgressInfo.cs # DTO de progreso detallado
│   │   └── SettingsModel.cs       # AppSettings, AppTheme, AppLogLevel
│   └── Helpers/
│       ├── DiskSpaceHelper.cs     # Win32 GetDiskFreeSpaceEx + UNC
│       ├── MultiVolumeArchiveHelper.cs # Detección de extensiones, partes y multi-volumen
│       ├── ArchiveStructureHelper.cs   # Detección de single_root y nombres únicos
│       └── FileSystemHelper.cs    # Movimiento cross-drive y borrado seguro
└── DescomprimirUI.Tests/          # Suite de pruebas unitarias xUnit (.NET 10)
    ├── DescomprimirUI.Tests.csproj
    ├── MultiVolumeArchiveHelperTests.cs
    ├── ArchiveStructureHelperTests.cs
    └── DiskSpaceHelperTests.cs
```

---

## 2. Puntos de Entrada y Dependencias Clave

### A. Puntos de Entrada
1. **Interfaz Gráfica**: `DescomprimirUI.Program.Main(string[] args)`
   - Si recibe `--test`, ejecuta pruebas headless del motor en consola.
   - Si no recibe flags, inicializa `Application.Run(new MainForm())`.
2. **Línea de Comandos**: `Descomprimir.ps1`
   - Parámetros: `-SourceDir`, `-DestDir`, `-BufferMB`, `-PasswordList`.

### B. Dependencias Clave
- **.NET 10.0 Windows Forms** (`net10.0-windows`).
- **SharpCompress (v0.50.4+)**: Soporte para formatos Zip, Rar, 7z, Tar, GZip, BZip2.
- **Win32 API**: `kernel32.dll!GetDiskFreeSpaceEx` para cálculo de espacio libre en rutas locales y UNC.
- **Registro de Windows**: `Microsoft.Win32.Registry` para detección del tema de Windows (`AppsUseLightTheme`).
- **Inno Setup 6**: Generación del ejecutable instalador `DescomprimirUI_Setup.exe`.

---

## 3. Responsabilidades y Firmas de las Principales Clases / Funciones

### `DescomprimirUI.DecompressorEngine`
Motor desacoplado de descompresión asíncrona.
- **Eventos**:
  - `event Action<string, LogLevel> OnLog`: Registro de eventos por niveles.
  - `event Action<int, int> OnProgress`: Progreso global en número de archivos `(procesados, total)`.
  - `event Action<DecompressionProgressInfo> OnDetailedProgress`: Progreso detallado y porcentaje por archivo/global.
  - `event Action<bool> OnPauseStateChanged`: Notificación de cambio de estado de pausa.
- **Propiedades y Métodos**:
  - `bool IsPaused`: Indica si la extracción está en pausa.
  - `List<string> Passwords`: Lista de contraseñas configuradas para probar en archivos cifrados.
  - `AppLogLevel ConfiguredLogLevel`: Nivel de detalle configurado.
  - `void Pause()`: Suspende la lectura y extracción de streams en tiempo real.
  - `void Resume()`: Reanuda el hilo de extracción.
  - `ulong GetFreeSpaceBytes(string path)`: Obtiene el espacio libre en disco en bytes.
  - `Task RunDecompressionAsync(string sourceDir, string destDir, int bufferMb, CancellationToken cancellationToken)`: Orquesta el escaneo, verificación de espacio con buffer, prueba progresiva de contraseñas, extracción nativa y archivado a `done/`.

### `DescomprimirUI.SettingsManager` y `DescomprimirUI.SettingsModel`
Modelado y persistencia en `%LocalAppData%\DescomprimirUI\settings.json`.
- `enum AppTheme { Dark, Light, System }`
- `enum AppLogLevel { Verbose, Summary, WarningsAndErrors, ErrorsOnly }`
- `class AppSettings`:
  - `AppTheme Theme`, `AppLogLevel LogLevel`, `int DefaultBufferMB`
  - `bool RememberLastFolders`, `string LastSourceDir`, `string LastDestDir`
  - `bool AutoScrollLogs`, `bool PlayCompletionSound`, `bool ConfirmCancellation`
  - `List<string> Passwords`
- `static AppSettings Current`: Instancia en memoria.
- `static AppSettings LoadSettings()`: Carga desde disco.
- `static void SaveSettings(AppSettings settings = null)`: Guarda en disco.
- `static bool IsWindowsThemeLight()`: Consulta el registro de Windows.

### `DescomprimirUI.SettingsForm`
Ventana modal de configuración con `TabControl` y barra de botones fija.
- **Pestaña 1 (🎨 Apariencia y Registro)**: Selector de temas y nivel de logs.
- **Pestaña 2 (🔑 Contraseñas)**: Gestor multilínea de contraseñas, conteo en tiempo real, limpieza y portapapeles.
- **Pestaña 3 (⚙ Opciones Generales)**: Buffer MB, recordar carpetas, auto-scroll, sonido y confirmación de cancelación.

### `DescomprimirUI.ThemeManager`
- `class ThemeColors`: Paleta de colores para controles, menús y logs.
- `static ThemeColors GetColors(AppTheme theme)`: Resuelve los colores según el tema efectivo.
- `static ToolStripRenderer CreateMenuRenderer(ThemeColors colors)`: Renderizador personalizado para `MenuStrip`.

### `Descomprimir.ps1`
- `Is-SecondaryPart($File)`: Omite partes `.part02.rar`, `.7z.002`, `.r01` del listado principal.
- `Get-ArchiveParts($MainFilePath)`: Encuentra todas las partes asociadas para moverlas juntas a `done/`.
- `Get-ArchiveRootStructure($Items)`: Lógica `single_root` para evitar subcarpetas redundantes.
- Soporte para `-PasswordList` y `-p` en 7-Zip CLI.
