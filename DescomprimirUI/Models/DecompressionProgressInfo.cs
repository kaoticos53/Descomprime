namespace DescomprimirUI.Models
{
    /// <summary>
    /// Información detallada del progreso de la descompresión actual y global.
    /// </summary>
    public class DecompressionProgressInfo
    {
        public int ProcessedArchivesCount { get; set; }
        public int TotalArchivesCount { get; set; }
        public string CurrentArchiveName { get; set; }
        public double CurrentArchivePercentage { get; set; }
        public double OverallPercentage { get; set; }
    }
}
