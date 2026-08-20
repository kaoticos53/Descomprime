using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DescomprimirUI.Models;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Utilidades para el análisis de jerarquía interna de archivos comprimidos y resolución de nombres de carpetas.
    /// </summary>
    public static class ArchiveStructureHelper
    {
        /// <summary>
        /// Detecta si el archivo comprimido contiene una única carpeta raíz que engloba a todo su contenido (single_root).
        /// </summary>
        public static string DetectSingleRootFolder(IEnumerable<ArchiveItemInfo> items)
        {
            if (items == null) return null;

            var rootEntries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.Path)) continue;

                string normalized = item.Path.Replace('\\', '/').TrimStart('/');
                if (string.IsNullOrEmpty(normalized)) continue;

                int slashIndex = normalized.IndexOf('/');
                if (slashIndex > 0)
                {
                    rootEntries.Add(normalized.Substring(0, slashIndex));
                }
                else
                {
                    rootEntries.Add(normalized);
                }
            }

            if (rootEntries.Count != 1)
            {
                return null;
            }

            string singleRoot = rootEntries.First();

            // Verificar que la única raíz sea efectivamente un directorio
            bool isFolder = false;
            foreach (var item in items)
            {
                if (string.IsNullOrEmpty(item.Path)) continue;
                string normalized = item.Path.Replace('\\', '/').TrimStart('/');

                if (item.IsDirectory && string.Equals(normalized.TrimEnd('/'), singleRoot, StringComparison.OrdinalIgnoreCase))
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

        /// <summary>
        /// Genera un nombre de carpeta único con sufijo numérico incremental en caso de colisión.
        /// </summary>
        public static string GetUniqueDirectoryName(string baseDir, string preferredName)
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
    }
}
