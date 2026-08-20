using System;
using System.Collections.Generic;
using System.IO;
using DescomprimirUI.Helpers;
using DescomprimirUI.Models;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class ArchiveStructureHelperTests
    {
        [Fact]
        public void DetectSingleRootFolder_WhenSingleRootDirectory_ReturnsFolderName()
        {
            // Arrange
            var items = new List<ArchiveItemInfo>
            {
                new ArchiveItemInfo { Path = "MyGame/", IsDirectory = true, Size = 0 },
                new ArchiveItemInfo { Path = "MyGame/data.bin", IsDirectory = false, Size = 100 },
                new ArchiveItemInfo { Path = "MyGame/readme.txt", IsDirectory = false, Size = 50 },
                new ArchiveItemInfo { Path = "MyGame/subfolder/file.dll", IsDirectory = false, Size = 200 }
            };

            // Act
            string singleRoot = ArchiveStructureHelper.DetectSingleRootFolder(items);

            // Assert
            Assert.Equal("MyGame", singleRoot);
        }

        [Fact]
        public void DetectSingleRootFolder_WhenMultipleRootFiles_ReturnsNull()
        {
            // Arrange
            var items = new List<ArchiveItemInfo>
            {
                new ArchiveItemInfo { Path = "file1.txt", IsDirectory = false, Size = 100 },
                new ArchiveItemInfo { Path = "file2.txt", IsDirectory = false, Size = 200 },
                new ArchiveItemInfo { Path = "folder1/file3.txt", IsDirectory = false, Size = 300 }
            };

            // Act
            string singleRoot = ArchiveStructureHelper.DetectSingleRootFolder(items);

            // Assert
            Assert.Null(singleRoot);
        }

        [Fact]
        public void GetUniqueDirectoryName_WhenNoCollision_ReturnsSameName()
        {
            // Arrange
            string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);

            try
            {
                // Act
                string uniqueName = ArchiveStructureHelper.GetUniqueDirectoryName(tempDir, "Project");

                // Assert
                Assert.Equal("Project", uniqueName);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }

        [Fact]
        public void GetUniqueDirectoryName_WhenCollision_AppendsNumericSuffix()
        {
            // Arrange
            string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            Directory.CreateDirectory(Path.Combine(tempDir, "Project"));
            Directory.CreateDirectory(Path.Combine(tempDir, "Project_1"));

            try
            {
                // Act
                string uniqueName = ArchiveStructureHelper.GetUniqueDirectoryName(tempDir, "Project");

                // Assert
                Assert.Equal("Project_2", uniqueName);
            }
            finally
            {
                Directory.Delete(tempDir, true);
            }
        }
    }
}
