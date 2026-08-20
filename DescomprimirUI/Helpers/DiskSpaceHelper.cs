using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Utilidades para el cálculo robusto de espacio libre en disco local y rutas de red UNC mediante Win32 API
    /// con caché de expiración rápida (1000ms) para evitar contención de bloqueos a nivel de kernel en entornos altamente concurrentes.
    /// </summary>
    public static class DiskSpaceHelper
    {
        private static readonly ConcurrentDictionary<string, (ulong FreeBytes, long TimestampTicks)> Cache =
            new ConcurrentDictionary<string, (ulong, long)>(StringComparer.OrdinalIgnoreCase);

        private const long CacheTtlTicks = 1000 * TimeSpan.TicksPerMillisecond; // 1000 ms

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
        public static ulong GetFreeSpaceBytes(string path, bool forceRefresh = false)
        {
            if (string.IsNullOrEmpty(path)) return ulong.MaxValue;

            string absPath = Path.GetFullPath(path);
            string root = Path.GetPathRoot(absPath) ?? absPath;
            long now = DateTime.UtcNow.Ticks;

            if (!forceRefresh && Cache.TryGetValue(root, out var cached))
            {
                if (now - cached.TimestampTicks < CacheTtlTicks)
                {
                    return cached.FreeBytes;
                }
            }

            ulong freeBytes = QueryFreeSpaceDirect(absPath, root);
            Cache[root] = (freeBytes, now);
            return freeBytes;
        }

        private static ulong QueryFreeSpaceDirect(string absPath, string root)
        {
            if (GetDiskFreeSpaceEx(absPath, out ulong freeBytes, out _, out _))
            {
                return freeBytes;
            }

            try
            {
                if (root.StartsWith(@"\\", StringComparison.OrdinalIgnoreCase))
                {
                    return ulong.MaxValue;
                }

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
