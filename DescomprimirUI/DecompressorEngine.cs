using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace DescomprimirUI
{
    public class DecompressorEngine
    {
        public event Action<string, LogLevel> OnLog;
        public event Action<int, int> OnProgress;
        public event Action<DecompressionProgressInfo> OnDetailedProgress;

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

        public DecompressorEngine()
        {
        }

        // Win32 API para obtener espacio libre en disco de forma robusta (sostiene rutas locales y de red UNC)
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceEx(
            string lpDirectoryName,
            out ulong lpFreeBytesAvailable,
            out ulong lpTotalNumberOfBytes,
            out ulong lpTotalNumberOfFreeBytes);

        private void Log(string message, LogLevel level = LogLevel.Info)
        {
            OnLog?.Invoke(message, level);
        }

        public ulong GetFreeSpaceBytes(string path)
        {
            string absPath = Path.GetFullPath(path);
            if (GetDiskFreeSpaceEx(absPath, out ulong freeBytes, out _, out _))
            {
                return freeBytes;
            }

            try
            {
                string root = Path.GetPathRoot(absPath);
                var drive = new DriveInfo(root);
                return (ulong)drive.AvailableFreeSpace;
            }
            catch (Exception ex)
            {
                Log($"No se pudo verificar el espacio en disco para '{absPath}': {ex.Message}. Se asumirá espacio ilimitado.", LogLevel.Warning);
                return ulong.MaxValue;
            }
        }

        private static bool IsSecondaryPart(string filePath)
        {
            string ext = Path.GetExtension(filePath).ToLower();
            string name = Path.GetFileName(filePath).ToLower();

            // 7z dividido: .7z.002, .7z.003...
            if (Regex.IsMatch(name, @"\.7z\.\d+$") && !name.EndsWith(".7z.001"))
            {
                return true;
            }
            // rar dividido moderno
            var rarMatch = Regex.Match(name, @"\.part(\d+)\.rar$");
            if (rarMatch.Success)
            {
                if (int.TryParse(rarMatch.Groups[1].Value, out int partNum) && partNum != 1)
                {
                    return true;
                }
            }
            // rar dividido antiguo
            if (Regex.IsMatch(ext, @"^\.r\d{2,}$"))
            {
                return true;
            }
            // zip dividido
            if (Regex.IsMatch(ext, @"^\.z\d{2,}$"))
            {
                return true;
            }
            return false;
        }

        private List<string> GetArchiveParts(string mainFilePath)
        {
            var parts = new List<string> { mainFilePath };
            var fileInfo = new FileInfo(mainFilePath);
            var parentDir = fileInfo.DirectoryName;
            var name = fileInfo.Name;
            var ext = fileInfo.Extension.ToLower();

            if (string.IsNullOrEmpty(parentDir)) return parts;

            var rarMatch = Regex.Match(name, @"^(.*)\.part\d+\.rar$", RegexOptions.IgnoreCase);
            if (rarMatch.Success)
            {
                string prefix = rarMatch.Groups[1].Value;
                var siblings = Directory.GetFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibName = Path.GetFileName(sibling);
                    if (Regex.IsMatch(sibName, "^" + Regex.Escape(prefix) + @"\.part\d+\.rar$", RegexOptions.IgnoreCase))
                    {
                        if (string.Compare(sibling, mainFilePath, StringComparison.OrdinalIgnoreCase) != 0)
                        {
                            parts.Add(sibling);
                        }
                    }
                }
            }
            var szMatch = Regex.Match(name, @"^(.*)\.7z\.001$", RegexOptions.IgnoreCase);
            if (szMatch.Success)
            {
                string prefix = szMatch.Groups[1].Value;
                var siblings = Directory.GetFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibName = Path.GetFileName(sibling);
                    if (Regex.IsMatch(sibName, "^" + Regex.Escape(prefix) + @"\.7z\.\d+$", RegexOptions.IgnoreCase))
                    {
                        if (string.Compare(sibling, mainFilePath, StringComparison.OrdinalIgnoreCase) != 0)
                        {
                            parts.Add(sibling);
                        }
                    }
                }
            }
            else if (ext == ".rar")
            {
                string prefix = Path.GetFileNameWithoutExtension(mainFilePath);
                var siblings = Directory.GetFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibExt = Path.GetExtension(sibling).ToLower();
                    var sibPrefix = Path.GetFileNameWithoutExtension(sibling);
                    if (string.Compare(sibPrefix, prefix, StringComparison.OrdinalIgnoreCase) == 0 && Regex.IsMatch(sibExt, @"^\.r\d{2,}$"))
                    {
                        parts.Add(sibling);
                    }
                }
            }
            else if (ext == ".zip")
            {
                string prefix = Path.GetFileNameWithoutExtension(mainFilePath);
                var siblings = Directory.GetFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibExt = Path.GetExtension(sibling).ToLower();
                    var sibPrefix = Path.GetFileNameWithoutExtension(sibling);
                    if (string.Compare(sibPrefix, prefix, StringComparison.OrdinalIgnoreCase) == 0 && Regex.IsMatch(sibExt, @"^\.z\d{2,}$"))
                    {
                        parts.Add(sibling);
                    }
                }
            }

            return parts;
        }

        private static string GetCleanArchiveBaseName(string filePath)
        {
            string name = Path.GetFileName(filePath);
            var rarMatch = Regex.Match(name, @"^(.*)\.part\d+\.rar$", RegexOptions.IgnoreCase);
            if (rarMatch.Success) return rarMatch.Groups[1].Value;

            var szMatch = Regex.Match(name, @"^(.*)\.7z\.001$", RegexOptions.IgnoreCase);
            if (szMatch.Success) return szMatch.Groups[1].Value;

            return Path.GetFileNameWithoutExtension(filePath);
        }

        private List<ArchiveItemInfo> GetArchiveItems(string archivePath)
        {
            var items = new List<ArchiveItemInfo>();
            using (var archive = ArchiveFactory.OpenArchive(archivePath))
            {
                foreach (var entry in archive.Entries)
                {
                    items.Add(new ArchiveItemInfo
                    {
                        Path = entry.Key,
                        Size = entry.Size,
                        IsDirectory = entry.IsDirectory
                    });
                }
            }
            return items;
        }

        private static string GetArchiveRootStructure(List<ArchiveItemInfo> items)
        {
            if (items.Count == 0) return null;

            var rootNames = new List<string>();
            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.Path)) continue;

                string normalized = item.Path.Replace('\\', '/');
                string[] parts = normalized.Split('/');
                if (parts.Length > 0 && !string.IsNullOrEmpty(parts[0]))
                {
                    rootNames.Add(parts[0]);
                }
            }

            var uniqueRoots = rootNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (uniqueRoots.Count != 1) return null;

            string singleRoot = uniqueRoots[0];
            bool isFolder = false;

            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.Path)) continue;

                string normalized = item.Path.Replace('\\', '/');
                if (string.Compare(normalized, singleRoot, StringComparison.OrdinalIgnoreCase) == 0 && item.IsDirectory)
                {
                    isFolder = true;
                    break;
                }
                if (normalized.StartsWith(singleRoot + "/", StringComparison.OrdinalIgnoreCase))
                {
                    isFolder = true;
                    break;
                }
            }

            return isFolder ? singleRoot : null;
        }

        private static string GetUniqueDirectoryName(string baseDir, string preferredName)
        {
            string targetPath = Path.Combine(baseDir, preferredName);
            if (!Directory.Exists(targetPath)) return preferredName;

            int counter = 1;
            string uniqueName = $"{preferredName}_{counter}";
            while (Directory.Exists(Path.Combine(baseDir, uniqueName)))
            {
                counter++;
                uniqueName = $"{preferredName}_{counter}";
            }
            return uniqueName;
        }

        private static void MoveDirectoryContent(string sourceDir, string destDir)
        {
            if (!Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                string dirName = Path.GetFileName(dir);
                string targetDir = Path.Combine(destDir, dirName);
                MoveDirectoryContent(dir, targetDir);
            }

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string fileName = Path.GetFileName(file);
                string targetFile = Path.Combine(destDir, fileName);
                if (File.Exists(targetFile))
                {
                    File.Delete(targetFile);
                }
                File.Move(file, targetFile);
            }

            Directory.Delete(sourceDir, true);
        }

        public async Task RunDecompressionAsync(string sourceDir, string destDir, int bufferMb, CancellationToken cancellationToken)
        {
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

            var archiveExtensions = new HashSet<string> { ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2" };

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

                string ext = Path.GetExtension(file).ToLower();
                bool isFirstVolume = file.EndsWith(".7z.001", StringComparison.OrdinalIgnoreCase);

                if ((archiveExtensions.Contains(ext) || isFirstVolume) && !IsSecondaryPart(file))
                {
                    eligibleArchives.Add(file);
                }
            }

            if (eligibleArchives.Count == 0)
            {
                Log("No se encontraron archivos comprimidos para procesar.", LogLevel.Warning);
                return;
            }

            Log($"Se encontraron {eligibleArchives.Count} archivos comprimidos principales a procesar.", LogLevel.Info);

            // Pre-escaneo para calcular el total global y cachear los elementos
            long overallTotalBytes = 0;
            var archiveItemsCache = new Dictionary<string, List<ArchiveItemInfo>>();

            Log("Pre-escaneando archivos comprimidos para calcular tamaño global...", LogLevel.Info);
            foreach (var archive in eligibleArchives)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var items = GetArchiveItems(archive);
                    archiveItemsCache[archive] = items;
                    foreach (var item in items)
                    {
                        if (!item.IsDirectory)
                        {
                            overallTotalBytes += item.Size;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"  [Aviso] No se pudo leer '{Path.GetFileName(archive)}' durante pre-escaneo: {ex.Message}", LogLevel.Warning);
                }
            }

            long overallBytesExtracted = 0;
            int processedCount = 0;
            
            // Inicialización de progreso en UI
            OnProgress?.Invoke(0, eligibleArchives.Count);
            TriggerDetailedProgress(processedCount, eligibleArchives.Count, "Iniciando...", 0, 0);

            DateTime lastProgressUpdate = DateTime.MinValue;

            foreach (var archive in eligibleArchives)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string archiveName = Path.GetFileName(archive);
                Log($"\nProcesando: {archive}", LogLevel.Info);

                var parts = GetArchiveParts(archive);
                if (parts.Count > 1)
                {
                    Log($"  Detectado archivo multi-parte. Partes encontradas ({parts.Count}):", LogLevel.Info);
                    foreach (var part in parts)
                    {
                        Log($"    - {Path.GetFileName(part)}", LogLevel.Info);
                    }
                }

                List<ArchiveItemInfo> items;
                if (archiveItemsCache.ContainsKey(archive))
                {
                    items = archiveItemsCache[archive];
                }
                else
                {
                    try
                    {
                        items = GetArchiveItems(archive);
                    }
                    catch (Exception ex)
                    {
                        Log($"  [ERROR] No se pudo leer el archivo: {ex.Message}", LogLevel.Error);
                        continue;
                    }
                }

                long currentArchiveTotalBytes = 0;
                foreach (var item in items)
                {
                    if (!item.IsDirectory)
                    {
                        currentArchiveTotalBytes += item.Size;
                    }
                }

                long requiredSpaceBytes = currentArchiveTotalBytes + (bufferMb * 1024 * 1024);
                ulong freeSpaceBytes = GetFreeSpaceBytes(destDir);

                string sizeText;
                if (currentArchiveTotalBytes >= 1024 * 1024 * 1024)
                {
                    sizeText = $"{Math.Round(currentArchiveTotalBytes / (1024.0 * 1024.0 * 1024.0), 2)} GB";
                }
                else if (currentArchiveTotalBytes >= 1024 * 1024)
                {
                    sizeText = $"{Math.Round(currentArchiveTotalBytes / (1024.0 * 1024.0), 2)} MB";
                }
                else if (currentArchiveTotalBytes >= 1024)
                {
                    sizeText = $"{Math.Round(currentArchiveTotalBytes / 1024.0, 2)} KB";
                }
                else
                {
                    sizeText = $"{currentArchiveTotalBytes} Bytes";
                }

                double freeSpaceMb = Math.Round(freeSpaceBytes / (1024.0 * 1024.0), 2);

                Log($"  Contenido: {items.Count} elementos ({sizeText} aprox. descomprimidos)");
                Log($"  Espacio libre en destino: {freeSpaceMb} MB");

                if (freeSpaceBytes < (ulong)requiredSpaceBytes)
                {
                    Log("  [CRITICO] Espacio en disco insuficiente en el destino.", LogLevel.Error);
                    Log($"  Requerido (incluyendo buffer de {bufferMb} MB): {Math.Round(requiredSpaceBytes / (1024.0 * 1024.0), 2)} MB", LogLevel.Error);
                    Log($"  Disponible: {freeSpaceMb} MB", LogLevel.Error);
                    Log("  La ejecucion se detiene para evitar errores.", LogLevel.Error);
                    Log("=============================================", LogLevel.Header);
                    return;
                }

                string cleanBaseName = GetCleanArchiveBaseName(archive);
                string singleRootFolder = GetArchiveRootStructure(items);

                string tempDirName = "temp_extract_" + Guid.NewGuid().ToString("N");
                string tempExtractDir = Path.Combine(destDir, tempDirName);
                Directory.CreateDirectory(tempExtractDir);

                Log("  Extrayendo...");
                try
                {
                    var startTime = DateTime.Now;
                    long currentArchiveBytesExtracted = 0;

                    // Extraer nativamente con SharpCompress y reportar progreso manual
                    await Task.Run(() =>
                    {
                        using (var openedArchive = ArchiveFactory.OpenArchive(archive))
                        {
                            foreach (var entry in openedArchive.Entries)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (entry.IsDirectory) continue;

                                string cleanKey = entry.Key.Replace('\\', '/');
                                string targetPath = Path.Combine(tempExtractDir, cleanKey);

                                string entryDirName = Path.GetDirectoryName(targetPath);
                                if (!string.IsNullOrEmpty(entryDirName) && !Directory.Exists(entryDirName))
                                {
                                    Directory.CreateDirectory(entryDirName);
                                }

                                using (var entryStream = entry.OpenEntryStream())
                                using (var destStream = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920))
                                {
                                    byte[] buffer = new byte[81920];
                                    int bytesRead;
                                    while ((bytesRead = entryStream.Read(buffer, 0, buffer.Length)) > 0)
                                    {
                                        cancellationToken.ThrowIfCancellationRequested();
                                        destStream.Write(buffer, 0, bytesRead);

                                        currentArchiveBytesExtracted += bytesRead;
                                        overallBytesExtracted += bytesRead;

                                        // Throttling: Actualizar progreso solo una vez por segundo
                                        DateTime now = DateTime.Now;
                                        if ((now - lastProgressUpdate).TotalSeconds >= 1.0)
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

                    // Forzar reporte de progreso al 100% para este archivo al finalizar
                    double overallPctFinal = overallTotalBytes > 0
                        ? Math.Min(100.0, (overallBytesExtracted * 100.0) / overallTotalBytes)
                        : 100.0;
                    TriggerDetailedProgress(processedCount, eligibleArchives.Count, archiveName, 100.0, overallPctFinal);

                    var endTime = DateTime.Now;
                    double duration = Math.Round((endTime - startTime).TotalSeconds, 2);
                    Log($"  [EXITO] Extraccion completada con exito en {duration} segundos.", LogLevel.Success);

                    if (singleRootFolder != null)
                    {
                        string extractedSourceDir = Path.Combine(tempExtractDir, singleRootFolder);
                        string uniqueName = GetUniqueDirectoryName(destDir, singleRootFolder);
                        string finalDestDir = Path.Combine(destDir, uniqueName);

                        if (string.Compare(uniqueName, singleRootFolder, StringComparison.OrdinalIgnoreCase) != 0)
                        {
                            Log($"  [RENOMBRADO] La carpeta '{singleRootFolder}' ya existe. Renombrando a '{uniqueName}'.", LogLevel.Warning);
                        }
                        else
                        {
                            Log($"  Estructura: Usando la carpeta raiz '{singleRootFolder}'.");
                        }

                        MoveDirectoryContent(extractedSourceDir, finalDestDir);
                        Directory.Delete(tempExtractDir, true);
                    }
                    else
                    {
                        string uniqueName = GetUniqueDirectoryName(destDir, cleanBaseName);
                        string finalDestDir = Path.Combine(destDir, uniqueName);

                        if (string.Compare(uniqueName, cleanBaseName, StringComparison.OrdinalIgnoreCase) != 0)
                        {
                            Log($"  [RENOMBRADO] La carpeta '{cleanBaseName}' ya existe. Renombrando a '{uniqueName}'.", LogLevel.Warning);
                        }
                        else
                        {
                            Log($"  Estructura: Creando la carpeta '{cleanBaseName}'.");
                        }

                        MoveDirectoryContent(tempExtractDir, finalDestDir);
                    }

                    string archiveDir = Path.GetDirectoryName(archive);
                    string doneFolder = Path.Combine(archiveDir, "done");
                    if (!Directory.Exists(doneFolder))
                    {
                        Directory.CreateDirectory(doneFolder);
                    }

                    foreach (var part in parts)
                    {
                        string destPartPath = Path.Combine(doneFolder, Path.GetFileName(part));
                        if (File.Exists(destPartPath))
                        {
                            File.Delete(destPartPath);
                        }
                        Log($"  Moviendo '{Path.GetFileName(part)}' a 'done'...");
                        File.Move(part, destPartPath);
                    }
                }
                catch (OperationCanceledException)
                {
                    Log("  [CANCELADO] Extraccion cancelada.", LogLevel.Warning);
                    if (Directory.Exists(tempExtractDir))
                    {
                        try { Directory.Delete(tempExtractDir, true); } catch { }
                    }
                    throw;
                }
                catch (Exception ex)
                {
                    Log($"  [ERROR] Falló la extracción del archivo: {ex.Message}", LogLevel.Error);
                    if (Directory.Exists(tempExtractDir))
                    {
                        try { Directory.Delete(tempExtractDir, true); } catch { }
                    }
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

    public class DecompressionProgressInfo
    {
        public int ProcessedArchivesCount { get; set; }
        public int TotalArchivesCount { get; set; }
        public string CurrentArchiveName { get; set; }
        public double CurrentArchivePercentage { get; set; }
        public double OverallPercentage { get; set; }
    }
}
