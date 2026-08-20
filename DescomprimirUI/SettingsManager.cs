using System;
using System.IO;
using System.Text.Json;
using DescomprimirUI.Models;
using Microsoft.Win32;

namespace DescomprimirUI
{
    public static class SettingsManager
    {
        private static readonly string SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DescomprimirUI"
        );

        private static readonly string SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        private static AppSettings _currentSettings;

        public static AppSettings Current
        {
            get
            {
                if (_currentSettings == null)
                {
                    _currentSettings = LoadSettings();
                }
                return _currentSettings;
            }
            set
            {
                _currentSettings = value ?? new AppSettings();
            }
        }

        public static string DefaultSettingsFilePath => SettingsFilePath;

        public static AppSettings LoadSettings(string filePath = null)
        {
            string targetPath = filePath ?? SettingsFilePath;
            try
            {
                if (File.Exists(targetPath))
                {
                    string json = File.ReadAllText(targetPath);
                    var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (settings != null)
                    {
                        return settings;
                    }
                }
            }
            catch
            {
                // En caso de error de lectura o corrupción, retornar configuración por defecto
            }

            return new AppSettings();
        }

        public static void SaveSettings(AppSettings settings = null, string filePath = null)
        {
            string targetPath = filePath ?? SettingsFilePath;
            string targetDir = Path.GetDirectoryName(targetPath);

            try
            {
                var toSave = settings ?? _currentSettings ?? new AppSettings();
                if (!string.IsNullOrEmpty(targetDir) && !Directory.Exists(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                string tempPath = targetPath + ".tmp";
                string json = JsonSerializer.Serialize(toSave, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, targetPath, overwrite: true);

                if (filePath == null)
                {
                    _currentSettings = toSave;
                }
            }
            catch
            {
                // Evitar que un error al guardar interrumpa la aplicación
            }
        }

        /// <summary>
        /// Comprueba si Windows está usando el tema claro u oscuro en el sistema.
        /// </summary>
        /// <returns>True si el tema del sistema es Claro, False si es Oscuro.</returns>
        public static bool IsWindowsThemeLight()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("AppsUseLightTheme");
                        if (val is int intVal)
                        {
                            return intVal != 0;
                        }
                    }
                }
            }
            catch
            {
                // Fallback por defecto a tema oscuro
            }

            return false;
        }

        /// <summary>
        /// Obtiene el tema efectivo a aplicar resolviendo el valor 'System'.
        /// </summary>
        public static AppTheme GetEffectiveTheme(AppTheme theme)
        {
            if (theme == AppTheme.System)
            {
                return IsWindowsThemeLight() ? AppTheme.Light : AppTheme.Dark;
            }
            return theme;
        }
    }
}
