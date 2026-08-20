using System;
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
    /// Motor central asíncrono para la orquestación y descompresión de archivos comprimidos y partes divididas.
    /// </summary>
    public class DecompressorEngine
    {
        private readonly ManualResetEventSlim _pauseEvent = new ManualResetEventSlim(true);

        public event Action<string, LogLevel> OnLog;
        public event Action<int, int> OnProgress;
        public event Action<DecompressionProgressInfo> OnDetailedProgress;
        public event Action<bool> OnPauseStateChanged;

        public bool IsPaused { get; private set; } = false;
        public AppLogLevel ConfiguredLogLevel { get; set; } = AppLogLevel.Verbose;
        public List<string> Passwords { get; set; } = new List<string>();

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
            if (Passwords != null)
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

            Log("=============================================", LogLevel.Header);
            Log("  INICIANDO PROCESO DE DESCOMPRESION (NATIVO)", LogLevel.Header);
            Log($"  Origen:  {sourceDir}", LogLevel.Info);
            Log($"  Destino: {destDir}", LogLevel.Info);
            Log("=============================================", LogLevel.Header);

            var allFiles = Directory.GetFiles(sourceDir, "*.*", SearchOption.AllDirectories);
            var eligibleArchives = new List<string>();

            foreach (var file in allFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var pathParts = file.Split(Path.DirectorySeparatorChar);
                if (pathParts.Any(p => string.Equals(p, "done", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (MultiVolumeArchiveHelper.IsSupportedPrimaryArchive(file))
                {
                    eligibleArchives.Add(file);
                }
            }

            if (eligibleArchives.Count == 0)
            {
                Log("No se encontraron archivos comprimidos para procesar.", LogLevel.Warning);
                return;
            }

            Log($"Se encontraron {eligibleArchives.Count} archivo(s) comprimido(s) para procesar.\n", LogLevel.Info);

            int processedCount = 0;
            OnProgress?.Invoke(processedCount, eligibleArchives.Count);

            long overallTotalBytes = 0;
            long overallBytesExtracted = 0;

            foreach (var archive in eligibleArchives)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var itemsInfo = GetArchiveItems(archive);
                if (itemsInfo.Items != null)
                {
                    overallTotalBytes += itemsInfo.Items.Where(i => !i.IsDirectory).Sum(i => i.Size);
                }
                else
                {
                    overallTotalBytes += new FileInfo(archive).Length * 2;
                }
            }

            TriggerDetailedProgress(0, eligibleArchives.Count, string.Empty, 0.0, 0.0);

            foreach (var archive in eligibleArchives)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _pauseEvent.Wait(cancellationToken);

                string archiveName = Path.GetFileName(archive);
                var parts = MultiVolumeArchiveHelper.FindAllParts(archive);
                string cleanBaseName = MultiVolumeArchiveHelper.GetCleanArchiveBaseName(archive);

                Log($"\nProcesando: {archiveName} (Partes: {parts.Count})", LogLevel.Header);

                var (items, knownPwd) = GetArchiveItems(archive);
                string singleRootFolder = ArchiveStructureHelper.DetectSingleRootFolder(items);

                long uncompressedSizeBytes = items != null && items.Count > 0
                    ? items.Where(i => !i.IsDirectory).Sum(i => i.Size)
                    : new FileInfo(archive).Length * 2;

                string sizeText = uncompressedSizeBytes > (1024 * 1024 * 1024)
                    ? $"{uncompressedSizeBytes / (1024.0 * 1024 * 1024):0.00} GB"
                    : $"{uncompressedSizeBytes / (1024.0 * 1024):0.00} MB";

                Log($"  Tamaño estimado descomprimido: {sizeText}");

                ulong requiredBytes = (ulong)uncompressedSizeBytes + (ulong)(bufferMb * 1024 * 1024);
                ulong freeSpace = GetFreeSpaceBytes(destDir);

                while (freeSpace < requiredBytes)
                {
                    double reqMB = requiredBytes / (1024.0 * 1024.0);
                    double freeMB = freeSpace / (1024.0 * 1024.0);
                    Log($"\n  [ESPACIO INSUFICIENTE] Se requieren {reqMB:0.00} MB pero solo hay {freeMB:0.00} MB libres.", LogLevel.Error);
                    Log("  El proceso se ha PAUSADO automáticamente para que puedas liberar espacio en disco.", LogLevel.Warning);
                    Log("  Libera espacio en el disco de destino y pulsa 'Reanudar' cuando estés listo.", LogLevel.Info);

                    Pause();
                    _pauseEvent.Wait(cancellationToken);
                    freeSpace = GetFreeSpaceBytes(destDir);
                }

                string tempExtractDir = Path.Combine(destDir, $"_temp_extract_{Guid.NewGuid():N}");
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
                    DateTime lastProgressUpdate = DateTime.MinValue;

                    foreach (var pwd in passwordCandidates)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        _pauseEvent.Wait(cancellationToken);

                        try
                        {
                            FileSystemHelper.SafeDeleteDirectory(tempExtractDir);
                            Directory.CreateDirectory(tempExtractDir);

                            currentArchiveBytesExtracted = 0;
                            var readerOptions = new ReaderOptions { Password = pwd };

                            await Task.Run(() =>
                            {
                                using (var archiveObj = ArchiveFactory.OpenArchive(archive, readerOptions))
                                {
                                    foreach (var entry in archiveObj.Entries)
                                    {
                                        cancellationToken.ThrowIfCancellationRequested();
                                        _pauseEvent.Wait(cancellationToken);

                                        if (entry.IsDirectory) continue;

                                        string destinationPath = Path.Combine(tempExtractDir, entry.Key.Replace('/', Path.DirectorySeparatorChar));
                                        string dir = Path.GetDirectoryName(destinationPath);
                                        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                                        {
                                            Directory.CreateDirectory(dir);
                                        }

                                        using (var entryStream = entry.OpenEntryStream())
                                        using (var destStream = File.Create(destinationPath))
                                        {
                                            byte[] buffer = new byte[81920];
                                            int bytesRead;
                                            while ((bytesRead = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                                            {
                                                cancellationToken.ThrowIfCancellationRequested();
                                                _pauseEvent.Wait(cancellationToken);
                                                destStream.Write(buffer, 0, bytesRead);

                                                currentArchiveBytesExtracted += bytesRead;
                                                overallBytesExtracted += bytesRead;

                                                DateTime now = DateTime.Now;
                                                if ((now - lastProgressUpdate).TotalSeconds >= 0.5)
                                                {
                                                    lastProgressUpdate = now;

                                                    double currentPct = currentArchiveTotalBytes > 0
                                                        ? Math.Min(100.0, (currentArchiveBytesExtracted * 100.0) / currentArchiveTotalBytes)
                                                        : 100.0;

                                                    double overallPct = overallTotalBytes > 0
                                                        ? Math.Min(100.0, (overallBytesExtracted * 100.0) / overallTotalBytes)
                                                        : 100.0;

                                                    TriggerDetailedProgress(processedCount, eligibleArchives.Count, archiveName, currentPct, overallPct);
                                                }
                                            }
                                        }
                                    }
                                }
                            }, cancellationToken);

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
                            overallBytesExtracted -= currentArchiveBytesExtracted;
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
                        processedCount++;
                        OnProgress?.Invoke(processedCount, eligibleArchives.Count);
                        continue;
                    }

                    double overallPctFinal = overallTotalBytes > 0
                        ? Math.Min(100.0, (overallBytesExtracted * 100.0) / overallTotalBytes)
                        : 100.0;
                    TriggerDetailedProgress(processedCount, eligibleArchives.Count, archiveName, 100.0, overallPctFinal);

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

                processedCount++;
                OnProgress?.Invoke(processedCount, eligibleArchives.Count);
                double overallPctAfter = overallTotalBytes > 0
                    ? Math.Min(100.0, (overallBytesExtracted * 100.0) / overallTotalBytes)
                    : 100.0;
                TriggerDetailedProgress(processedCount, eligibleArchives.Count, archiveName, 100.0, overallPctAfter);
            }

            Log("\n=============================================", LogLevel.Header);
            Log("  PROCESO COMPLETADO CON EXITO", LogLevel.Header);
            Log("=============================================", LogLevel.Header);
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
