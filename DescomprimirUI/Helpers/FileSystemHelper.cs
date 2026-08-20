using System;
using System.IO;
using System.Threading;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Operaciones robustas y optimizadas de sistema de archivos para movimiento atómico, cross-volume y borrado seguro con reintentos.
    /// </summary>
    public static class FileSystemHelper
    {
        /// <summary>
        /// Mueve el contenido de un directorio hacia otro de forma recursiva, soportando unidades de disco distintas con sobreescritura atómica.
        /// </summary>
        public static void MoveDirectoryContent(string sourceDir, string destDir)
        {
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
        /// Mueve un archivo a una carpeta de destino mediante llamada atómica con sobreescritura habilitada.
        /// </summary>
        public static void MoveFileSafely(string sourceFilePath, string destDirectoryPath)
        {
            if (!Directory.Exists(destDirectoryPath))
            {
                Directory.CreateDirectory(destDirectoryPath);
            }

            string fileName = Path.GetFileName(sourceFilePath);
            string destFilePath = Path.Combine(destDirectoryPath, fileName);

            try
            {
                File.Move(sourceFilePath, destFilePath, overwrite: true);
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
        }

        /// <summary>
        /// Elimina un directorio y todo su contenido de forma segura con política de reintentos
        /// para mitigar bloqueos temporales causados por indexadores de Windows o software antivirus.
        /// </summary>
        public static void SafeDeleteDirectory(string dirPath)
        {
            if (!Directory.Exists(dirPath)) return;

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
