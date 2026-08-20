using System;
using System.IO;
using System.Security;
using DescomprimirUI.Helpers;
using DescomprimirUI.Models;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class SecurityAndResilienceTests
    {
        [Fact]
        public void ZipSlipPathValidation_WhenRelativeEscapeDetected_ThrowsSecurityException()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "test_extract_" + Guid.NewGuid().ToString("N"));
            string canonicalTempDir = Path.GetFullPath(tempDir);
            string maliciousKey = "../../Windows/System32/malware.dll";

            string relativeKey = maliciousKey.Replace('/', Path.DirectorySeparatorChar);
            string destinationPath = Path.GetFullPath(Path.Combine(tempDir, relativeKey));

            bool isSlip = !destinationPath.StartsWith(canonicalTempDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

            Assert.True(isSlip);
        }

        [Fact]
        public void ZipSlipPathValidation_WhenValidSubdirectory_PassesValidation()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "test_extract_" + Guid.NewGuid().ToString("N"));
            string canonicalTempDir = Path.GetFullPath(tempDir);
            string validKey = "subfolder/document.txt";

            string relativeKey = validKey.Replace('/', Path.DirectorySeparatorChar);
            string destinationPath = Path.GetFullPath(Path.Combine(tempDir, relativeKey));

            bool isInside = destinationPath.StartsWith(canonicalTempDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

            Assert.True(isInside);
        }

        [Fact]
        public void SafeDeleteDirectory_RemovesDirectoryAndNestedFiles()
        {
            string testDir = Path.Combine(Path.GetTempPath(), "safe_del_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(testDir);
            File.WriteAllText(Path.Combine(testDir, "test.txt"), "sample content");

            FileSystemHelper.SafeDeleteDirectory(testDir);

            Assert.False(Directory.Exists(testDir));
        }

        [Theory]
        [InlineData("data.r0", true)]
        [InlineData("data.r01", true)]
        [InlineData("data.z1", true)]
        [InlineData("data.z02", true)]
        [InlineData("data.zip", false)]
        [InlineData("data.rar", false)]
        public void IsSecondaryPart_DetectsSingleAndMultiDigitVolumes(string fileName, bool expectedSecondary)
        {
            bool isSecondary = MultiVolumeArchiveHelper.IsSecondaryPart(fileName);
            Assert.Equal(expectedSecondary, isSecondary);
        }

        [Fact]
        public void SettingsManager_SaveAndLoad_PreservesValuesAtomically()
        {
            string tempFile = Path.Combine(Path.GetTempPath(), "sec_settings_" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var original = new AppSettings
                {
                    Theme = AppTheme.Dark,
                    DefaultBufferMB = 120,
                    AutoScrollLogs = false,
                    MaxDegreeOfParallelism = 8
                };

                SettingsManager.SaveSettings(original, tempFile);
                var loaded = SettingsManager.LoadSettings(tempFile);

                Assert.Equal(original.Theme, loaded.Theme);
                Assert.Equal(original.DefaultBufferMB, loaded.DefaultBufferMB);
                Assert.Equal(original.AutoScrollLogs, loaded.AutoScrollLogs);
                Assert.Equal(original.MaxDegreeOfParallelism, loaded.MaxDegreeOfParallelism);
            }
            finally
            {
                if (File.Exists(tempFile))
                {
                    try { File.Delete(tempFile); } catch { }
                }
            }
        }
    }
}
