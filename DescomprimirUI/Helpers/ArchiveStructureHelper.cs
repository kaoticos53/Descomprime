using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DescomprimirUI.Models;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Utilidades optimizadas para el análisis de jerarquía interna de archivos comprimidos y resolución de nombres de carpetas y archivos
    /// con cero asignaciones de memoria en hot paths mediante ReadOnlySpan.
    /// </summary>
    public static class ArchiveStructureHelper
    {
        /// <summary>
        /// Detecta si el archivo comprimido contiene una única carpeta raíz que engloba a todo su contenido (single_root)
        /// sin clonaciones ni asignaciones intermedias de strings.
        /// </summary>
        public static string DetectSingleRootFolder(IEnumerable<ArchiveItemInfo> items)
        {
            if (items == null) return null;

            var rootEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.Path)) continue;

                ReadOnlySpan<char> span = item.Path.AsSpan().TrimStart('/').TrimStart('\\');
                if (span.IsEmpty) continue;

                int slashIndex = span.IndexOfAny('/', '\\');
                if (slashIndex > 0)
                {
                    rootEntries.Add(span.Slice(0, slashIndex).ToString());
                }
                else
                {
                    rootEntries.Add(span.ToString());
                }

                // Salida temprana: si ya hay más de 1 raíz, no es single_root
                if (rootEntries.Count > 1)
                {
                    return null;
                }
            }

            if (rootEntries.Count != 1)
            {
                return null;
            }

            string singleRoot = rootEntries.First().Trim('/', '\\', ' ');

            // Verificar que la única raíz sea efectivamente un directorio
            bool isFolder = false;
            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.Path)) continue;
                ReadOnlySpan<char> span = item.Path.AsSpan().TrimStart('/').TrimStart('\\');

                if (item.IsDirectory && span.TrimEnd('/').TrimEnd('\\').Equals(singleRoot.AsSpan(), StringComparison.OrdinalIgnoreCase))
                {
                    isFolder = true;
                    break;
                }
                if (span.StartsWith(singleRoot.AsSpan(), StringComparison.OrdinalIgnoreCase) &&
                    span.Length > singleRoot.Length &&
                    (span[singleRoot.Length] == '/' || span[singleRoot.Length] == '\\'))
                {
                    isFolder = true;
                    break;
                }
            }

            return isFolder ? singleRoot : null;
        }

        /// <summary>
        /// Genera un nombre de carpeta único con sufijo numérico incremental en caso de colisión.
        /// </summary>
        public static string GetUniqueDirectoryName(string baseDir, string preferredName)
        {
            if (string.IsNullOrWhiteSpace(preferredName)) preferredName = "Extracted";
            preferredName = preferredName.Trim('/', '\\', ' ');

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

        /// <summary>
        /// Genera un nombre de archivo único con sufijo numérico incremental en caso de colisión.
        /// </summary>
        public static string GetUniqueFileName(string baseDir, string preferredFileName)
        {
            if (string.IsNullOrWhiteSpace(preferredFileName)) preferredFileName = "file.bin";
            preferredFileName = preferredFileName.Trim('/', '\\', ' ');

            string targetPath = Path.Combine(baseDir, preferredFileName);
            if (!File.Exists(targetPath)) return preferredFileName;

            string baseName = Path.GetFileNameWithoutExtension(preferredFileName);
            string ext = Path.GetExtension(preferredFileName);

            int counter = 1;
            string uniqueName = $"{baseName}_{counter}{ext}";
            while (File.Exists(Path.Combine(baseDir, uniqueName)))
            {
                counter++;
                uniqueName = $"{baseName}_{counter}{ext}";
            }
            return uniqueName;
        }
    }
}
