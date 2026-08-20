using System;
using System.IO;
using DescomprimirUI.Helpers;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class FileSystemHelperTests : IDisposable
    {
        private readonly string _testBaseDir;

        public FileSystemHelperTests()
        {
            _testBaseDir = Path.Combine(Path.GetTempPath(), "fsh_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_testBaseDir);
        }

        public void Dispose()
        {
            FileSystemHelper.SafeDeleteDirectory(_testBaseDir);
        }

        [Fact]
        public void MoveFileSafely_WhenTargetDoesNotExist_MovesFileSuccessfully()
        {
            // Arrange
            string sourceFile = Path.Combine(_testBaseDir, "file1.txt");
            string targetDir = Path.Combine(_testBaseDir, "dest_dir");
            File.WriteAllText(sourceFile, "contenido de prueba");

            // Act
            FileSystemHelper.MoveFileSafely(sourceFile, targetDir);

            // Assert
            string expectedTargetFile = Path.Combine(targetDir, "file1.txt");
            Assert.False(File.Exists(sourceFile));
            Assert.True(File.Exists(expectedTargetFile));
            Assert.Equal("contenido de prueba", File.ReadAllText(expectedTargetFile));
        }

        [Fact]
        public void MoveFileSafely_WhenTargetAlreadyExists_OverwritesWhenRequested()
        {
            // Arrange
            string sourceFile = Path.Combine(_testBaseDir, "file_over.txt");
            string targetDir = Path.Combine(_testBaseDir, "dest_over");
            Directory.CreateDirectory(targetDir);
            string existingTargetFile = Path.Combine(targetDir, "file_over.txt");

            File.WriteAllText(sourceFile, "nuevo contenido");
            File.WriteAllText(existingTargetFile, "contenido antiguo");

            // Act
            FileSystemHelper.MoveFileSafely(sourceFile, targetDir, overwrite: true);

            // Assert
            Assert.False(File.Exists(sourceFile));
            Assert.True(File.Exists(existingTargetFile));
            Assert.Equal("nuevo contenido", File.ReadAllText(existingTargetFile));
        }

        [Fact]
        public void MoveFileSafely_WhenTargetAlreadyExists_ResolvesCollisionSafelyByDefault()
        {
            // Arrange
            string sourceFile = Path.Combine(_testBaseDir, "file_collision.txt");
            string targetDir = Path.Combine(_testBaseDir, "dest_col");
            Directory.CreateDirectory(targetDir);
            string existingTargetFile = Path.Combine(targetDir, "file_collision.txt");

            File.WriteAllText(sourceFile, "nuevo contenido");
            File.WriteAllText(existingTargetFile, "contenido antiguo");

            // Act
            string newPath = FileSystemHelper.MoveFileSafely(sourceFile, targetDir, overwrite: false);

            // Assert
            Assert.False(File.Exists(sourceFile));
            Assert.True(File.Exists(existingTargetFile));
            Assert.Equal("contenido antiguo", File.ReadAllText(existingTargetFile));
            Assert.True(File.Exists(newPath));
            Assert.Equal("nuevo contenido", File.ReadAllText(newPath));
            Assert.EndsWith("file_collision_1.txt", newPath);
        }

        [Fact]
        public void MoveDirectoryContent_MovesAllNestedFilesAndSubfolders_AndDeletesSource()
        {
            // Arrange
            string sourceDir = Path.Combine(_testBaseDir, "source_tree");
            string destDir = Path.Combine(_testBaseDir, "dest_tree");
            string subDir = Path.Combine(sourceDir, "subdir1", "subdir2");
            Directory.CreateDirectory(subDir);

            string file1 = Path.Combine(sourceDir, "root.txt");
            string file2 = Path.Combine(subDir, "nested.txt");
            File.WriteAllText(file1, "root data");
            File.WriteAllText(file2, "nested data");

            // Act
            FileSystemHelper.MoveDirectoryContent(sourceDir, destDir);

            // Assert
            Assert.False(Directory.Exists(sourceDir));
            Assert.True(File.Exists(Path.Combine(destDir, "root.txt")));
            Assert.True(File.Exists(Path.Combine(destDir, "subdir1", "subdir2", "nested.txt")));
            Assert.Equal("nested data", File.ReadAllText(Path.Combine(destDir, "subdir1", "subdir2", "nested.txt")));
        }

        [Fact]
        public void SafeDeleteDirectory_NonExistentDirectory_DoesNotThrow()
        {
            // Arrange
            string nonExistent = Path.Combine(_testBaseDir, "does_not_exist_" + Guid.NewGuid().ToString("N"));

            // Act & Assert (debe ejecutarse limpiamente sin excepciones)
            FileSystemHelper.SafeDeleteDirectory(nonExistent);
        }
    }
}
