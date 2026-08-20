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
    /// Motor central ultra-optimizado de alto rendimiento para la descompresión paralela multinúcleo
    /// con Zero-Allocation buffer pooling, memoización de cabeceras y agregación de progreso lock-free.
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

        private class ArchiveScanContext
        {
            public string ArchivePath { get; set; }
            public string ArchiveName { get; set; }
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
            string doneSub = $"{Path.DirectorySeparatorChar}done{Path.DirectorySeparatorChar}";
            string doneAlt = $"/done/";
            return fullPath.IndexOf(doneSub, StringComparison.OrdinalIgnoreCase) >= 0 ||
                   fullPath.IndexOf(doneAlt, StringComparison.OrdinalIgnoreCase) >= 0;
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
            Log("  INICIANDO PROCESO DE DESCOMPRESION ULTRA-RAPIDA", LogLevel.Header);
            Log($"  Origen:      {sourceDir}", LogLevel.Info);
            Log($"  Destino:     {destDir}", LogLevel.Info);
            Log($"  Paralelismo: {concurrency} hilos de CPU en simultáneo", LogLevel.Info);
            Log("=============================================", LogLevel.Header);

            // Escaneo eficiente con cero asignaciones intermedias
            var eligibleArchives = new List<string>();
            foreach (var file in Directory.EnumerateFiles(sourceDir, "*.*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (IsInsideDoneDirectory(file))
                {
                    continue;
                }

                if (MultiVolumeArchiveHelper.IsSupportedPrimaryArchive(file))
                {
                    eligibleArchives.Add(file);
                }
            }

            int totalArchives = eligibleArchives.Count;
            if (totalArchives == 0)
            {
                Log("No se encontraron archivos comprimidos para procesar.", LogLevel.Warning);
                return;
            }

            Log($"Se encontraron {totalArchives} archivo(s) comprimido(s) para procesar.\n", LogLevel.Info);

            Interlocked.Exchange(ref _processedCount, 0);
            Interlocked.Exchange(ref _overallBytesExtracted, 0);
            Interlocked.Exchange(ref _overallTotalBytes, 0);
            Interlocked.Exchange(ref _lastProgressTicks, 0);

            OnProgress?.Invoke(0, totalArchives);

            // Pre-cálculo y memoización de metadatos (evita abrir los archivos dos veces)
            var preScanOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = concurrency,
                CancellationToken = cancellationToken
            };

            var scanContexts = new ConcurrentBag<ArchiveScanContext>();

            await Parallel.ForEachAsync(eligibleArchives, preScanOptions, (archive, ct) =>
            {
                ct.ThrowIfCancellationRequested();

                var (items, knownPwd) = GetArchiveItems(archive);
                long estBytes = items != null && items.Count > 0
                    ? items.Where(i => !i.IsDirectory).Sum(i => i.Size)
                    : new FileInfo(archive).Length * 2;

                Interlocked.Add(ref _overallTotalBytes, estBytes);

                scanContexts.Add(new ArchiveScanContext
                {
                    ArchivePath = archive,
                    ArchiveName = Path.GetFileName(archive),
                    Parts = MultiVolumeArchiveHelper.FindAllParts(archive),
                    CleanBaseName = MultiVolumeArchiveHelper.GetCleanArchiveBaseName(archive),
                    Items = items,
                    WorkingPassword = knownPwd,
                    SingleRootFolder = ArchiveStructureHelper.DetectSingleRootFolder(items),
                    UncompressedSizeBytes = estBytes
                });

                return ValueTask.CompletedTask;
            });

            TriggerDetailedProgress(0, totalArchives, string.Empty, 0.0, 0.0);

            // Bucle principal de descompresión paralela multinúcleo usando contextos memoizados
            var executionOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = concurrency,
                CancellationToken = cancellationToken
            };

            await Parallel.ForEachAsync(scanContexts, executionOptions, async (context, ct) =>
            {
                ct.ThrowIfCancellationRequested();
                _pauseEvent.Wait(ct);

                await ProcessSingleArchiveAsync(context, sourceDir, destDir, bufferMb, totalArchives, ct);
            });

            Log("\n=============================================", LogLevel.Header);
            Log("  PROCESO COMPLETADO CON EXITO", LogLevel.Header);
            Log("=============================================", LogLevel.Header);
        }

        private async Task ProcessSingleArchiveAsync(
            ArchiveScanContext context,
            string sourceDir,
            string destDir,
            int bufferMb,
            int totalArchives,
            CancellationToken ct)
        {
            string archive = context.ArchivePath;
            string archiveName = context.ArchiveName;
            var parts = context.Parts;
            string cleanBaseName = context.CleanBaseName;
            var items = context.Items;
            string knownPwd = context.WorkingPassword;
            string singleRootFolder = context.SingleRootFolder;
            long uncompressedSizeBytes = context.UncompressedSizeBytes;

            Log($"\nProcesando: {archiveName} (Partes: {parts.Count})", LogLevel.Header);

            string sizeText = uncompressedSizeBytes > (1024 * 1024 * 1024)
                ? $"{uncompressedSizeBytes / (1024.0 * 1024 * 1024):0.00} GB"
                : $"{uncompressedSizeBytes / (1024.0 * 1024):0.00} MB";

            Log($"  Tamaño estimado descomprimido: {sizeText}");

            ulong requiredBytes = (ulong)uncompressedSizeBytes + (ulong)(bufferMb * 1024 * 1024);
            ulong freeSpace = GetFreeSpaceBytes(destDir);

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
                freeSpace = GetFreeSpaceBytes(destDir);
            }

            string tempExtractDir = Path.Combine(destDir, $"_temp_extract_{Guid.NewGuid():N}");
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

                                    // Pool de memoria compartida de alto rendimiento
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
                                            // Pre-asignación física contigua en NTFS para eliminar fragmentación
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
                        Log($"  [ERROR CONTRASEÑA] El archivo '{archiveName}' está protegido por contraseña y no se encontró ninguna clave válida ({testedCount} probadas).", LogLevel.Error);
                    }
                    else
                    {
                        Log($"  [ERROR] Falló la extracción del archivo: {lastExtractionEx?.Message}", LogLevel.Error);
                    }

                    FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                    int currentProcessed = Interlocked.Increment(ref _processedCount);
                    OnProgress?.Invoke(currentProcessed, totalArchives);
                    return;
                }

                var endTime = DateTime.Now;
                double duration = Math.Round((endTime - startTime).TotalSeconds, 2);
                if (!string.IsNullOrEmpty(successfulPassword))
                {
                    Log($"  [ÉXITO] '{archiveName}' ({sizeText}) extraído en {duration}s [Contraseña: '{successfulPassword}'].", LogLevel.Success);
                }
                else
                {
                    Log($"  [ÉXITO] '{archiveName}' ({sizeText}) extraído en {duration}s.", LogLevel.Success);
                }

                if (singleRootFolder != null)
                {
                    string extractedSourceDir = Path.Combine(tempExtractDir, singleRootFolder);
                    string uniqueName = ArchiveStructureHelper.GetUniqueDirectoryName(destDir, singleRootFolder);
                    string finalDestDir = Path.Combine(destDir, uniqueName);

                    if (string.Compare(uniqueName, singleRootFolder, StringComparison.OrdinalIgnoreCase) != 0)
                    {
                        Log($"  [RENOMBRADO] La carpeta '{singleRootFolder}' ya existe. Renombrando a '{uniqueName}'.", LogLevel.Warning);
                    }
                    else
                    {
                        Log($"  Estructura: Usando la carpeta raíz '{singleRootFolder}'.");
                    }

                    FileSystemHelper.MoveDirectoryContent(extractedSourceDir, finalDestDir);
                    FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                }
                else
                {
                    string uniqueName = ArchiveStructureHelper.GetUniqueDirectoryName(destDir, cleanBaseName);
                    string finalDestDir = Path.Combine(destDir, uniqueName);

                    if (string.Compare(uniqueName, cleanBaseName, StringComparison.OrdinalIgnoreCase) != 0)
                    {
                        Log($"  [RENOMBRADO] La carpeta '{cleanBaseName}' ya existe. Renombrando a '{uniqueName}'.", LogLevel.Warning);
                    }
                    else
                    {
                        Log($"  Estructura: Creando la carpeta '{cleanBaseName}'.");
                    }

                    FileSystemHelper.MoveDirectoryContent(tempExtractDir, finalDestDir);
                }

                string archiveDir = Path.GetDirectoryName(archive);
                string doneFolder = Path.Combine(archiveDir ?? sourceDir, "done");

                foreach (var part in parts)
                {
                    Log($"  Moviendo '{Path.GetFileName(part)}' a 'done'...");
                    FileSystemHelper.MoveFileSafely(part, doneFolder);
                }
            }
            catch (OperationCanceledException)
            {
                Log("  [CANCELADO] Extracción cancelada.", LogLevel.Warning);
                FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                throw;
            }
            catch (Exception ex)
            {
                Log($"  [ERROR] Falló la extracción del archivo: {ex.Message}", LogLevel.Error);
                FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
            }
            finally
            {
                int currentProcessed = Interlocked.Increment(ref _processedCount);
                OnProgress?.Invoke(currentProcessed, totalArchives);

                long overallExtracted = Interlocked.Read(ref _overallBytesExtracted);
                long overallTotal = Interlocked.Read(ref _overallTotalBytes);
                double overallPct = overallTotal > 0
                    ? Math.Min(100.0, (overallExtracted * 100.0) / overallTotal)
                    : 100.0;

                TriggerDetailedProgress(currentProcessed, totalArchives, archiveName, 100.0, overallPct);
            }
        }

        private void ThrottledProgressUpdate(int totalArchives, string archiveName, long currentBytes, long currentTotal)
        {
            long now = Environment.TickCount64;
            long last = Interlocked.Read(ref _lastProgressTicks);
            if (now - last >= 250 && Interlocked.CompareExchange(ref _lastProgressTicks, now, last) == last)
            {
                int processed = Interlocked.CompareExchange(ref _processedCount, 0, 0);
                long overallExtracted = Interlocked.Read(ref _overallBytesExtracted);
                long overallTotal = Interlocked.Read(ref _overallTotalBytes);

                double currentPct = currentTotal > 0
                    ? Math.Min(100.0, (currentBytes * 100.0) / currentTotal)
                    : 100.0;

                double overallPct = overallTotal > 0
                    ? Math.Min(100.0, (overallExtracted * 100.0) / overallTotal)
                    : 100.0;

                TriggerDetailedProgress(processed, totalArchives, archiveName, currentPct, overallPct);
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
