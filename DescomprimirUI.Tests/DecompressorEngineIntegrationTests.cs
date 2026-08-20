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
            string dir = Path.GetDirectoryName(zipFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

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

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            string extractedRoot = Path.Combine(_destDir, "MyGame");
            Assert.True(Directory.Exists(extractedRoot));
            Assert.True(File.Exists(Path.Combine(extractedRoot, "readme.txt")));
            Assert.True(File.Exists(Path.Combine(extractedRoot, "data", "levels.json")));
            Assert.Equal("Instrucciones del juego", File.ReadAllText(Path.Combine(extractedRoot, "readme.txt")));

            string doneDir = Path.Combine(_sourceDir, "_done");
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
        public async Task RunDecompressionAsync_CasoA_UnwrapsSingleIntermediateDirectory()
        {
            // Arrange
            // Estructura: source/RedundantParent/ActualFolder/game.zip
            // RedundantParent solo contiene ActualFolder (0 archivos). Debe desenvolverse (unwrap).
            string outerDir = Path.Combine(_sourceDir, "RedundantParent", "ActualFolder");
            string zipPath = Path.Combine(outerDir, "game.zip");
            var entries = new Dictionary<string, string>
            {
                { "file.txt", "game content" }
            };
            CreateSampleZipArchive(zipPath, entries);

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // Debe crearse en dest/ActualFolder/game (y NO dest/RedundantParent/ActualFolder/game)
            string expectedTarget = Path.Combine(_destDir, "ActualFolder", "game");
            Assert.True(Directory.Exists(expectedTarget));
            Assert.True(File.Exists(Path.Combine(expectedTarget, "file.txt")));
            Assert.False(Directory.Exists(Path.Combine(_destDir, "RedundantParent")));
        }

        [Fact]
        public async Task RunDecompressionAsync_CasoB_DirectoryWithOnlyArchives_PreservesRelativeDirectory()
        {
            // Arrange
            // Estructura: source/Downloads/archive1.zip
            string subDir = Path.Combine(_sourceDir, "Downloads");
            string zipPath = Path.Combine(subDir, "archive1.zip");
            var entries = new Dictionary<string, string>
            {
                { "data.txt", "12345" }
            };
            CreateSampleZipArchive(zipPath, entries);

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            string expectedTarget = Path.Combine(_destDir, "Downloads", "archive1");
            Assert.True(Directory.Exists(expectedTarget));
            Assert.True(File.Exists(Path.Combine(expectedTarget, "data.txt")));
        }

        [Fact]
        public async Task RunDecompressionAsync_CasoC_MixedFilesAndArchives_CopiesFilesAndExtractsArchives()
        {
            // Arrange
            // Estructura: source/Package/guide.pdf + source/Package/bundle.zip
            string subDir = Path.Combine(_sourceDir, "Package");
            Directory.CreateDirectory(subDir);
            File.WriteAllText(Path.Combine(subDir, "guide.pdf"), "%PDF-Sample");

            string zipPath = Path.Combine(subDir, "bundle.zip");
            var entries = new Dictionary<string, string>
            {
                { "video.mp4", "mp4data" }
            };
            CreateSampleZipArchive(zipPath, entries);

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // 1. Archivo no comprimido copiado en dest/Package/guide.pdf
            string copiedFile = Path.Combine(_destDir, "Package", "guide.pdf");
            Assert.True(File.Exists(copiedFile));
            Assert.Equal("%PDF-Sample", File.ReadAllText(copiedFile));

            // 2. Archivo comprimido extraído en dest/Package/bundle/video.mp4
            string extractedFile = Path.Combine(_destDir, "Package", "bundle", "video.mp4");
            Assert.True(File.Exists(extractedFile));
        }

        [Fact]
        public async Task RunDecompressionAsync_CasoD_NestedHierarchies_PreservesFullStructure()
        {
            // Arrange
            // Estructura: source/Categories/Retro/Arcade/mame.zip y source/Categories/Retro/Console/snes.txt
            string arcadeDir = Path.Combine(_sourceDir, "Categories", "Retro", "Arcade");
            string consoleDir = Path.Combine(_sourceDir, "Categories", "Retro", "Console");
            string modernDir = Path.Combine(_sourceDir, "Categories", "Modern");

            Directory.CreateDirectory(consoleDir);
            File.WriteAllText(Path.Combine(consoleDir, "snes.txt"), "16-bit");

            Directory.CreateDirectory(modernDir);
            File.WriteAllText(Path.Combine(modernDir, "info.txt"), "modern games");

            string zipPath = Path.Combine(arcadeDir, "mame.zip");
            var entries = new Dictionary<string, string>
            {
                { "rom.bin", "ROMDATA" }
            };
            CreateSampleZipArchive(zipPath, entries);

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            string expectedModernFile = Path.Combine(_destDir, "Categories", "Modern", "info.txt");
            Assert.True(File.Exists(expectedModernFile));

            string expectedConsoleFile = Path.Combine(_destDir, "Categories", "Retro", "Console", "snes.txt");
            Assert.True(File.Exists(expectedConsoleFile));

            string expectedArcadeExtraction = Path.Combine(_destDir, "Categories", "Retro", "Arcade", "mame", "rom.bin");
            Assert.True(File.Exists(expectedArcadeExtraction));
        }

        [Fact]
        public async Task RunDecompressionAsync_RootDirectory_WhenAllItemsSucceed_MovesEntireFolderToDone()
        {
            // Arrange
            string workFolder = Path.Combine(_sourceDir, "ProjectWork");
            Directory.CreateDirectory(workFolder);
            File.WriteAllText(Path.Combine(workFolder, "doc.txt"), "hello world");

            string zipPath = Path.Combine(workFolder, "code.zip");
            CreateSampleZipArchive(zipPath, new Dictionary<string, string>
            {
                { "main.cs", "class Program {}" }
            });

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // 1. Extraído en destino
            Assert.True(File.Exists(Path.Combine(_destDir, "ProjectWork", "doc.txt")));
            Assert.True(File.Exists(Path.Combine(_destDir, "ProjectWork", "code", "main.cs")));

            // 2. Carpeta completa movida a _done
            string doneTarget = Path.Combine(_sourceDir, "_done", "ProjectWork");
            Assert.True(Directory.Exists(doneTarget));
            Assert.True(File.Exists(Path.Combine(doneTarget, "doc.txt")));
            Assert.True(File.Exists(Path.Combine(doneTarget, "code.zip")));

            // 3. Origen original ya no existe
            Assert.False(Directory.Exists(workFolder));
        }

        [Fact]
        public async Task RunDecompressionAsync_RootDirectory_WhenItemFails_DoesNotMoveToDone()
        {
            // Arrange
            string workFolder = Path.Combine(_sourceDir, "FailingUnit");
            Directory.CreateDirectory(workFolder);
            File.WriteAllText(Path.Combine(workFolder, "doc.txt"), "data");

            // Crear archivo corrupto (no es un zip válido)
            string corruptZip = Path.Combine(workFolder, "corrupt.zip");
            File.WriteAllBytes(corruptZip, new byte[] { 0x00, 0x01, 0x02, 0x03 });

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // La carpeta NO debe haberse movido a _done debido al fallo transaccional
            string doneTarget = Path.Combine(_sourceDir, "_done", "FailingUnit");
            Assert.False(Directory.Exists(doneTarget));

            // Permanece intacta en origen
            Assert.True(Directory.Exists(workFolder));
            Assert.True(File.Exists(corruptZip));
            Assert.True(File.Exists(Path.Combine(workFolder, "doc.txt")));
        }

        [Fact]
        public async Task RunDecompressionAsync_WhenDoneDirectoryAlreadyExists_HandlesCollisionsSafely()
        {
            // Arrange
            string existingDone = Path.Combine(_sourceDir, "_done", "CollidingFolder");
            Directory.CreateDirectory(existingDone);
            File.WriteAllText(Path.Combine(existingDone, "old.txt"), "old");

            string workFolder = Path.Combine(_sourceDir, "CollidingFolder");
            Directory.CreateDirectory(workFolder);
            File.WriteAllText(Path.Combine(workFolder, "new.txt"), "new");

            string zipPath = Path.Combine(workFolder, "test.zip");
            CreateSampleZipArchive(zipPath, new Dictionary<string, string>
            {
                { "sample.txt", "data" }
            });

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // La carpeta anterior en _done/CollidingFolder permanece intacta
            Assert.True(File.Exists(Path.Combine(existingDone, "old.txt")));

            // La nueva se mueve como _done/CollidingFolder_1
            string expectedUniqueDone = Path.Combine(_sourceDir, "_done", "CollidingFolder_1");
            Assert.True(Directory.Exists(expectedUniqueDone));
            Assert.True(File.Exists(Path.Combine(expectedUniqueDone, "new.txt")));
            Assert.True(File.Exists(Path.Combine(expectedUniqueDone, "test.zip")));
        }

        [Fact]
        public async Task RunDecompressionAsync_WhenDestinationSingleRootAlreadyExists_RenamesAndCompletesCleanly()
        {
            // Arrange
            // Pre-crear 'Game' en destino
            string existingGameDest = Path.Combine(_destDir, "Game");
            Directory.CreateDirectory(existingGameDest);
            File.WriteAllText(Path.Combine(existingGameDest, "old_version.txt"), "v1");

            // Crear archivo comprimido que contiene raíz 'Game'
            string zipPath = Path.Combine(_sourceDir, "game_v2.zip");
            CreateSampleZipArchive(zipPath, new Dictionary<string, string>
            {
                { "Game/new_version.txt", "v2" },
                { "Game/data.bin", "10101" }
            });

            var engine = new DecompressorEngine();

            // Act
            await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, CancellationToken.None);

            // Assert
            // 1. La carpeta existente permanece intacta
            Assert.True(File.Exists(Path.Combine(existingGameDest, "old_version.txt")));

            // 2. La nueva carpeta se extrae renombrada como 'Game_1'
            string renamedGameDest = Path.Combine(_destDir, "Game_1");
            Assert.True(Directory.Exists(renamedGameDest));
            Assert.True(File.Exists(Path.Combine(renamedGameDest, "new_version.txt")));
            Assert.Equal("v2", File.ReadAllText(Path.Combine(renamedGameDest, "new_version.txt")));
            Assert.True(File.Exists(Path.Combine(renamedGameDest, "data.bin")));

            // 3. El comprimido se movió a _done
            Assert.True(File.Exists(Path.Combine(_sourceDir, "_done", "game_v2.zip")));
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
            cts.Cancel();
            var engine = new DecompressorEngine();

            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            {
                await engine.RunDecompressionAsync(_sourceDir, _destDir, 10, cts.Token);
            });
        }
    }
}
