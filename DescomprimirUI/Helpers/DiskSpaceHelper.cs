using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Utilidades para el cálculo robusto de espacio libre en disco local y rutas de red UNC mediante Win32 API.
    /// </summary>
    public static class DiskSpaceHelper
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetDiskFreeSpaceEx(
            string lpDirectoryName,
            out ulong lpFreeBytesAvailable,
            out ulong lpTotalNumberOfBytes,
            out ulong lpTotalNumberOfFreeBytes);

        /// <summary>
        /// Obtiene los bytes libres disponibles en la unidad donde reside la ruta especificada.
        /// </summary>
        public static ulong GetFreeSpaceBytes(string path)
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
            catch
            {
                return ulong.MaxValue;
            }
        }
    }
}
