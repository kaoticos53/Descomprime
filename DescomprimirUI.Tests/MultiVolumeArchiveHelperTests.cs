using System;
using System.Collections.Generic;
using System.IO;
using DescomprimirUI.Helpers;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class MultiVolumeArchiveHelperTests
    {
        [Theory]
        [InlineData("game.part01.rar", false)]
        [InlineData("game.part02.rar", true)]
        [InlineData("game.part10.rar", true)]
        [InlineData("archive.7z.001", false)]
        [InlineData("archive.7z.002", true)]
        [InlineData("archive.7z.003", true)]
        [InlineData("backup.rar", false)]
        [InlineData("backup.r00", true)]
        [InlineData("backup.r01", true)]
        [InlineData("data.zip", false)]
        [InlineData("data.z01", true)]
        [InlineData("data.z02", true)]
        [InlineData("simple_document.pdf", false)]
        public void IsSecondaryPart_DetectsCorrectly(string fileName, bool expectedSecondary)
        {
            // Act
            bool isSecondary = MultiVolumeArchiveHelper.IsSecondaryPart(fileName);

            // Assert
            Assert.Equal(expectedSecondary, isSecondary);
        }

        [Theory]
        [InlineData("video.part01.rar", "video")]
        [InlineData("movie.7z.001", "movie")]
        [InlineData("backup.tar.gz", "backup.tar")]
        [InlineData("document.zip", "document")]
        public void GetCleanArchiveBaseName_CleansProperly(string fileName, string expectedBaseName)
        {
            // Act
            string cleanName = MultiVolumeArchiveHelper.GetCleanArchiveBaseName(fileName);

            // Assert
            Assert.Equal(expectedBaseName, cleanName);
        }

        [Theory]
        [InlineData("game.zip", true)]
        [InlineData("game.rar", true)]
        [InlineData("game.7z", true)]
        [InlineData("game.tar", true)]
        [InlineData("game.gz", true)]
        [InlineData("game.iso", true)]
        [InlineData("game.7z.001", true)]
        [InlineData("game.7z.002", false)] // secundaria
        [InlineData("game.part02.rar", false)] // secundaria
        [InlineData("text.txt", false)]
        [InlineData("image.png", false)]
        public void IsSupportedPrimaryArchive_FiltersCorrectly(string fileName, bool expectedPrimary)
        {
            // Act
            bool isPrimary = MultiVolumeArchiveHelper.IsSupportedPrimaryArchive(fileName);

            // Assert
            Assert.Equal(expectedPrimary, isPrimary);
        }
    }
}
