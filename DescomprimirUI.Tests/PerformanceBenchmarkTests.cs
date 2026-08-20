using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using DescomprimirUI.Models;
using Xunit;
using Xunit.Abstractions;

namespace DescomprimirUI.Tests
{
    public class PerformanceBenchmarkTests
    {
        private readonly ITestOutputHelper _output;

        public PerformanceBenchmarkTests(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public async Task Benchmark_ParallelDecompression_ThroughputAndMemory()
        {
            // Arrange: Generar lote sintético de archivos ZIP en paralelo
            string testDir = Path.Combine(Path.GetTempPath(), "Descomprime_PerfTest_" + Guid.NewGuid().ToString("N"));
            string sourceDir = Path.Combine(testDir, "source");
            string destDir = Path.Combine(testDir, "dest");

            Directory.CreateDirectory(sourceDir);
            Directory.CreateDirectory(destDir);

            int fileCount = 20;
            int payloadSizePerFile = 256 * 1024; // 256 KB por archivo

            byte[] randomData = new byte[payloadSizePerFile];
            new Random(42).NextBytes(randomData);

            for (int i = 0; i < fileCount; i++)
            {
                string zipPath = Path.Combine(sourceDir, $"package_{i:00}.zip");
                using (var zipStream = new FileStream(zipPath, FileMode.Create))
                using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
                {
                    var entry = archive.CreateEntry($"document_{i}.dat", CompressionLevel.Fastest);
                    using (var entryStream = entry.Open())
                    {
                        entryStream.Write(randomData, 0, randomData.Length);
                    }
                }
            }

            var engine = new DecompressorEngine
            {
                ConfiguredLogLevel = AppLogLevel.ErrorsOnly,
                MaxDegreeOfParallelism = Environment.ProcessorCount
            };

            long memoryBefore = GC.GetTotalMemory(forceFullCollection: true);
            int gen0Before = GC.CollectionCount(0);
            int gen1Before = GC.CollectionCount(1);
            int gen2Before = GC.CollectionCount(2);

            var stopwatch = Stopwatch.StartNew();

            // Act
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await engine.RunDecompressionAsync(sourceDir, destDir, 50, cts.Token);

            stopwatch.Stop();

            long memoryAfter = GC.GetTotalMemory(forceFullCollection: false);
            int gen0After = GC.CollectionCount(0) - gen0Before;
            int gen1After = GC.CollectionCount(1) - gen1Before;
            int gen2After = GC.CollectionCount(2) - gen2Before;

            double elapsedSec = stopwatch.Elapsed.TotalSeconds;
            double totalMb = (fileCount * payloadSizePerFile) / (1024.0 * 1024.0);
            double throughputMbSec = totalMb / elapsedSec;
            double filesPerSec = fileCount / elapsedSec;

            _output.WriteLine($"=== RESULTADOS DE RENDIMIENTO (PARALELO - {Environment.ProcessorCount} HILOS) ===");
            _output.WriteLine($"Archivos procesados:    {fileCount}");
            _output.WriteLine($"Tiempo transcurrido:    {stopwatch.ElapsedMilliseconds} ms");
            _output.WriteLine($"Throughput:             {throughputMbSec:0.00} MB/s");
            _output.WriteLine($"Velocidad de archivos:  {filesPerSec:0.00} archivos/s");
            _output.WriteLine($"GC Collections (0/1/2): {gen0After} / {gen1After} / {gen2After}");
            _output.WriteLine($"Memoria Delta Heap:     {(memoryAfter - memoryBefore) / 1024.0:0.00} KB");

            // Assert
            Assert.True(stopwatch.ElapsedMilliseconds > 0);
            Assert.True(Directory.Exists(destDir));

            // Cleanup
            try { Directory.Delete(testDir, true); } catch { }
        }
    }
}
