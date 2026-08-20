# Knowledge Item: Arquitectura, Estructura y APIs de Descomprime

**ID de Conocimiento**: `KI-DESCOMPRIME-ARCH-001`  
**Proyecto**: Descomprime (Suite de Descompresión Inteligente Multi-Formato)  
**Entorno**: Windows (.NET 10.0 Windows Forms / PowerShell 5.1+)  
**Estado**: Estable y Actualizado

---

## 1. Visión General y Objetivos del Sistema

**Descomprime** es una suite de herramientas de alto rendimiento diseñada para la **descompresión recursiva e inteligente** de ficheros comprimidos en Windows. Automatiza la detección de formatos heterogéneos (`.zip`, `.rar`, `.7z`, `.tar`, `.gz`, `.tgz`, `.bz2`, `.xz`), la gestión de archivos multi-volumen, el control preventivo de espacio en disco con margen de seguridad (buffer), el aplanado de carpetas raíz redundantes y el archivado seguro de ficheros procesados hacia la subcarpeta `done/`.

El proyecto provee dos interfaces desacopladas:
1. **DescomprimirUI**: Aplicación gráfica moderna de escritorio en .NET 10 (C# 13 Windows Forms).
2. **Descomprimir.ps1**: Herramienta de línea de comandos basada en PowerShell y motor 7-Zip (`7z.exe`).

---

## 2. Diagrama de Arquitectura del Sistema

```mermaid
graph TD
    subgraph UI ["Capa de Presentación (Windows Forms)"]
        MF["MainForm\n(Ventana Principal, Hilos, Logs, ProgressBars)"]
        SF["SettingsForm\n(Diálogo con Pestañas: Apariencia y Opciones)"]
        TM["ThemeManager\n(Paletas Dark/Light y CustomThemeMenuRenderer)"]
    end

    subgraph Data ["Capa de Configuración y Persistencia"]
        SM["SettingsManager\n(JSON I/O en %LocalAppData%, Detección Reg Windows)"]
        Model["SettingsModel\n(AppSettings, AppTheme, AppLogLevel)"]
    end

    subgraph Core ["Capa de Negocio (Motor de Descompresión)"]
        DE["DecompressorEngine\n(Orquestador Asíncrono, Pausa/Reanudación)"]
        SC["SharpCompress Library\n(Lectura y Extracción de Streams)"]
        W32["Win32 API\n(kernel32.dll!GetDiskFreeSpaceEx)"]
    end

    subgraph CLI ["Implementación CLI Standalone"]
        PS["Descomprimir.ps1\n(PowerShell Script + 7z.exe CLI)"]
    end

    MF --> DE
    MF --> TM
    MF --> SM
    SF --> SM
    SF --> TM
    SM --> Model
    DE --> SC
    DE --> W32
```

---

## 3. Estructura de Directorios y Ficheros

```text
Descomprime/
├── .gitignore                     # Exclusiones de control de versiones (.NET, obj, bin, *.user)
├── AGENTS.md                      # Directrices técnicas y normativas para asistentes y agentes de IA
├── CrearInstalador.ps1            # Script de automatización: Compila Release single-file y genera Setup con Inno Setup
├── Descomprimir.ps1               # Script PowerShell standalone para ejecución CLI con 7-Zip
├── DescomprimirUI_Setup.exe       # Instalador gráfico distribuible generado para Windows x64
├── installer.iss                  # Definición del asistente de instalación Inno Setup 6
├── test_parser.ps1                # Script de pruebas auxiliares del parser de archivos
├── docs/
│   └── KNOWLEDGE_ITEM.md          # Este documento de arquitectura, modelos y APIs
└── DescomprimirUI/                # Proyecto principal en .NET 10.0 Windows Forms
    ├── DescomprimirUI.csproj      # Configuración del proyecto .NET (<TargetFramework>net10.0-windows</TargetFramework>)
    ├── Program.cs                 # Punto de entrada STAThread (soporta switch --test para ejecución headless)
    ├── MainForm.cs                # Formulario principal, MenuStrip, doble barra de progreso, hilos asíncronos
    ├── SettingsForm.cs            # Formulario modal de configuración con TabControl y barra de botones fija
    ├── SettingsModel.cs           # Modelos de datos: AppSettings, AppTheme, AppLogLevel
    ├── SettingsManager.cs         # Persistencia en JSON (%LocalAppData%) y consulta del Registro de Windows
    ├── ThemeManager.cs            # Esquemas de color (Dark/Light), cálculo de contraste y CustomMenuRenderer
    └── DecompressorEngine.cs      # Motor de negocio desacoplado, eventos, Win32 API, auto-pausa interactiva
```

---

## 4. Pila Tecnológica y Dependencias

| Componente | Tecnología / Versión | Propósito |
| :--- | :--- | :--- |
| **Framework Base** | .NET 10.0 (`net10.0-windows`) | Entorno de ejecución principal de la aplicación GUI |
| **Lenguaje** | C# 13 / Modern C# | Sintaxis moderna, pattern matching, async/await, nullable disabled |
| **Framework UI** | Windows Forms (WinForms) | Renderizado gráfico nativo con soporte High-DPI |
| **Librería de Compresión** | [SharpCompress](https://github.com/adamhathcock/sharpcompress) (v0.50.4+) | Motor de descompresión nativo para Zip, Rar, 7z, Tar, GZip, BZip2 |
| **API Nativa de SO** | `kernel32.dll` (`GetDiskFreeSpaceEx`) | Medición precisa de espacio libre en discos locales y rutas de red UNC |
| **Registro de Windows** | `Microsoft.Win32.Registry` | Detección dinámica del tema de Windows (`AppsUseLightTheme`) |
| **Packaging / Setup** | Inno Setup 6 (`ISCC.exe`) | Generador del instalador autónomo `DescomprimirUI_Setup.exe` |
| **CLI Standalone** | PowerShell 5.1+ / 7z.exe | Script alternativo de automatización sin dependencias .NET GUI |

---

## 5. Firmas y Contratos de las APIs Principales

### A. Motor de Descompresión (`DecompressorEngine`)

**Espacio de nombres**: `DescomprimirUI`  
**Clase**: `public class DecompressorEngine`

#### Eventos Públicos:
```csharp
// Registro en tiempo real con niveles (Info, Warning, Error, Success, Header)
public event Action<string, LogLevel> OnLog;

// Progreso general en conteo de archivos (ficherosProcesados, totalFicheros)
public event Action<int, int> OnProgress;

// Progreso detallado y métricas de transferencia por archivo y globales
public event Action<DecompressionProgressInfo> OnDetailedProgress;

// Notificación de cambio de estado de pausa (true = pausado, false = ejecutando)
public event Action<bool> OnPauseStateChanged;
```

#### Tipos y Modelos Anidados:
```csharp
public enum LogLevel
{
    Info,
    Warning,
    Error,
    Success,
    Header
}

public class ArchiveItemInfo
{
    public string Path { get; set; }
    public long Size { get; set; }
    public bool IsDirectory { get; set; }
}

public class DecompressionProgressInfo
{
    public int ProcessedArchivesCount { get; set; }
    public int TotalArchivesCount { get; set; }
    public string CurrentArchiveName { get; set; }
    public double CurrentArchivePercentage { get; set; }
    public double OverallPercentage { get; set; }
}
```

#### Propiedades y Métodos Públicos:
```csharp
// Estado actual de pausa del motor
public bool IsPaused { get; }

// Nivel de detalle configurado para el filtrado de mensajes
public AppLogLevel ConfiguredLogLevel { get; set; }

// Suspende temporalmente el flujo de extracción en tiempo real
public void Pause();

// Reanuda el flujo de extracción previamente suspendido
public void Resume();

// Obtiene los bytes libres reales en disco soportando rutas locales y UNC de red
public ulong GetFreeSpaceBytes(string path);

// Orquesta el proceso asíncrono de descompresión recursiva
public Task RunDecompressionAsync(
    string sourceDir, 
    string destDir, 
    int bufferMb, 
    CancellationToken cancellationToken);
```

---

### B. Gestión de Configuración (`SettingsModel` y `SettingsManager`)

**Espacio de nombres**: `DescomprimirUI`

#### Enumerados y Modelos:
```csharp
public enum AppTheme
{
    Dark = 0,    // Tema oscuro personalizado con acentos Teal
    Light = 1,   // Tema claro limpio y de alto contraste
    System = 2   // Adaptación automática según el tema configurado en Windows
}

public enum AppLogLevel
{
    Verbose = 0,            // Completo: Muestra todos los eventos y pasos
    Summary = 1,            // Resumen: Muestra encabezados y resultado final por archivo
    WarningsAndErrors = 2,  // Solo avisos y errores
    ErrorsOnly = 3          // Solo errores críticos
}

public class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.Dark;
    public AppLogLevel LogLevel { get; set; } = AppLogLevel.Verbose;
    public int DefaultBufferMB { get; set; } = 50;
    public bool RememberLastFolders { get; set; } = true;
    public string LastSourceDir { get; set; } = string.Empty;
    public string LastDestDir { get; set; } = string.Empty;
    public bool AutoScrollLogs { get; set; } = true;
    public bool PlayCompletionSound { get; set; } = true;
    public bool ConfirmCancellation { get; set; } = true;
}
```

#### Gestor Estático (`SettingsManager`):
```csharp
public static class SettingsManager
{
    // Acceso en memoria a la configuración actual
    public static AppSettings Current { get; set; }

    // Carga las preferencias desde %LocalAppData%\DescomprimirUI\settings.json
    public static AppSettings LoadSettings();

    // Guarda las preferencias en disco en formato JSON
    public static void SaveSettings(AppSettings settings = null);

    // Consulta el Registro de Windows para verificar si el sistema usa tema Claro
    public static bool IsWindowsThemeLight();

    // Resuelve el tema efectivo (Dark o Light) convirtiendo 'System' en su valor real
    public static AppTheme GetEffectiveTheme(AppTheme theme);
}
```

---

### C. Gestor de Temas (`ThemeManager`)

**Espacio de nombres**: `DescomprimirUI`

```csharp
public class ThemeColors
{
    public Color FormBackground { get; set; }
    public Color PanelBackground { get; set; }
    public Color CardBackground { get; set; }
    public Color ControlBackground { get; set; }
    public Color ControlBorder { get; set; }
    public Color TextPrimary { get; set; }
    public Color TextSecondary { get; set; }
    public Color TextMuted { get; set; }
    public Color LogBackground { get; set; }
    public Color LogText { get; set; }
    public Color AccentPrimary { get; set; }
    public Color AccentSecondary { get; set; }
    public Color ButtonDefaultBack { get; set; }
    public Color ButtonDefaultFore { get; set; }
    public Color MenuBackground { get; set; }
    public Color MenuText { get; set; }
    public Color MenuSelectedBack { get; set; }
    public Color MenuBorder { get; set; }
}

public static class ThemeManager
{
    public static readonly ThemeColors DarkTheme;
    public static readonly ThemeColors LightTheme;

    // Obtiene la paleta de colores aplicable según el tema
    public static ThemeColors GetColors(AppTheme theme);

    // Genera un ToolStripRenderer personalizado para renderizado de menús oscuros/claros
    public static ToolStripRenderer CreateMenuRenderer(ThemeColors colors);
}
```

---

### D. Interfaz CLI PowerShell (`Descomprimir.ps1`)

**Fichero**: `Descomprimir.ps1`

#### Parámetros del Script:
```powershell
param (
    [string]$SourceDir = $PWD.Path,  # Carpeta de origen a explorar recursivamente
    [string]$DestDir,                # Carpeta de destino obligatoria
    [int]$BufferMB = 50              # Margen de seguridad en MB para espacio en disco
)
```

#### Funciones Principales Internas:
- `Is-SecondaryPart([System.IO.FileInfo]$File)`: Identifica si un archivo es parte secundaria (`.part2.rar`, `.7z.002`, `.r01`, `.z01`).
- `Get-ArchiveParts([string]$MainFilePath)`: Retorna la lista de todas las partes asociadas a un archivo multi-volumen.
- `Get-ArchiveItems([string]$ArchivePath)`: Ejecuta `7z l -slt` para inspeccionar la estructura interna del archivo.
- `Get-ArchiveRootStructure($Items)`: Determina si existe una única carpeta raíz para aplicar extracción directa o crear subcarpeta.
- `Get-CleanArchiveBaseName([string]$FilePath)`: Extrae el nombre base limpio omitiendo numeraciones de partes.
- `Move-DirectoryContent([string]$SourceDir, [string]$DestDir)`: Mueve archivos y subdirectorios de manera recursiva.

---

## 6. Algoritmos y Reglas de Negocio Críticas

1. **Gestión de Archivos Multi-Volumen**:
   - **Regla**: Nunca iniciar descompresión desde partes secundarias (`.part02.rar`, `.7z.002`, `.r00`, etc.). Solo se procesa el volumen principal (`.part01.rar`, `.7z.001`, `.rar`).
   - **Archivado**: Al completar con éxito la extracción, **todas las partes vinculadas** se mueven juntas a la carpeta `done/`.
2. **Estructuración de Directorios de Destino (`single_root`)**:
   - **Caso A (Carpeta única en raíz)**: Si el comprimido contiene una única carpeta raíz que agrupa todos los ficheros, se extrae directamente en el destino (`Destino/CarpetaRaiz/...`).
   - **Caso B (Múltiples elementos en raíz)**: Si contiene varios ficheros o carpetas sueltos, se crea una subcarpeta con el nombre del comprimido (`Destino/NombreArchivo/...`).
3. **Verificación Preventiva de Espacio y Auto-Pausa**:
   - Se calcula el espacio descomprimido total requerido: `Requerido = TamañoTotal + (BufferMB * 1024 * 1024)`.
   - Si `EspacioLibre < Requerido`, el motor activa el mecanismo de **auto-pausa interactiva**, notificando en el log la diferencia de espacio y permitiendo al usuario liberar espacio y pulsar **Reanudar** sin perder el trabajo.
4. **Preservación Estricta de Datos**:
   - Los archivos originales **nunca se destruyen ni se eliminan**. Siempre se reubican en la subcarpeta `done/` correspondiente dentro de la ruta de origen.
