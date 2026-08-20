using System;
using System.Buffers;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
            RootDirectory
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
                case AppLogLevel.Verbose:
                    OnLog?.Invoke(message, level);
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

        public ulong GetFreeSpaceBytes(string path)
        {
            return DiskSpaceHelper.GetFreeSpaceBytes(path);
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
                }
            }

            // 2. Archivos sueltos en el primer nivel (<origen>)
            var firstLevelFiles = Directory.GetFiles(sourceRootDir);
            foreach (var file in firstLevelFiles)
            {
                ct.ThrowIfCancellationRequested();

                if (MultiVolumeArchiveHelper.IsSupportedPrimaryArchive(file))
                {
                    var parts = MultiVolumeArchiveHelper.FindAllParts(file);
                    var unit = new WorkUnit
                    {
                        Type = WorkUnitType.RootArchive,
                        RootSourcePath = file,
                        Name = Path.GetFileName(file),
                        RootArchiveParts = parts
                    };

                    unit.Archives.Add(new ArchiveScanContext
                    {
                        ArchivePath = file,
                        ArchiveName = Path.GetFileName(file),
                        TargetExtractDir = destRootDir,
                        Parts = parts,
                        CleanBaseName = MultiVolumeArchiveHelper.GetCleanArchiveBaseName(file)
                    });

                    units.Add(unit);
                }
            }

            return units;
        }

        public async Task RunDecompressionAsync(string sourceDir, string destDir, int bufferMb, CancellationToken cancellationToken)
        {
            _pauseEvent.Set();
            IsPaused = false;
            OnPauseStateChanged?.Invoke(false);

            if (!Directory.Exists(sourceDir))
            {
                Log($"El directorio de origen '{sourceDir}' no existe.", LogLevel.Error);
                return;
            }

            if (!Directory.Exists(destDir))
            {
                Log($"Creando directorio de destino: {destDir}", LogLevel.Info);
                Directory.CreateDirectory(destDir);
            }

            int concurrency = MaxDegreeOfParallelism > 0
                ? MaxDegreeOfParallelism
                : Math.Clamp(Environment.ProcessorCount, 1, 16);

            Log("=============================================", LogLevel.Header);
            Log("  INICIANDO DESCOMPRESION JERARQUICA TRANSACCIONAL", LogLevel.Header);
            Log($"  Origen:      {sourceDir}", LogLevel.Info);
            Log($"  Destino:     {destDir}", LogLevel.Info);
            Log($"  Carpeta Fin: {Path.Combine(sourceDir, "_done")}", LogLevel.Info);
            Log($"  Paralelismo: {concurrency} hilos de CPU", LogLevel.Info);
            Log("=============================================", LogLevel.Header);

            string rootDoneDir = Path.Combine(sourceDir, "_done");

            // 1. Planificar unidades de trabajo atómicas
            var workUnits = PlanWorkUnits(sourceDir, destDir, cancellationToken);

            var allArchives = workUnits.SelectMany(u => u.Archives).ToList();
            var allFilesToCopy = workUnits.SelectMany(u => u.FilesToCopy).ToList();

            int totalArchives = allArchives.Count;
            if (totalArchives == 0 && allFilesToCopy.Count == 0)
            {
                Log("No se encontraron archivos comprimidos ni carpetas para procesar.", LogLevel.Warning);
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
                        if (!Directory.Exists(rootDoneDir))
                        {
                            Directory.CreateDirectory(rootDoneDir);
                        }

                        if (unit.Type == WorkUnitType.RootArchive)
                        {
                            foreach (var part in unit.RootArchiveParts)
                            {
                                if (File.Exists(part))
                                {
                                    string movedPath = FileSystemHelper.MoveFileSafely(part, rootDoneDir);
                                    Log($"  [FINALIZADO] '{Path.GetFileName(part)}' movido a '_done/'.", LogLevel.Info);
                                }
                            }
                        }
                        else if (unit.Type == WorkUnitType.RootDirectory)
                        {
                            if (Directory.Exists(unit.RootSourcePath))
                            {
                                string movedDir = FileSystemHelper.MoveDirectorySafely(unit.RootSourcePath, rootDoneDir);
                                Log($"  [FINALIZADO] Carpeta '{unit.Name}' movida íntegramente a '_done/' ({Path.GetFileName(movedDir)}).", LogLevel.Success);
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
                    Log($"  [TRANSACCION CANCELADA] No se moverá '{unit.Name}' a '_done/' debido a errores durante la extracción/copia. El contenido en origen permanece intacto.", LogLevel.Warning);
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
                long currentArchiveBytesExtracted = 0;

                foreach (var pwd in passwordCandidates)
                {
                    ct.ThrowIfCancellationRequested();
                    _pauseEvent.Wait(ct);

                    try
                    {
                        FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                        Directory.CreateDirectory(tempExtractDir);

                        currentArchiveBytesExtracted = 0;
                        var readerOptions = new ReaderOptions { Password = pwd };

                        await Task.Run(() =>
                        {
                            var createdDirs = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);

                            using (var archiveObj = ArchiveFactory.OpenArchive(archive, readerOptions))
                            {
                                foreach (var entry in archiveObj.Entries)
                                {
                                    ct.ThrowIfCancellationRequested();
                                    _pauseEvent.Wait(ct);

                                    if (entry.IsDirectory) continue;

                                    string relativeKey = entry.Key.Replace('/', Path.DirectorySeparatorChar);
                                    string destinationPath = Path.GetFullPath(Path.Combine(tempExtractDir, relativeKey));

                                    // Validación estricta anti-Zip Slip
                                    if (!destinationPath.StartsWith(canonicalTempDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                                    {
                                        throw new System.Security.SecurityException($"Ruta insegura detectada dentro del archivo comprimido (Zip Slip Attack): '{entry.Key}'");
                                    }

                                    string dir = Path.GetDirectoryName(destinationPath);
                                    if (!string.IsNullOrEmpty(dir) && createdDirs.TryAdd(dir, 0))
                                    {
                                        Directory.CreateDirectory(dir);
                                    }

                                    byte[] pooledBuffer = ArrayPool<byte>.Shared.Rent(BufferChunkSize);
                                    try
                                    {
                                        using (var entryStream = entry.OpenEntryStream())
                                        using (var destStream = new FileStream(
                                            destinationPath,
                                            FileMode.Create,
                                            FileAccess.Write,
                                            FileShare.None,
                                            bufferSize: BufferChunkSize,
                                            FileOptions.SequentialScan | FileOptions.Asynchronous))
                                        {
                                            if (entry.Size > 0)
                                            {
                                                try { destStream.SetLength(entry.Size); } catch { }
                                            }

                                            int bytesRead;
                                            while ((bytesRead = entryStream.Read(pooledBuffer, 0, pooledBuffer.Length)) > 0)
                                            {
                                                ct.ThrowIfCancellationRequested();
                                                _pauseEvent.Wait(ct);
                                                destStream.Write(pooledBuffer, 0, bytesRead);

                                                currentArchiveBytesExtracted += bytesRead;
                                                Interlocked.Add(ref _overallBytesExtracted, bytesRead);

                                                ThrottledProgressUpdate(totalArchives, archiveName, currentArchiveBytesExtracted, currentArchiveTotalBytes);
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        ArrayPool<byte>.Shared.Return(pooledBuffer);
                                    }
                                }
                            }
                        }, ct);

                        successfulPassword = pwd;
                        extractionSuccess = true;
                        break;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        lastExtractionEx = ex;
                        passwordErrorDetected = true;
                        Interlocked.Add(ref _overallBytesExtracted, -currentArchiveBytesExtracted);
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

                // Regla de Extracción: Single Root vs Multi Root
                if (!string.IsNullOrEmpty(singleRootFolder))
                {
                    string cleanRoot = singleRootFolder.Trim('/', '\\', ' ');
                    string extractedSourceDir = Path.Combine(tempExtractDir, cleanRoot);

                    if (Directory.Exists(extractedSourceDir))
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

                        FileSystemHelper.MoveDirectoryContent(tempExtractDir, finalDestDir);
                    }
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
    }
}
