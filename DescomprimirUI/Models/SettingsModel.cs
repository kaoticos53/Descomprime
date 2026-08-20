using System;
using System.Collections.Generic;

namespace DescomprimirUI.Models
{
    public enum AppTheme
    {
        Dark = 0,
        Light = 1,
        System = 2
    }

    public enum AppLogLevel
    {
        Debug = 0,              // Depuración: Registro ultra-detallado (rutas internas, comandos 7z, streams, argumentos y tiempos)
        Verbose = 1,            // Completo: Muestra todo el detalle estándar del proceso
        Summary = 2,            // Resumen: Muestra encabezados y resultado por fichero con tamaño y duración
        WarningsAndErrors = 3,  // Advertencias y Errores
        ErrorsOnly = 4          // Solo Errores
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
        public int MaxDegreeOfParallelism { get; set; } = 0; // 0 = Automático (núcleos de CPU)
        public List<string> Passwords { get; set; } = new List<string>();
    }
}
