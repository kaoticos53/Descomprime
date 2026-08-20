using System;
using System.Collections.Generic;
using System.IO;
using DescomprimirUI;
using DescomprimirUI.Helpers;
using DescomprimirUI.Models;
using Xunit;

namespace DescomprimirUI.Tests
{
    public class SettingsManagerTests : IDisposable
    {
        private readonly string _tempFile;

        public SettingsManagerTests()
        {
            _tempFile = Path.Combine(Path.GetTempPath(), "settings_test_" + Guid.NewGuid().ToString("N") + ".json");
        }

        public void Dispose()
        {
            if (File.Exists(_tempFile))
            {
                try { File.Delete(_tempFile); } catch { }
            }
        }

        [Fact]
        public void LoadSettings_WhenFileDoesNotExist_ReturnsDefaultSettings()
        {
            // Act
            var settings = SettingsManager.LoadSettings(_tempFile);

            // Assert
            Assert.Equal(AppTheme.Dark, settings.Theme);
            Assert.Equal(AppLogLevel.Verbose, settings.LogLevel);
            Assert.Equal(50, settings.DefaultBufferMB);
            Assert.True(settings.RememberLastFolders);
            Assert.True(settings.AutoScrollLogs);
            Assert.True(settings.PlayCompletionSound);
            Assert.True(settings.ConfirmCancellation);
            Assert.NotNull(settings.Passwords);
        }

        [Fact]
        public void SaveSettings_AtomicPersistence_SavesAndReloadsAccurately()
        {
            // Arrange
            var customSettings = new AppSettings
            {
                Theme = AppTheme.Light,
                LogLevel = AppLogLevel.Summary,
                DefaultBufferMB = 150,
                RememberLastFolders = false,
                LastSourceDir = @"C:\TestSource",
                LastDestDir = @"C:\TestDest",
                AutoScrollLogs = false,
                PlayCompletionSound = false,
                ConfirmCancellation = false,
                MaxDegreeOfParallelism = 4,
                Passwords = new List<string> { "clave1", "clave2", "clave3" }
            };

            // Act
            SettingsManager.SaveSettings(customSettings, _tempFile);
            var loaded = SettingsManager.LoadSettings(_tempFile);

            // Assert
            Assert.Equal(AppTheme.Light, loaded.Theme);
            Assert.Equal(AppLogLevel.Summary, loaded.LogLevel);
            Assert.Equal(150, loaded.DefaultBufferMB);
            Assert.False(loaded.RememberLastFolders);
            Assert.Equal(@"C:\TestSource", loaded.LastSourceDir);
            Assert.Equal(@"C:\TestDest", loaded.LastDestDir);
            Assert.False(loaded.AutoScrollLogs);
            Assert.False(loaded.PlayCompletionSound);
            Assert.False(loaded.ConfirmCancellation);
            Assert.Equal(4, loaded.MaxDegreeOfParallelism);
            Assert.Equal(3, loaded.Passwords.Count);
            Assert.Contains("clave2", loaded.Passwords);
        }

        [Theory]
        [InlineData(AppTheme.Dark, AppTheme.Dark)]
        [InlineData(AppTheme.Light, AppTheme.Light)]
        public void GetEffectiveTheme_ExplicitThemes_ReturnDirectValue(AppTheme input, AppTheme expected)
        {
            // Act
            var effective = SettingsManager.GetEffectiveTheme(input);

            // Assert
            Assert.Equal(expected, effective);
        }

        [Fact]
        public void GetEffectiveTheme_WhenSystem_ReturnsLightOrDarkDeterministically()
        {
            // Act
            var effective = SettingsManager.GetEffectiveTheme(AppTheme.System);

            // Assert
            Assert.True(effective == AppTheme.Light || effective == AppTheme.Dark);
        }
    }
}
