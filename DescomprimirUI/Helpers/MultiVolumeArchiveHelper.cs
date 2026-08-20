using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DescomprimirUI.Helpers
{
    /// <summary>
    /// Utilidades optimizadas para el análisis de extensiones comprimidas, detección de partes primarias/secundarias y agrupación multi-volumen.
    /// Utiliza Source Generated Regexes de .NET 10 para cero asignaciones y máxima velocidad en CPU.
    /// </summary>
    public static partial class MultiVolumeArchiveHelper
    {
        private static readonly HashSet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz", ".iso", ".cbz", ".cbr"
        };

        [GeneratedRegex(@"\.7z\.\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SzMultiVolumeRegex();

        [GeneratedRegex(@"\.part(\d+)\.rar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex RarPartMatchRegex();

        [GeneratedRegex(@"^(.*)\.part\d+\.rar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex RarPartPrefixRegex();

        [GeneratedRegex(@"^(.*)\.7z\.001$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SzFirstVolumeRegex();

        [GeneratedRegex(@"^\.r\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex OldRarVolumeRegex();

        [GeneratedRegex(@"^\.z\d+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex OldZipVolumeRegex();

        /// <summary>
        /// Determina si un archivo es un comprimido soportado y es apto como punto de inicio de descompresión (no es parte secundaria).
        /// </summary>
        public static bool IsSupportedPrimaryArchive(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string ext = Path.GetExtension(filePath);
            bool is7zSplit = filePath.EndsWith(".7z.001", StringComparison.OrdinalIgnoreCase);
            return (SupportedExtensions.Contains(ext) || is7zSplit) && !IsSecondaryPart(filePath);
        }

        /// <summary>
        /// Identifica si el archivo corresponde a un volumen secundario (.part02.rar, .7z.002, .r01, .z01, etc.).
        /// </summary>
        public static bool IsSecondaryPart(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return false;
            string ext = Path.GetExtension(filePath);
            string name = Path.GetFileName(filePath);

            // 7z multi-volumen: .7z.002, .7z.003...
            if (SzMultiVolumeRegex().IsMatch(name) && !name.EndsWith(".7z.001", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // RAR dividido moderno (.part02.rar, .part03.rar, etc.)
            var rarMatch = RarPartMatchRegex().Match(name);
            if (rarMatch.Success)
            {
                if (int.TryParse(rarMatch.Groups[1].Value, out int partNum) && partNum != 1)
                {
                    return true;
                }
            }

            // RAR dividido clásico (.r00, .r01, .r02...)
            if (OldRarVolumeRegex().IsMatch(ext))
            {
                return true;
            }

            // ZIP dividido clásico (.z01, .z02...)
            if (OldZipVolumeRegex().IsMatch(ext))
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Busca todas las partes físicas asociadas a un archivo multi-volumen principal.
        /// </summary>
        public static List<string> FindAllParts(string primaryFilePath)
        {
            var parts = new List<string> { primaryFilePath };
            var fileInfo = new FileInfo(primaryFilePath);
            var parentDir = fileInfo.DirectoryName;
            var name = fileInfo.Name;
            var ext = fileInfo.Extension;

            if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) return parts;

            var rarMatch = RarPartPrefixRegex().Match(name);
            if (rarMatch.Success)
            {
                string prefix = rarMatch.Groups[1].Value;
                var siblings = Directory.EnumerateFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibName = Path.GetFileName(sibling);
                    if (Regex.IsMatch(sibName, "^" + Regex.Escape(prefix) + @"\.part\d+\.rar$", RegexOptions.IgnoreCase))
                    {
                        if (!parts.Contains(sibling, StringComparer.OrdinalIgnoreCase))
                        {
                            parts.Add(sibling);
                        }
                    }
                }
            }
            else if (name.EndsWith(".7z.001", StringComparison.OrdinalIgnoreCase))
            {
                var szMatch = SzFirstVolumeRegex().Match(name);
                if (szMatch.Success)
                {
                    string prefix = szMatch.Groups[1].Value;
                    var siblings = Directory.EnumerateFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                    foreach (var sibling in siblings)
                    {
                        var sibName = Path.GetFileName(sibling);
                        if (Regex.IsMatch(sibName, "^" + Regex.Escape(prefix) + @"\.7z\.\d+$", RegexOptions.IgnoreCase))
                        {
                            if (!parts.Contains(sibling, StringComparer.OrdinalIgnoreCase))
                            {
                                parts.Add(sibling);
                            }
                        }
                    }
                }
            }
            else if (ext.Equals(".rar", StringComparison.OrdinalIgnoreCase))
            {
                string prefix = Path.GetFileNameWithoutExtension(primaryFilePath);
                var siblings = Directory.EnumerateFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibExt = Path.GetExtension(sibling);
                    var sibPrefix = Path.GetFileNameWithoutExtension(sibling);
                    if (string.Compare(sibPrefix, prefix, StringComparison.OrdinalIgnoreCase) == 0 && OldRarVolumeRegex().IsMatch(sibExt))
                    {
                        if (!parts.Contains(sibling, StringComparer.OrdinalIgnoreCase))
                        {
                            parts.Add(sibling);
                        }
                    }
                }
            }
            else if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string prefix = Path.GetFileNameWithoutExtension(primaryFilePath);
                var siblings = Directory.EnumerateFiles(parentDir, "*.*", SearchOption.TopDirectoryOnly);
                foreach (var sibling in siblings)
                {
                    var sibExt = Path.GetExtension(sibling);
                    var sibPrefix = Path.GetFileNameWithoutExtension(sibling);
                    if (string.Compare(sibPrefix, prefix, StringComparison.OrdinalIgnoreCase) == 0 && OldZipVolumeRegex().IsMatch(sibExt))
                    {
                        if (!parts.Contains(sibling, StringComparer.OrdinalIgnoreCase))
                        {
                            parts.Add(sibling);
                        }
                    }
                }
            }

            return parts;
        }

        /// <summary>
        /// Obtiene un nombre base limpio despojando extensiones compuestas (.part1.rar, .7z.001, etc.).
        /// </summary>
        public static string GetCleanArchiveBaseName(string filePath)
        {
            string name = Path.GetFileName(filePath);
            var rarMatch = RarPartPrefixRegex().Match(name);
            if (rarMatch.Success) return rarMatch.Groups[1].Value;

            var szMatch = SzFirstVolumeRegex().Match(name);
            if (szMatch.Success) return szMatch.Groups[1].Value;

            return Path.GetFileNameWithoutExtension(filePath);
        }
    }
}
