using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DescomprimirUI.Helpers;
using DescomprimirUI.Models;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace DescomprimirUI
{
    /// <summary>
    /// Motor central de alto rendimiento para la exploración jerárquica, extracción determinista y gestión transaccional de unidades de trabajo en '_done'.
    /// </summary>
    public class DecompressorEngine
    {
        private const int BufferChunkSize = 131072; // 128 KB para máximo throughput en NVMe/SSD
        private readonly ManualResetEventSlim _pauseEvent = new ManualResetEventSlim(true);
        private readonly object _pauseLock = new object();

        static DecompressorEngine()
        {
            int minThreads = Math.Max(Environment.ProcessorCount * 2, 16);
            ThreadPool.SetMinThreads(minThreads, minThreads);
        }

        public event Action<string, LogLevel> OnLog;
        public event Action<int, int> OnProgress;
        public event Action<DecompressionProgressInfo> OnDetailedProgress;
        public event Action<bool> OnPauseStateChanged;

        public bool IsPaused { get; private set; } = false;
        public AppLogLevel ConfiguredLogLevel { get; set; } = AppLogLevel.Verbose;
        public int MaxDegreeOfParallelism { get; set; } = 0; // 0 = Automático (núcleos de CPU)
        public List<string> Passwords { get; set; } = new List<string>();

        private long _overallTotalBytes = 0;
        private long _overallBytesExtracted = 0;
        private int _processedCount = 0;
        private long _lastProgressTicks = 0;

        public enum WorkUnitType
        {
            RootArchive,
            RootDirectory,
            LooseFile
        }

        public class WorkUnit
        {
            public WorkUnitType Type { get; set; }
            public string RootSourcePath { get; set; }
            public string Name { get; set; }
            public List<ArchiveScanContext> Archives { get; set; } = new List<ArchiveScanContext>();
            public List<(string SourceFile, string TargetDir)> FilesToCopy { get; set; } = new List<(string, string)>();
            public List<string> RootArchiveParts { get; set; } = new List<string>();
            public bool HasErrors { get; set; } = false;
        }

        public class ArchiveScanContext
        {
            public string ArchivePath { get; set; }
            public string ArchiveName { get; set; }
            public string TargetExtractDir { get; set; }
            public List<string> Parts { get; set; }
            public string CleanBaseName { get; set; }
            public List<ArchiveItemInfo> Items { get; set; }
            public string WorkingPassword { get; set; }
            public string SingleRootFolder { get; set; }
            public long UncompressedSizeBytes { get; set; }
        }

        public void Pause()
        {
            if (!IsPaused)
            {
                IsPaused = true;
                _pauseEvent.Reset();
                Log("\n⏸ [PAUSA] Descompresión suspendida temporalmente por el usuario.", LogLevel.Warning);
                OnPauseStateChanged?.Invoke(true);
            }
        }

        public void Resume()
        {
            if (IsPaused)
            {
                IsPaused = false;
                _pauseEvent.Set();
                Log("▶ [REANUDAR] Continuando la descompresión...", LogLevel.Success);
                OnPauseStateChanged?.Invoke(false);
            }
        }

        private void Log(string message, LogLevel level = LogLevel.Info)
        {
            switch (ConfiguredLogLevel)
            {
                case AppLogLevel.Debug:
                    OnLog?.Invoke(message, level);
                    break;
                case AppLogLevel.Verbose:
                    if (level != LogLevel.Debug)
                    {
                        OnLog?.Invoke(message, level);
                    }
                    break;
                case AppLogLevel.Summary:
                    if (level == LogLevel.Success || level == LogLevel.Error || level == LogLevel.Header || level == LogLevel.Warning)
                    {
                        OnLog?.Invoke(message, level);
                    }
                    break;
                case AppLogLevel.WarningsAndErrors:
                    if (level == LogLevel.Warning || level == LogLevel.Error || level == LogLevel.Header)
                    {
                        OnLog?.Invoke(message, level);
                    }
                    break;
                case AppLogLevel.ErrorsOnly:
                    if (level == LogLevel.Error)
                    {
                        OnLog?.Invoke(message, level);
                    }
                    break;
            }
        }

        /// <summary>
        /// Emite un mensaje de depuración técnica ultra-detallado.
        /// Mediante [Conditional("DEBUG")], el compilador de C# elimina por completo
        /// todas las llamadas e interpolaciones en la compilación de Producción / Release.
        /// </summary>
        [Conditional("DEBUG")]
        private void LogDebug(string message)
        {
            if (ConfiguredLogLevel == AppLogLevel.Debug)
            {
                OnLog?.Invoke(message, LogLevel.Debug);
            }
        }

        public ulong GetFreeSpaceBytes(string path)
        {
            return DiskSpaceHelper.GetFreeSpaceBytes(path);
        }

        private static string _cachedSevenZipPath;
        private static bool _sevenZipPathChecked;

        public static string GetSevenZipBinaryPath()
        {
            if (_sevenZipPathChecked) return _cachedSevenZipPath;

            string default64 = @"C:\Program Files\7-Zip\7z.exe";
            if (File.Exists(default64))
            {
                _cachedSevenZipPath = default64;
                _sevenZipPathChecked = true;
                return _cachedSevenZipPath;
            }

            string default32 = @"C:\Program Files (x86)\7-Zip\7z.exe";
            if (File.Exists(default32))
            {
                _cachedSevenZipPath = default32;
                _sevenZipPathChecked = true;
                return _cachedSevenZipPath;
            }

            try
            {
                var pathEnv = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(pathEnv))
                {
                    foreach (var p in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    {
                        string candidate = Path.Combine(p.Trim(), "7z.exe");
                        if (File.Exists(candidate))
                        {
                            _cachedSevenZipPath = candidate;
                            break;
                        }
                    }
                }
            }
            catch { }

            _sevenZipPathChecked = true;
            return _cachedSevenZipPath;
        }

        private (List<ArchiveItemInfo> Items, string WorkingPassword) GetArchiveItems(string archivePath)
        {
            var candidates = new List<string> { null };
            if (Passwords != null && Passwords.Count > 0)
            {
                foreach (var p in Passwords)
                {
                    if (!string.IsNullOrEmpty(p) && !candidates.Contains(p))
                    {
                        candidates.Add(p);
                    }
                }
            }

            Exception lastEx = null;
            bool wasEncrypted = false;

            foreach (var pwd in candidates)
            {
                try
                {
                    var options = new ReaderOptions { Password = pwd };
                    using (var archive = ArchiveFactory.OpenArchive(archivePath, options))
                    {
                        var items = new List<ArchiveItemInfo>();
                        bool anyEncrypted = false;
                        foreach (var entry in archive.Entries)
                        {
                            if (entry.IsEncrypted) anyEncrypted = true;
                            items.Add(new ArchiveItemInfo
                            {
                                Path = entry.Key,
                                Size = entry.Size,
                                IsDirectory = entry.IsDirectory
                            });
                        }

                        if (anyEncrypted && string.IsNullOrEmpty(pwd))
                        {
                            wasEncrypted = true;
                            continue;
                        }

                        return (items, pwd);
                    }
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    wasEncrypted = true;
                }
            }

            if (wasEncrypted)
            {
                Log($"  [AVISO SEGURIDAD] '{Path.GetFileName(archivePath)}' parece estar protegido por contraseña o tener cabeceras cifradas.", LogLevel.Warning);
            }
            else if (lastEx != null)
            {
                Log($"  [AVISO] No se pudo pre-leer el contenido de '{Path.GetFileName(archivePath)}': {lastEx.Message}", LogLevel.Warning);
            }

            return (null, null);
        }

        private static bool IsInsideDoneDirectory(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath)) return false;
            string sep = Path.DirectorySeparatorChar.ToString();
            string altSep = "/";

            return fullPath.IndexOf($"{sep}_done{sep}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fullPath.IndexOf($"{altSep}_done{altSep}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fullPath.EndsWith($"{sep}_done", StringComparison.OrdinalIgnoreCase) ||
                   fullPath.EndsWith($"{altSep}_done", StringComparison.OrdinalIgnoreCase) ||
                   fullPath.IndexOf($"{sep}done{sep}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fullPath.IndexOf($"{altSep}done{altSep}", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fullPath.EndsWith($"{sep}done", StringComparison.OrdinalIgnoreCase) ||
                   fullPath.EndsWith($"{altSep}done", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Planifica la jerarquía de directorios aplicando las reglas deterministas de unwrap, copia de ficheros y asignación de rutas destino.
        /// </summary>
        public void PlanDirectoryHierarchy(
            string currentSourceDir,
            string sourceRootDir,
            string destRootDir,
            string currentRelativePath,
            List<ArchiveScanContext> archivesToExtract,
            List<(string SourceFile, string TargetDir)> filesToCopy,
            CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            if (IsInsideDoneDirectory(currentSourceDir))
            {
                return;
            }

            // 1. Obtener subdirectorios ignorando '_done', 'done' y carpetas temporales
            var rawSubDirs = Directory.GetDirectories(currentSourceDir);
            var subDirs = new List<string>();
            foreach (var d in rawSubDirs)
            {
                string name = Path.GetFileName(d);
                if (string.Equals(name, "_done", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "done", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("_temp_extract_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                subDirs.Add(d);
            }

            // 2. Obtener ficheros inmediatos de este nivel
            var rawFiles = Directory.GetFiles(currentSourceDir);
            var primaryArchives = new List<string>();
            var secondaryArchives = new List<string>();
            var regularFiles = new List<string>();

            foreach (var f in rawFiles)
            {
                if (MultiVolumeArchiveHelper.IsSupportedPrimaryArchive(f))
                {
                    primaryArchives.Add(f);
                }
                else if (MultiVolumeArchiveHelper.IsSecondaryPart(f))
                {
                    secondaryArchives.Add(f);
                }
                else
                {
                    regularFiles.Add(f);
                }
            }

            bool isRoot = string.Equals(Path.GetFullPath(currentSourceDir), Path.GetFullPath(sourceRootDir), StringComparison.OrdinalIgnoreCase);

            // 3. Caso A: Unwrap de subdirectorio único si no tiene ficheros propios
            if (!isRoot && primaryArchives.Count == 0 && secondaryArchives.Count == 0 && regularFiles.Count == 0 && subDirs.Count == 1)
            {
                string singleChild = subDirs[0];
                string childName = Path.GetFileName(singleChild);
                string parentOfCurrent = Path.GetDirectoryName(currentRelativePath);
                string newRelative = string.IsNullOrEmpty(parentOfCurrent)
                    ? childName
                    : Path.Combine(parentOfCurrent, childName);

                PlanDirectoryHierarchy(singleChild, sourceRootDir, destRootDir, newRelative, archivesToExtract, filesToCopy, ct);
                return;
            }

            // Carpeta destino calculada para este nivel
            string currentTargetDir = string.IsNullOrEmpty(currentRelativePath)
                ? destRootDir
                : Path.Combine(destRootDir, currentRelativePath);

            LogDebug($"    [DEBUG EXPLORACIÓN] Carpeta: '{currentSourceDir}' -> {primaryArchives.Count} primarios, {secondaryArchives.Count} secundarios, {regularFiles.Count} regulares, {subDirs.Count} subcarpetas (Destino: '{currentTargetDir}').");

            // Ficheros regulares no comprimidos (Caso C)
            foreach (var regFile in regularFiles)
            {
                filesToCopy.Add((regFile, currentTargetDir));
            }

            // Archivos comprimidos primarios (Nivel Raíz, Caso B, Caso C)
            foreach (var arc in primaryArchives)
            {
                archivesToExtract.Add(new ArchiveScanContext
                {
                    ArchivePath = arc,
                    ArchiveName = Path.GetFileName(arc),
                    TargetExtractDir = currentTargetDir,
                    Parts = MultiVolumeArchiveHelper.FindAllParts(arc),
                    CleanBaseName = MultiVolumeArchiveHelper.GetCleanArchiveBaseName(arc)
                });
            }

            // Subdirectorios anidados (Caso D / Recursión)
            foreach (var subDir in subDirs)
            {
                string subName = Path.GetFileName(subDir);
                string subRelative = string.IsNullOrEmpty(currentRelativePath)
                    ? subName
                    : Path.Combine(currentRelativePath, subName);

                PlanDirectoryHierarchy(subDir, sourceRootDir, destRootDir, subRelative, archivesToExtract, filesToCopy, ct);
            }
        }

        public List<WorkUnit> PlanWorkUnits(string sourceRootDir, string destRootDir, CancellationToken ct)
        {
            var units = new List<WorkUnit>();

            // 1. Subdirectorios de primer nivel en <origen>
            var firstLevelDirs = Directory.GetDirectories(sourceRootDir);
            foreach (var dir in firstLevelDirs)
            {
                ct.ThrowIfCancellationRequested();
                string dirName = Path.GetFileName(dir);
                if (string.Equals(dirName, "_done", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(dirName, "done", StringComparison.OrdinalIgnoreCase) ||
                    dirName.StartsWith("_temp_extract_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var unit = new WorkUnit
                {
                    Type = WorkUnitType.RootDirectory,
                    RootSourcePath = dir,
                    Name = dirName
                };

                PlanDirectoryHierarchy(dir, sourceRootDir, destRootDir, dirName, unit.Archives, unit.FilesToCopy, ct);

                if (unit.Archives.Count > 0 || unit.FilesToCopy.Count > 0)
                {
                    units.Add(unit);
                    LogDebug($"  [DEBUG UNIDAD] Planificada subcarpeta '{unit.Name}': {unit.Archives.Count} comprimidos, {unit.FilesToCopy.Count} ficheros a copiar.");
                }
            }

            // 2. Archivos sueltos en la raíz de <origen>
            var rootFiles = Directory.GetFiles(sourceRootDir);
            var rootPrimaryArchives = new List<string>();
            var rootSecondaryArchives = new List<string>();
            var rootRegularFiles = new List<string>();

            foreach (var f in rootFiles)
            {
                if (MultiVolumeArchiveHelper.IsSupportedPrimaryArchive(f))
                {
                    rootPrimaryArchives.Add(f);
                }
                else if (MultiVolumeArchiveHelper.IsSecondaryPart(f))
                {
                    rootSecondaryArchives.Add(f);
                }
                else
                {
                    rootRegularFiles.Add(f);
                }
            }

            foreach (var regFile in rootRegularFiles)
            {
                var unit = new WorkUnit
                {
                    Type = WorkUnitType.LooseFile,
                    RootSourcePath = regFile,
                    Name = Path.GetFileName(regFile)
                };
                unit.FilesToCopy.Add((regFile, destRootDir));
                units.Add(unit);
                LogDebug($"  [DEBUG UNIDAD] Planificado fichero suelto '{unit.Name}'.");
            }

            foreach (var arc in rootPrimaryArchives)
            {
                var parts = MultiVolumeArchiveHelper.FindAllParts(arc);
                var unit = new WorkUnit
                {
                    Type = WorkUnitType.RootArchive,
                    RootSourcePath = arc,
                    Name = Path.GetFileName(arc),
                    RootArchiveParts = parts
                };
                unit.Archives.Add(new ArchiveScanContext
                {
                    ArchivePath = arc,
                    ArchiveName = Path.GetFileName(arc),
                    TargetExtractDir = destRootDir,
                    Parts = parts,
                    CleanBaseName = MultiVolumeArchiveHelper.GetCleanArchiveBaseName(arc)
                });
                units.Add(unit);
                LogDebug($"  [DEBUG UNIDAD] Planificado archivo comprimido '{unit.Name}' (Partes: {parts.Count}).");
            }

            return units;
        }

        public async Task RunDecompressionAsync(
            string sourceDir,
            string destDir,
            int bufferMb = 50,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir))
            {
                throw new DirectoryNotFoundException($"El directorio de origen '{sourceDir}' no existe.");
            }

            if (string.IsNullOrWhiteSpace(destDir))
            {
                throw new ArgumentException("El directorio de destino no puede estar vacío.", nameof(destDir));
            }

            string rootDoneDir = Path.Combine(sourceDir, "_done");

            Log("=============================================", LogLevel.Header);
            Log("  INICIANDO DESCOMPRESION JERARQUICA TRANSACCIONAL", LogLevel.Header);
            Log($"  Origen:      {sourceDir}", LogLevel.Info);
            Log($"  Destino:     {destDir}", LogLevel.Info);
            Log($"  Carpeta Fin: {rootDoneDir}", LogLevel.Info);

            int concurrency = MaxDegreeOfParallelism > 0 ? MaxDegreeOfParallelism : Environment.ProcessorCount;
            Log($"  Paralelismo: {concurrency} hilos de CPU", LogLevel.Info);
            string sevenZipDetected = GetSevenZipBinaryPath();
            LogDebug($"  [DEBUG MOTOR] 7-Zip nativo: {(string.IsNullOrEmpty(sevenZipDetected) ? "No instalado (usando SharpCompress C#)" : sevenZipDetected)}");
            Log("=============================================\n", LogLevel.Header);

            // 1. Planificación de Unidades de Trabajo
            var workUnits = PlanWorkUnits(sourceDir, destDir, cancellationToken);
            var allArchives = workUnits.SelectMany(u => u.Archives).ToList();
            var allFilesToCopy = workUnits.SelectMany(u => u.FilesToCopy).ToList();
            int totalArchives = allArchives.Count;

            if (workUnits.Count == 0)
            {
                Log("No se encontraron archivos comprimidos ni ficheros para procesar en el directorio de origen.", LogLevel.Warning);
                return;
            }

            Log($"\nSe detectaron {workUnits.Count} unidad(es) de trabajo ({totalArchives} comprimido(s), {allFilesToCopy.Count} fichero(s) sueltos).\n", LogLevel.Info);

            Interlocked.Exchange(ref _processedCount, 0);
            Interlocked.Exchange(ref _overallBytesExtracted, 0);
            Interlocked.Exchange(ref _overallTotalBytes, 0);
            Interlocked.Exchange(ref _lastProgressTicks, 0);

            OnProgress?.Invoke(0, totalArchives);

            // 2. Pre-cálculo y memoización de metadatos
            var preScanOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = concurrency,
                CancellationToken = cancellationToken
            };

            await Parallel.ForEachAsync(allArchives, preScanOptions, (context, ct) =>
            {
                ct.ThrowIfCancellationRequested();

                var (items, knownPwd) = GetArchiveItems(context.ArchivePath);
                long estBytes = items != null && items.Count > 0
                    ? items.Where(i => !i.IsDirectory).Sum(i => i.Size)
                    : new FileInfo(context.ArchivePath).Length * 2;

                Interlocked.Add(ref _overallTotalBytes, estBytes);

                context.Items = items;
                context.WorkingPassword = knownPwd;
                context.SingleRootFolder = ArchiveStructureHelper.DetectSingleRootFolder(items);
                context.UncompressedSizeBytes = estBytes;

                LogDebug($"  [DEBUG PRE-SCAN] '{context.ArchiveName}': {items?.Count ?? 0} entradas, tamaño est.={estBytes:N0} bytes, singleRoot='{context.SingleRootFolder ?? "(ninguno)"}'.");

                return ValueTask.CompletedTask;
            });

            TriggerDetailedProgress(0, totalArchives, string.Empty, 0.0, 0.0);

            // 3. Procesamiento transaccional por Unidad de Trabajo
            foreach (var unit in workUnits)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _pauseEvent.Wait(cancellationToken);

                Log($"\n--- [UNIDAD DE TRABAJO] {unit.Name} ({unit.Type}) ---", LogLevel.Header);

                bool unitSuccess = true;

                // A. Copiar ficheros no comprimidos correspondientes a esta unidad
                if (unit.FilesToCopy.Count > 0)
                {
                    Log($"  Preservando {unit.FilesToCopy.Count} archivo(s) no comprimido(s)...", LogLevel.Info);
                    foreach (var (srcFile, targetFolder) in unit.FilesToCopy)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        _pauseEvent.Wait(cancellationToken);

                        try
                        {
                            FileSystemHelper.CopyFileSafely(srcFile, targetFolder, overwrite: true);
                            Log($"    [COPIADO] '{Path.GetFileName(srcFile)}' -> '{targetFolder}'");
                        }
                        catch (Exception ex)
                        {
                            unitSuccess = false;
                            unit.HasErrors = true;
                            Log($"    [ERROR COPIA] '{Path.GetFileName(srcFile)}': {ex.Message}", LogLevel.Error);
                        }
                    }
                }

                // B. Descomprimir archivos de esta unidad
                if (unit.Archives.Count > 0)
                {
                    foreach (var archiveContext in unit.Archives)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        _pauseEvent.Wait(cancellationToken);

                        bool success = await ProcessSingleArchiveAsync(archiveContext, sourceDir, destDir, bufferMb, totalArchives, cancellationToken);
                        if (!success)
                        {
                            unitSuccess = false;
                            unit.HasErrors = true;
                        }
                    }
                }

                // C. Transacción de Finalización (Movimiento a _done)
                if (unitSuccess && !unit.HasErrors)
                {
                    try
                    {
                        if (unit.Type == WorkUnitType.RootArchive)
                        {
                            foreach (var partPath in unit.RootArchiveParts)
                            {
                                if (File.Exists(partPath))
                                {
                                    string movedPath = FileSystemHelper.MoveFileSafely(partPath, rootDoneDir, overwrite: false);
                                    Log($"  [FINALIZADO] '{Path.GetFileName(partPath)}' movido a '_done/'.", LogLevel.Success);
                                    LogDebug($"    [DEBUG TRANSACCIÓN] Archivo movido a: '{movedPath}'");
                                }
                            }
                        }
                        else if (unit.Type == WorkUnitType.LooseFile)
                        {
                            if (File.Exists(unit.RootSourcePath))
                            {
                                string movedPath = FileSystemHelper.MoveFileSafely(unit.RootSourcePath, rootDoneDir, overwrite: false);
                                Log($"  [FINALIZADO] '{Path.GetFileName(unit.RootSourcePath)}' movido a '_done/'.", LogLevel.Success);
                                LogDebug($"    [DEBUG TRANSACCIÓN] Fichero movido a: '{movedPath}'");
                            }
                        }
                        else if (unit.Type == WorkUnitType.RootDirectory)
                        {
                            if (Directory.Exists(unit.RootSourcePath))
                            {
                                string movedDir = FileSystemHelper.MoveDirectorySafely(unit.RootSourcePath, rootDoneDir);
                                Log($"  [FINALIZADO] Carpeta '{unit.Name}' movida íntegramente a '_done/' ({Path.GetFileName(movedDir)}).", LogLevel.Success);
                                LogDebug($"    [DEBUG TRANSACCIÓN] Carpeta movida a: '{movedDir}'");
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"  [ERROR MOVER _DONE] No se pudo mover '{unit.Name}' a '_done/': {ex.Message}", LogLevel.Error);
                    }
                }
                else
                {
                    Log($"  [TRANSACCION CANCELADA] No se moverá '{unit.Name}' a '_done/' debido a errores. El contenido original permanece intacto.", LogLevel.Warning);
                }
            }

            Log("\n=============================================", LogLevel.Header);
            Log("  PROCESO COMPLETADO", LogLevel.Header);
            Log("=============================================", LogLevel.Header);
        }

        private async Task<bool> ProcessSingleArchiveAsync(
            ArchiveScanContext context,
            string sourceDir,
            string destDir,
            int bufferMb,
            int totalArchives,
            CancellationToken ct)
        {
            string archive = context.ArchivePath;
            string archiveName = context.ArchiveName;
            string targetBaseDir = context.TargetExtractDir;
            var parts = context.Parts;
            string cleanBaseName = context.CleanBaseName;
            var items = context.Items;
            string knownPwd = context.WorkingPassword;
            string singleRootFolder = context.SingleRootFolder;
            long uncompressedSizeBytes = context.UncompressedSizeBytes;

            Log($"  Extrayendo: {archiveName} (Partes: {parts.Count}) -> Destino: {targetBaseDir}", LogLevel.Info);

            string sizeText = uncompressedSizeBytes > (1024 * 1024 * 1024)
                ? $"{uncompressedSizeBytes / (1024.0 * 1024 * 1024):0.00} GB"
                : $"{uncompressedSizeBytes / (1024.0 * 1024):0.00} MB";

            ulong requiredBytes = (ulong)uncompressedSizeBytes + (ulong)(bufferMb * 1024 * 1024);
            ulong freeSpace = GetFreeSpaceBytes(targetBaseDir);

            LogDebug($"    [DEBUG DISCO] Verificando '{targetBaseDir}': Libre = {freeSpace / (1024.0 * 1024.0):F2} MB | Requerido = {requiredBytes / (1024.0 * 1024.0):F2} MB");

            while (freeSpace < requiredBytes)
            {
                lock (_pauseLock)
                {
                    if (!IsPaused)
                    {
                        double reqMB = requiredBytes / (1024.0 * 1024.0);
                        double freeMB = freeSpace / (1024.0 * 1024.0);
                        Log($"\n  [ESPACIO INSUFICIENTE] Se requieren {reqMB:0.00} MB pero solo hay {freeMB:0.00} MB libres.", LogLevel.Error);
                        Log("  El proceso se ha PAUSADO automáticamente para que puedas liberar espacio en disco.", LogLevel.Warning);
                        Log("  Libera espacio en el disco de destino y pulsa 'Reanudar' cuando estés listo.", LogLevel.Info);
                        Pause();
                    }
                }

                _pauseEvent.Wait(ct);
                freeSpace = GetFreeSpaceBytes(targetBaseDir);
            }

            string tempExtractDir = Path.Combine(targetBaseDir, $"_temp_extract_{Guid.NewGuid():N}");
            string canonicalTempDir = Path.GetFullPath(tempExtractDir);
            var startTime = DateTime.Now;

            LogDebug($"    [DEBUG TEMPORAL] Asignado directorio de trabajo: '{tempExtractDir}'");

            try
            {
                Directory.CreateDirectory(tempExtractDir);

                var passwordCandidates = new List<string>();
                if (!string.IsNullOrEmpty(knownPwd))
                {
                    passwordCandidates.Add(knownPwd);
                }
                else
                {
                    passwordCandidates.Add(null);
                    if (Passwords != null)
                    {
                        foreach (var p in Passwords)
                        {
                            if (!string.IsNullOrEmpty(p) && !passwordCandidates.Contains(p))
                            {
                                passwordCandidates.Add(p);
                            }
                        }
                    }
                }

                bool extractionSuccess = false;
                string successfulPassword = null;
                Exception lastExtractionEx = null;
                bool passwordErrorDetected = false;

                long currentArchiveTotalBytes = uncompressedSizeBytes;
                string sevenZipBin = GetSevenZipBinaryPath();

                LogDebug($"    [DEBUG MOTOR] Motor predeterminado: SharpCompress (C#) | Motor de respaldo: {(string.IsNullOrEmpty(sevenZipBin) ? "No disponible" : $"7-Zip ({sevenZipBin})")}");

                foreach (var pwd in passwordCandidates)
                {
                    ct.ThrowIfCancellationRequested();
                    _pauseEvent.Wait(ct);

                    FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                    Directory.CreateDirectory(tempExtractDir);

                    bool currentCandidateSuccess = false;
                    Exception internalEx = null;

                    // 1. Motor Primario: SharpCompress nativo en C# (descompresor interno por defecto)
                    try
                    {
                        LogDebug($"    [DEBUG MOTOR] Descomprimiendo con motor interno (SharpCompress) para '{archiveName}'...");
                        currentCandidateSuccess = await ExtractInternalSharpCompressAsync(
                            archive, pwd, tempExtractDir, canonicalTempDir,
                            totalArchives, archiveName, currentArchiveTotalBytes, ct);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        internalEx = ex;
                        LogDebug($"    [DEBUG MOTOR INTERNO] Interrupción o error en motor interno: {ex.Message}");
                    }

                    // 2. Motor Secundario Fallback: Si el motor interno se congela o falla y 7-Zip está disponible
                    if (!currentCandidateSuccess && !string.IsNullOrEmpty(sevenZipBin))
                    {
                        try
                        {
                            string reason = internalEx is TimeoutException
                                ? "bloqueo / congelación en lectura de streams"
                                : $"incompatibilidad de compresión ({internalEx?.Message})";

                            Log($"    [FALLBACK 7-ZIP] '{archiveName}' requiere descompresor externo ({reason}). Conmutando a 7-Zip nativo...", LogLevel.Warning);

                            FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                            Directory.CreateDirectory(tempExtractDir);

                            currentCandidateSuccess = await ExtractExternalSevenZipAsync(
                                sevenZipBin, archive, pwd, tempExtractDir,
                                totalArchives, archiveName, uncompressedSizeBytes, currentArchiveTotalBytes, ct);
                        }
                        catch (OperationCanceledException) when (ct.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            lastExtractionEx = ex;
                        }
                    }

                    if (currentCandidateSuccess)
                    {
                        successfulPassword = pwd;
                        extractionSuccess = true;
                        break;
                    }
                    else
                    {
                        passwordErrorDetected = true;
                        if (internalEx != null) lastExtractionEx = internalEx;
                    }
                }

                if (!extractionSuccess)
                {
                    if (passwordErrorDetected)
                    {
                        int testedCount = passwordCandidates.Count(p => p != null);
                        Log($"    [ERROR CONTRASEÑA] '{archiveName}' está protegido por contraseña y no se encontró clave válida ({testedCount} probadas).", LogLevel.Error);
                    }
                    else
                    {
                        Log($"    [ERROR EXTRACCIÓN] Falló '{archiveName}': {lastExtractionEx?.Message}", LogLevel.Error);
                    }

                    FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                    return false;
                }

                var endTime = DateTime.Now;
                double duration = Math.Round((endTime - startTime).TotalSeconds, 2);
                if (!string.IsNullOrEmpty(successfulPassword))
                {
                    Log($"    [ÉXITO] '{archiveName}' ({sizeText}) extraído en {duration}s [Clave: '{successfulPassword}'].", LogLevel.Success);
                }
                else
                {
                    Log($"    [ÉXITO] '{archiveName}' ({sizeText}) extraído en {duration}s.", LogLevel.Success);
                }

                if (!Directory.Exists(targetBaseDir))
                {
                    Directory.CreateDirectory(targetBaseDir);
                }

                // Regla de Extracción: Single Root vs Multi Root con Auto-detección posterior
                string cleanRoot = singleRootFolder?.Trim('/', '\\', ' ');
                string extractedSourceDir = !string.IsNullOrEmpty(cleanRoot) ? Path.Combine(tempExtractDir, cleanRoot) : null;

                if (string.IsNullOrEmpty(extractedSourceDir) || !Directory.Exists(extractedSourceDir))
                {
                    try
                    {
                        var subDirs = Directory.GetDirectories(tempExtractDir);
                        var looseFiles = Directory.GetFiles(tempExtractDir);
                        LogDebug($"    [DEBUG POST-EXTRACCIÓN] '{archiveName}': {subDirs.Length} subdirectorios, {looseFiles.Length} ficheros sueltos en raíz temporal.");
                        if (looseFiles.Length == 0 && subDirs.Length == 1)
                        {
                            cleanRoot = Path.GetFileName(subDirs[0]);
                            extractedSourceDir = subDirs[0];
                            LogDebug($"    [DEBUG AUTO-DETECT] Detectado directorio raíz único post-extracción: '{cleanRoot}'");
                        }
                    }
                    catch { }
                }

                if (!string.IsNullOrEmpty(cleanRoot) && Directory.Exists(extractedSourceDir))
                {
                    string uniqueName = ArchiveStructureHelper.GetUniqueDirectoryName(targetBaseDir, cleanRoot);
                    string finalDestDir = Path.Combine(targetBaseDir, uniqueName);

                    if (string.Compare(uniqueName, cleanRoot, StringComparison.OrdinalIgnoreCase) != 0)
                    {
                        Log($"    [RENOMBRADO] Carpeta raíz '{cleanRoot}' ya existe en destino. Renombrando a '{uniqueName}'.", LogLevel.Warning);
                    }
                    else
                    {
                        Log($"    Estructura: Extrayendo directamente directorio raíz '{cleanRoot}'.");
                    }

                    LogDebug($"    [DEBUG MOVIMIENTO] Moviendo contenido desde '{extractedSourceDir}' hacia '{finalDestDir}'...");
                    FileSystemHelper.MoveDirectoryContent(extractedSourceDir, finalDestDir);
                    FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                }
                else
                {
                    string cleanBase = cleanBaseName.Trim('/', '\\', ' ');
                    string uniqueName = ArchiveStructureHelper.GetUniqueDirectoryName(targetBaseDir, cleanBase);
                    string finalDestDir = Path.Combine(targetBaseDir, uniqueName);

                    if (string.Compare(uniqueName, cleanBase, StringComparison.OrdinalIgnoreCase) != 0)
                    {
                        Log($"    [RENOMBRADO] Carpeta '{cleanBase}' ya existe en destino. Renombrando a '{uniqueName}'.", LogLevel.Warning);
                    }
                    else
                    {
                        Log($"    Estructura: Creando carpeta contenedora '{cleanBase}'.");
                    }

                    LogDebug($"    [DEBUG MOVIMIENTO] Moviendo contenedor temporal '{tempExtractDir}' hacia '{finalDestDir}'...");
                    FileSystemHelper.MoveDirectoryContent(tempExtractDir, finalDestDir);
                }

                return true;
            }
            catch (OperationCanceledException)
            {
                Log("    [CANCELADO] Extracción cancelada.", LogLevel.Warning);
                FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                throw;
            }
            catch (Exception ex)
            {
                Log($"    [ERROR] Falló la extracción del archivo: {ex.Message}", LogLevel.Error);
                FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                return false;
            }
            finally
            {
                int currentProcessed = Interlocked.Increment(ref _processedCount);
                OnProgress?.Invoke(currentProcessed, totalArchives);

                long overallExtracted = Interlocked.Read(ref _overallBytesExtracted);
                long overallTotal = Interlocked.Read(ref _overallTotalBytes);
                double overallPct = overallTotal > 0
                    ? Math.Clamp((overallExtracted * 100.0) / overallTotal, 0.0, 100.0)
                    : 100.0;

                TriggerDetailedProgress(currentProcessed, totalArchives, string.Empty, 100.0, overallPct);
            }
        }

        private void ThrottledProgressUpdate(int totalArchives, string currentArchiveName, long currentExtracted, long currentTotal)
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            long lastTicks = Interlocked.Read(ref _lastProgressTicks);

            if (nowTicks - lastTicks > (50 * TimeSpan.TicksPerMillisecond))
            {
                Interlocked.Exchange(ref _lastProgressTicks, nowTicks);

                double currentPct = currentTotal > 0
                    ? Math.Clamp((currentExtracted * 100.0) / currentTotal, 0.0, 100.0)
                    : 0.0;

                long overallExtracted = Interlocked.Read(ref _overallBytesExtracted);
                long overallTotal = Interlocked.Read(ref _overallTotalBytes);
                double overallPct = overallTotal > 0
                    ? Math.Clamp((overallExtracted * 100.0) / overallTotal, 0.0, 100.0)
                    : 0.0;

                int processed = Volatile.Read(ref _processedCount);
                TriggerDetailedProgress(processed, totalArchives, currentArchiveName, currentPct, overallPct);
            }
        }

        private void TriggerDetailedProgress(int processed, int total, string currentName, double currentPct, double overallPct)
        {
            OnDetailedProgress?.Invoke(new DecompressionProgressInfo
            {
                ProcessedArchivesCount = processed,
                TotalArchivesCount = total,
                CurrentArchiveName = currentName,
                CurrentArchivePercentage = currentPct,
                OverallPercentage = overallPct
            });
        }

        /// <summary>
        /// Motor interno nativo C# (SharpCompress) con streaming por bloques (1 MB),
        /// actualización de progreso continuo en tiempo real y monitor no bloqueante.
        /// </summary>
        private async Task<bool> ExtractInternalSharpCompressAsync(
            string archive,
            string pwd,
            string tempExtractDir,
            string canonicalTempDir,
            int totalArchives,
            string archiveName,
            long currentArchiveTotalBytes,
            CancellationToken ct)
        {
            long archiveBytesExtracted = 0;
            long lastBytesSample = 0;
            long lastActivityUtcTicks = DateTime.UtcNow.Ticks;

            var readerOptions = new ReaderOptions { Password = pwd };

            var extractionTask = Task.Run(() =>
            {
                using (var archiveObj = ArchiveFactory.OpenArchive(archive, readerOptions))
                {
                    byte[] buffer = new byte[1024 * 1024]; // Bloques de 1 MB para I/O de alto rendimiento

                    foreach (var entry in archiveObj.Entries)
                    {
                        ct.ThrowIfCancellationRequested();
                        _pauseEvent.Wait(ct);

                        Interlocked.Exchange(ref lastActivityUtcTicks, DateTime.UtcNow.Ticks);

                        if (entry.IsDirectory) continue;

                        string relativeKey = entry.Key.Replace('/', Path.DirectorySeparatorChar);
                        string destinationPath = Path.GetFullPath(Path.Combine(tempExtractDir, relativeKey));

                        // Validación estricta anti-Zip Slip
                        if (!destinationPath.StartsWith(canonicalTempDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new System.Security.SecurityException($"Ruta insegura detectada dentro del archivo comprimido (Zip Slip Attack): '{entry.Key}'");
                        }

                        string parentDir = Path.GetDirectoryName(destinationPath);
                        if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                        {
                            Directory.CreateDirectory(parentDir);
                        }

                        if (entry.Size == 0)
                        {
                            using (File.Create(destinationPath)) { }
                            continue;
                        }

                        using (var inStream = entry.OpenEntryStream())
                        using (var outStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024))
                        {
                            int bytesRead;
                            while ((bytesRead = inStream.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                ct.ThrowIfCancellationRequested();
                                _pauseEvent.Wait(ct);

                                outStream.Write(buffer, 0, bytesRead);

                                Interlocked.Add(ref archiveBytesExtracted, bytesRead);
                                Interlocked.Add(ref _overallBytesExtracted, bytesRead);
                                Interlocked.Exchange(ref lastActivityUtcTicks, DateTime.UtcNow.Ticks);

                                ThrottledProgressUpdate(totalArchives, archiveName, Interlocked.Read(ref archiveBytesExtracted), currentArchiveTotalBytes);
                            }
                        }

                        Interlocked.Exchange(ref lastActivityUtcTicks, DateTime.UtcNow.Ticks);
                    }
                }
            }, ct);

            // Monitor de progreso activo no bloqueante (Watchdog asíncrono)
            try
            {
                while (!extractionTask.IsCompleted)
                {
                    var delayTask = Task.Delay(500, ct);
                    await Task.WhenAny(extractionTask, delayTask);

                    if (extractionTask.IsCompleted)
                    {
                        break;
                    }

                    if (IsPaused)
                    {
                        Interlocked.Exchange(ref lastActivityUtcTicks, DateTime.UtcNow.Ticks);
                        continue;
                    }

                    long currentBytes = Interlocked.Read(ref archiveBytesExtracted);
                    if (currentBytes > lastBytesSample)
                    {
                        lastBytesSample = currentBytes;
                        Interlocked.Exchange(ref lastActivityUtcTicks, DateTime.UtcNow.Ticks);
                    }
                    else
                    {
                        long lastTicks = Interlocked.Read(ref lastActivityUtcTicks);
                        long elapsedMs = (DateTime.UtcNow.Ticks - lastTicks) / TimeSpan.TicksPerMillisecond;
                        if (elapsedMs >= 10000) // 10 segundos sin actividad en ningún byte
                        {
                            Interlocked.Add(ref _overallBytesExtracted, -Interlocked.Read(ref archiveBytesExtracted));
                            throw new TimeoutException($"La extracción interna con SharpCompress se quedó congelada (inactiva durante {elapsedMs / 1000.0:F1}s).");
                        }
                    }
                }

                // Propagar excepciones si extractionTask falló
                await extractionTask;
                return true;
            }
            catch (Exception)
            {
                Interlocked.Add(ref _overallBytesExtracted, -Interlocked.Read(ref archiveBytesExtracted));
                throw;
            }
        }

        /// <summary>
        /// Motor externo (7-Zip oficial) para formatos complejos, archivos sólidos y flujos con filtros avanzados.
        /// </summary>
        private async Task<bool> ExtractExternalSevenZipAsync(
            string sevenZipBin,
            string archive,
            string pwd,
            string tempExtractDir,
            int totalArchives,
            string archiveName,
            long uncompressedSizeBytes,
            long currentArchiveTotalBytes,
            CancellationToken ct)
        {
            var pinfo = new ProcessStartInfo
            {
                FileName = sevenZipBin,
                Arguments = string.IsNullOrEmpty(pwd)
                    ? $"x \"{archive}\" -o\"{tempExtractDir}\" -y -bso0 -bsp0"
                    : $"x \"{archive}\" -o\"{tempExtractDir}\" -p\"{pwd.Replace("\"", "\\\"")}\" -y -bso0 -bsp0",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            LogDebug($"    [DEBUG COMANDO 7Z] {pinfo.FileName} {pinfo.Arguments}");

            using var process = new Process { StartInfo = pinfo };
            process.Start();

            using var reg = ct.Register(() =>
            {
                try { if (!process.HasExited) process.Kill(true); } catch { }
            });

            await process.WaitForExitAsync(ct);

            LogDebug($"    [DEBUG RETORNO 7Z] Proceso finalizado con ExitCode = {process.ExitCode}");

            if (process.ExitCode == 0)
            {
                long extractedBytes = 0;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(tempExtractDir, "*.*", SearchOption.AllDirectories))
                    {
                        extractedBytes += new FileInfo(f).Length;
                    }
                }
                catch { }

                if (extractedBytes == 0) extractedBytes = uncompressedSizeBytes;
                Interlocked.Add(ref _overallBytesExtracted, extractedBytes);
                ThrottledProgressUpdate(totalArchives, archiveName, extractedBytes, currentArchiveTotalBytes);
                return true;
            }

            return false;
        }
    }
}
