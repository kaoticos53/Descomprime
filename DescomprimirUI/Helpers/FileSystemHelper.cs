using System;
using System.IO;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Operaciones robustas de sistema de archivos para movimiento cross-volume y borrado seguro.
    /// </summary>
    public static class FileSystemHelper
    {
        /// <summary>
        /// Mueve el contenido de un directorio hacia otro de forma recursiva, soportando unidades de disco distintas.
        /// </summary>
        public static void MoveDirectoryContent(string sourceDir, string destDir)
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

        /// <summary>
        /// Mueve un archivo a una carpeta de destino asegurando la eliminación previa si ya existiera en el destino.
        /// </summary>
        public static void MoveFileSafely(string sourceFilePath, string destDirectoryPath)
        {
            if (!Directory.Exists(destDirectoryPath))
            {
                Directory.CreateDirectory(destDirectoryPath);
            }

            string fileName = Path.GetFileName(sourceFilePath);
            string destFilePath = Path.Combine(destDirectoryPath, fileName);

            if (File.Exists(destFilePath))
            {
                File.Delete(destFilePath);
            }

            File.Move(sourceFilePath, destFilePath);
        }

        /// <summary>
        /// Elimina un directorio y todo su contenido de forma segura ignorando excepciones transitorias.
        /// </summary>
        public static void SafeDeleteDirectory(string dirPath)
        {
            if (Directory.Exists(dirPath))
            {
                try
                {
                    Directory.Delete(dirPath, true);
                }
                catch
                {
                    // Silencioso ante bloqueos temporales de indexación o antivirus
                }
            }
        }
    }
}
