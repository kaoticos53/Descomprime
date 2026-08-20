namespace DescomprimirUI.Models
{
    /// <summary>
    /// Representa un elemento (archivo o carpeta) contenido dentro de un archivo comprimido.
    /// </summary>
    public class ArchiveItemInfo
    {
        public string Path { get; set; }
        public long Size { get; set; }
        public bool IsDirectory { get; set; }
    }
}
