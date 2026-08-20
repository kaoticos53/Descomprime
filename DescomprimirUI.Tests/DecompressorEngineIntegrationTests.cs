using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using DescomprimirUI;
using DescomprimirUI.Helpers;
using DescomprimirUI.Models;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class DecompressorEngineIntegrationTests : IDisposable
    {
        private readonly string _testRoot;
        private readonly string _sourceDir;
        private readonly string _destDir;

        public DecompressorEngineIntegrationTests()
        {
            _testRoot = Path.Combine(Path.GetTempPath(), "decompress_e2e_" + Guid.NewGuid().ToString("N"));
            _sourceDir = Path.Combine(_testRoot, "source");
            _destDir = Path.Combine(_testRoot, "dest");

            Directory.CreateDirectory(_sourceDir);
            Directory.CreateDirectory(_destDir);
        }

        public void Dispose()
        {
            FileSystemHelper.SafeDeleteDirectory(_testRoot);
        }

        private void CreateSampleZipArchive(string zipFilePath, Dictionary<string, string> entries)
        {
            using (var zipStream = new FileStream(zipFilePath, FileMode.Create))
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create))
            {
                foreach (var kvp in entries)
                {
                    var entry = archive.CreateEntry(kvp.Key, CompressionLevel.Fastest);
                    using (var writer = new StreamWriter(entry.Open()))
                    {
                        writer.Write(kvp.Value);
                    }
                }
            }
        }

        [Fact]
        public async Task RunDecompressionAsync_SingleRootZip_ExtractsDirectlyAndMovesToDone()
        {
            // Arrange
            string zipPath = Path.Combine(_sourceDir, "single_root_game.zip");
            var entries = new Dictionary<string, string>
            {
                { "MyGame/readme.txt", "Instrucciones del juego" },
                { "MyGame/data/levels.json", "{ 'levels': [1, 2, 3] }" }
            };
            CreateSampleZipArchive(zipPath, entries);

            var engine = new DecompressorEngine();
            var logs = new List<string>();
            engine.OnLog += (msg, lvl) => logs.Add(msg);

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // 1. Verificar extracción en DestDir usando la carpeta raíz única
            string extractedRoot = Path.Combine(_destDir, "MyGame");
            Assert.True(Directory.Exists(extractedRoot));
            Assert.True(File.Exists(Path.Combine(extractedRoot, "readme.txt")));
            Assert.True(File.Exists(Path.Combine(extractedRoot, "data", "levels.json")));
            Assert.Equal("Instrucciones del juego", File.ReadAllText(Path.Combine(extractedRoot, "readme.txt")));

            // 2. Verificar que el archivo original se movió a done/
            string doneDir = Path.Combine(_sourceDir, "done");
            Assert.True(Directory.Exists(doneDir));
            Assert.True(File.Exists(Path.Combine(doneDir, "single_root_game.zip")));
            Assert.False(File.Exists(zipPath));
        }

        [Fact]
        public async Task RunDecompressionAsync_MultipleRootZip_CreatesEnclosingFolder()
        {
            // Arrange
            string zipPath = Path.Combine(_sourceDir, "multi_files_bundle.zip");
            var entries = new Dictionary<string, string>
            {
                { "file_a.txt", "Contenido A" },
                { "file_b.txt", "Contenido B" }
            };
            CreateSampleZipArchive(zipPath, entries);

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            string extractedFolder = Path.Combine(_destDir, "multi_files_bundle");
            Assert.True(Directory.Exists(extractedFolder));
            Assert.True(File.Exists(Path.Combine(extractedFolder, "file_a.txt")));
            Assert.True(File.Exists(Path.Combine(extractedFolder, "file_b.txt")));
        }

        [Fact]
        public async Task RunDecompressionAsync_WhenCancelled_HaltsExecutionCleanly()
        {
            // Arrange
            string zipPath = Path.Combine(_sourceDir, "cancel_test.zip");
            var entries = new Dictionary<string, string>
            {
                { "data.bin", new string('X', 50000) }
            };
            CreateSampleZipArchive(zipPath, entries);

            var cts = new CancellationTokenSource();
            cts.Cancel(); // Cancelación inmediata previa
            var engine = new DecompressorEngine();

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, cts.Token);
            });
        }
    }
}
