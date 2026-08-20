using System;
using System.IO;
using DescomprimirUI.Helpers;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class DiskSpaceHelperTests
    {
        [Fact]
        public void GetFreeSpaceBytes_ValidLocalDrive_ReturnsPositiveFreeSpace()
        {
            // Arrange
            string currentDir = Directory.GetCurrentDirectory();

            // Act
            ulong freeBytes = DiskSpaceHelper.GetFreeSpaceBytes(currentDir);

            // Assert
            Assert.True(freeBytes > 0, "El espacio libre en disco para el directorio actual debería ser mayor a 0 bytes.");
        }
    }
}
