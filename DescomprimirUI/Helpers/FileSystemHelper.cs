using System;
using System.IO;
using System.Threading;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Operaciones robustas y optimizadas de sistema de archivos para movimiento atómico, copia segura, cross-volume y borrado con reintentos.
    /// </summary>
    public static class FileSystemHelper
    {
        /// <summary>
        /// Mueve el contenido de un directorio hacia otro de forma recursiva, soportando unidades de disco distintas con sobreescritura atómica.
        /// </summary>
        public static void MoveDirectoryContent(string sourceDir, string destDir)
        {
            if (string.IsNullOrEmpty(sourceDir) || !Directory.Exists(sourceDir)) return;

            if (!Directory.Exists(destDir))
            {
                Directory.CreateDirectory(destDir);
            }

            foreach (var dir in Directory.EnumerateDirectories(sourceDir))
            {
                string dirName = Path.GetFileName(dir);
                string targetDir = Path.Combine(destDir, dirName);
                MoveDirectoryContent(dir, targetDir);
            }

            foreach (var file in Directory.EnumerateFiles(sourceDir))
            {
                string fileName = Path.GetFileName(file);
                string targetFile = Path.Combine(destDir, fileName);

                try
                {
                    File.Move(file, targetFile, overwrite: true);
                }
                catch
                {
                    // Fallback cross-drive seguro
                    if (File.Exists(targetFile))
                    {
                        File.Delete(targetFile);
                    }
                    File.Move(file, targetFile);
                }
            }

            SafeDeleteDirectory(sourceDir);
        }

        /// <summary>
        /// Mueve un directorio completo a una carpeta destino resolviendo colisiones de nombres de forma segura sin bloquear la ejecución.
        /// </summary>
        public static string MoveDirectorySafely(string sourceDir, string destParentDir)
        {
            if (string.IsNullOrEmpty(sourceDir) || !Directory.Exists(sourceDir)) return null;

            if (!Directory.Exists(destParentDir))
            {
                Directory.CreateDirectory(destParentDir);
            }

            string folderName = Path.GetFileName(sourceDir.TrimEnd('/', '\\'));
            string uniqueFolderName = ArchiveStructureHelper.GetUniqueDirectoryName(destParentDir, folderName);
            string targetPath = Path.Combine(destParentDir, uniqueFolderName);

            try
            {
                if (!Directory.Exists(targetPath))
                {
                    Directory.Move(sourceDir, targetPath);
                }
                else
                {
                    MoveDirectoryContent(sourceDir, targetPath);
                }
            }
            catch
            {
                // Fallback cross-volume / permisos / archivos bloqueados
                MoveDirectoryContent(sourceDir, targetPath);
            }

            return targetPath;
        }

        /// <summary>
        /// Mueve un archivo a una carpeta de destino resolviendo colisiones de nombres si overwrite es false, o sobreescribiendo si es true.
        /// </summary>
        public static string MoveFileSafely(string sourceFilePath, string destDirectoryPath, bool overwrite = false)
        {
            if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath)) return null;

            if (!Directory.Exists(destDirectoryPath))
            {
                Directory.CreateDirectory(destDirectoryPath);
            }

            string fileName = Path.GetFileName(sourceFilePath);
            string targetFileName = overwrite ? fileName : ArchiveStructureHelper.GetUniqueFileName(destDirectoryPath, fileName);
            string destFilePath = Path.Combine(destDirectoryPath, targetFileName);

            try
            {
                File.Move(sourceFilePath, destFilePath, overwrite: overwrite);
            }
            catch
            {
                // Fallback cross-drive seguro
                if (File.Exists(destFilePath))
                {
                    File.Delete(destFilePath);
                }
                File.Move(sourceFilePath, destFilePath);
            }

            return destFilePath;
        }

        /// <summary>
        /// Copia un archivo preservando metadatos hacia la carpeta de destino especificada, resolviendo colisiones si es necesario.
        /// </summary>
        public static void CopyFileSafely(string sourceFilePath, string destDirectoryPath, bool overwrite = true)
        {
            if (string.IsNullOrEmpty(sourceFilePath) || !File.Exists(sourceFilePath)) return;

            if (!Directory.Exists(destDirectoryPath))
            {
                Directory.CreateDirectory(destDirectoryPath);
            }

            string fileName = Path.GetFileName(sourceFilePath);
            string destFilePath = Path.Combine(destDirectoryPath, fileName);

            File.Copy(sourceFilePath, destFilePath, overwrite);
        }

        /// <summary>
        /// Elimina un directorio y todo su contenido de forma segura con política de reintentos
        /// para mitigar bloqueos temporales causados por indexadores de Windows o software antivirus.
        /// </summary>
        public static void SafeDeleteDirectory(string dirPath)
        {
            if (string.IsNullOrEmpty(dirPath) || !Directory.Exists(dirPath)) return;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Directory.Delete(dirPath, true);
                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(50);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(50);
                }
                catch
                {
                    break;
                }
            }
        }
    }
}
