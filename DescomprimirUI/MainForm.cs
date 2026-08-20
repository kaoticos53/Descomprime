using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Media;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DescomprimirUI.Controls;
using DescomprimirUI.Models;

namespace DescomprimirUI
{
    public class MainForm : Form
    {
        private MenuStrip menuStripMain;
        private ToolStripMenuItem menuThemeDark;
        private ToolStripMenuItem menuThemeLight;
        private ToolStripMenuItem menuThemeSystem;
        private ToolStripMenuItem menuLogVerbose;
        private ToolStripMenuItem menuLogSummary;
        private ToolStripMenuItem menuLogWarnings;
        private ToolStripMenuItem menuLogErrors;
        private ToolStripMenuItem itemMenuPause;

        private TableLayoutPanel tblConfig;
        private TableLayoutPanel tblBottom;
        private Panel pnlCenter;

        private Label lblSource;
        private TextBox txtSource;
        private Button btnBrowseSource;

        private Label lblDest;
        private TextBox txtDest;
        private Button btnBrowseDest;

        private Label lblBuffer;
        private NumericUpDown numBuffer;
        private Button btnOpenSettings;

        private RichTextBox txtLog;
        private FlatProgressBar progressBarCurrent;
        private FlatProgressBar progressBarOverall;
        private Label lblProgress;
        private Label lblCurrentBar;
        private Label lblOverallBar;
        private Button btnPause;
        private Button btnAction;

        private bool _isProcessing = false;
        private DecompressorEngine _engine;
        private CancellationTokenSource _cts;

        private readonly ConcurrentQueue<(string Message, LogLevel Level)> _logQueue = new ConcurrentQueue<(string, LogLevel)>();
        private System.Windows.Forms.Timer _logFlushTimer;

        public MainForm()
        {
            _engine = new DecompressorEngine();
            InitializeComponent();

            _logFlushTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _logFlushTimer.Tick += (s, e) => FlushLogQueue();
            _logFlushTimer.Start();

            // Suscribir eventos del motor
            _engine.OnLog += LogToConsole;
            _engine.OnProgress += UpdateProgress;
            _engine.OnDetailedProgress += UpdateProgressDetailed;
            _engine.OnPauseStateChanged += isPaused => UpdatePauseState(isPaused);

            // Cargar configuración guardada
            LoadAppSettings();
            ApplyCurrentTheme();
        }

        private void InitializeComponent()
        {
            // Ventana Principal
            Text = "Descompresor Inteligente - Multi-Formato & Volúmenes";
            Size = new Size(860, 680);
            MinimumSize = new Size(720, 560);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;

            // --- BARRA DE MENÚS SUPERIOR ---
            menuStripMain = new MenuStrip
            {
                Dock = DockStyle.Top,
                Font = new Font("Segoe UI", 9F)
            };

            // Menú Archivo
            var menuFile = new ToolStripMenuItem("&Archivo");
            var itemSelectSource = new ToolStripMenuItem("Seleccionar &Origen...", null, (s, e) => BrowseFolder(txtSource));
            var itemSelectDest = new ToolStripMenuItem("Seleccionar &Destino...", null, (s, e) => BrowseFolder(txtDest));
            var itemExit = new ToolStripMenuItem("&Salir", null, (s, e) => Close()) { ShortcutKeys = Keys.Alt | Keys.F4 };
            menuFile.DropDownItems.AddRange(new ToolStripItem[] { itemSelectSource, itemSelectDest, new ToolStripSeparator(), itemExit });

            // Menú Opciones / Configuración
            var menuOptions = new ToolStripMenuItem("&Opciones");
            var itemSettings = new ToolStripMenuItem("&Configuración y Preferencias...", null, (s, e) => OpenSettingsDialog())
            {
                ShortcutKeys = Keys.Control | Keys.P
            };

            // Submenú Temas
            var menuTheme = new ToolStripMenuItem("&Tema de Apariencia");
            menuThemeDark = new ToolStripMenuItem("&Oscuro", null, (s, e) => SetTheme(AppTheme.Dark));
            menuThemeLight = new ToolStripMenuItem("&Claro", null, (s, e) => SetTheme(AppTheme.Light));
            menuThemeSystem = new ToolStripMenuItem("Automático (&Sistema)", null, (s, e) => SetTheme(AppTheme.System));
            menuTheme.DropDownItems.AddRange(new ToolStripItem[] { menuThemeDark, menuThemeLight, menuThemeSystem });

            // Submenú Nivel de Logs
            var menuLogLevel = new ToolStripMenuItem("&Nivel de Registro (Logs)");
            menuLogVerbose = new ToolStripMenuItem("&Completo / Detallado", null, (s, e) => SetLogLevel(AppLogLevel.Verbose));
            menuLogSummary = new ToolStripMenuItem("&Resumen por Fichero (Tamaño y Tiempo)", null, (s, e) => SetLogLevel(AppLogLevel.Summary));
            menuLogWarnings = new ToolStripMenuItem("&Advertencias y Errores", null, (s, e) => SetLogLevel(AppLogLevel.WarningsAndErrors));
            menuLogErrors = new ToolStripMenuItem("Solo &Errores", null, (s, e) => SetLogLevel(AppLogLevel.ErrorsOnly));
            menuLogLevel.DropDownItems.AddRange(new ToolStripItem[] { menuLogVerbose, menuLogSummary, menuLogWarnings, menuLogErrors });

            menuOptions.DropDownItems.AddRange(new ToolStripItem[] { itemSettings, new ToolStripSeparator(), menuTheme, menuLogLevel });

            // Menú Herramientas
            var menuTools = new ToolStripMenuItem("&Herramientas");
            itemMenuPause = new ToolStripMenuItem("⏸ &Pausar / Reanudar Proceso", null, (s, e) => TogglePause()) { Enabled = false, ShortcutKeys = Keys.F5 };
            var itemClearLog = new ToolStripMenuItem("&Limpiar Registro de Logs", null, (s, e) => txtLog.Clear()) { ShortcutKeys = Keys.Control | Keys.L };
            var itemOpenSource = new ToolStripMenuItem("Abrir Carpeta de &Origen en Explorador", null, (s, e) => OpenFolderInExplorer(txtSource.Text));
            var itemOpenDest = new ToolStripMenuItem("Abrir Carpeta de &Destino en Explorador", null, (s, e) => OpenFolderInExplorer(txtDest.Text));
            menuTools.DropDownItems.AddRange(new ToolStripItem[] { itemMenuPause, new ToolStripSeparator(), itemClearLog, new ToolStripSeparator(), itemOpenSource, itemOpenDest });

            // Menú Ayuda
            var menuHelp = new ToolStripMenuItem("A&yuda");
            var itemAbout = new ToolStripMenuItem("&Acerca de Descomprimir...", null, (s, e) => ShowAboutDialog());
            menuHelp.DropDownItems.Add(itemAbout);

            menuStripMain.Items.AddRange(new ToolStripItem[] { menuFile, menuOptions, menuTools, menuHelp });
            MainMenuStrip = menuStripMain;

            // --- TABLA DE CONFIGURACIÓN SUPERIOR ---
            tblConfig = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 4,
                Padding = new Padding(15)
            };

            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Fila 1: Origen
            lblSource = new Label
            {
                Text = "Directorio Origen (búsqueda recursiva):",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 5)
            };

            txtSource = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 10, 10)
            };

            btnBrowseSource = CreateFlatButton("Examinar...", Point.Empty, 110, 25);
            btnBrowseSource.Dock = DockStyle.Fill;
            btnBrowseSource.Margin = new Padding(0, 0, 10, 10);
            btnBrowseSource.Click += (s, e) => BrowseFolder(txtSource);

            btnOpenSettings = CreateFlatButton("⚙ Ajustes", Point.Empty, 100, 25);
            btnOpenSettings.Dock = DockStyle.Fill;
            btnOpenSettings.Margin = new Padding(0, 0, 0, 10);
            btnOpenSettings.Click += (s, e) => OpenSettingsDialog();

            tblConfig.Controls.Add(lblSource, 0, 0);
            tblConfig.SetColumnSpan(lblSource, 3);
            tblConfig.Controls.Add(txtSource, 0, 1);
            tblConfig.Controls.Add(btnBrowseSource, 1, 1);
            tblConfig.Controls.Add(btnOpenSettings, 2, 1);

            // Fila 2: Destino y Buffer
            lblDest = new Label
            {
                Text = "Directorio Destino (extracción):",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 5, 0, 5)
            };

            lblBuffer = new Label
            {
                Text = "Buffer (MB):",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 5, 0, 5)
            };

            txtDest = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 10, 0)
            };

            btnBrowseDest = CreateFlatButton("Examinar...", Point.Empty, 110, 25);
            btnBrowseDest.Dock = DockStyle.Fill;
            btnBrowseDest.Margin = new Padding(0, 0, 10, 0);
            btnBrowseDest.Click += (s, e) => BrowseFolder(txtDest);

            numBuffer = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 10000,
                Value = 50,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 0, 0),
                Width = 100
            };

            tblConfig.Controls.Add(lblDest, 0, 2);
            tblConfig.SetColumnSpan(lblDest, 2);
            tblConfig.Controls.Add(lblBuffer, 2, 2);

            tblConfig.Controls.Add(txtDest, 0, 3);
            tblConfig.Controls.Add(btnBrowseDest, 1, 3);
            tblConfig.Controls.Add(numBuffer, 2, 3);

            // --- PANEL INFERIOR ---
            tblBottom = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(15)
            };
            tblBottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblBottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tblBottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblBottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            lblProgress = new Label
            {
                Text = "Listo para iniciar",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 5)
            };

            TableLayoutPanel tblProgressStack = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                Margin = new Padding(0, 0, 15, 0),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            tblProgressStack.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tblProgressStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblProgressStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblProgressStack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            lblCurrentBar = new Label
            {
                Text = "Actual:",
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 5, 5)
            };
            progressBarCurrent = new FlatProgressBar
            {
                Dock = DockStyle.Fill,
                Height = 10,
                ProgressColor = Color.FromArgb(0, 188, 212),
                Margin = new Padding(0, 0, 0, 5)
            };

            lblOverallBar = new Label
            {
                Text = "Total:",
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 5, 0)
            };
            progressBarOverall = new FlatProgressBar
            {
                Dock = DockStyle.Fill,
                Height = 10,
                ProgressColor = Color.FromArgb(0, 168, 150),
                Margin = new Padding(0)
            };

            tblProgressStack.Controls.Add(lblCurrentBar, 0, 0);
            tblProgressStack.Controls.Add(progressBarCurrent, 1, 0);
            tblProgressStack.Controls.Add(lblOverallBar, 0, 1);
            tblProgressStack.Controls.Add(progressBarOverall, 1, 1);

            // Contenedor de botones de acción (Pausa y Acción Principal)
            FlowLayoutPanel pnlActionButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };

            btnPause = CreateFlatButton("⏸ Pausar", Point.Empty, 110, 40);
            btnPause.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnPause.BackColor = Color.FromArgb(255, 152, 0);
            btnPause.ForeColor = Color.White;
            btnPause.Visible = false;
            btnPause.Margin = new Padding(0, 0, 8, 0);
            btnPause.Click += (s, e) => TogglePause();

            btnAction = CreateFlatButton("Iniciar Descompresión", Point.Empty, 190, 40);
            btnAction.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnAction.Click += BtnAction_Click;
            btnAction.Margin = new Padding(0);

            pnlActionButtons.Controls.Add(btnPause);
            pnlActionButtons.Controls.Add(btnAction);

            tblBottom.Controls.Add(lblProgress, 0, 0);
            tblBottom.SetColumnSpan(lblProgress, 2);
            tblBottom.Controls.Add(tblProgressStack, 0, 1);
            tblBottom.Controls.Add(pnlActionButtons, 1, 1);

            // --- PANEL CENTRAL LOGS ---
            pnlCenter = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(15)
            };

            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                BorderStyle = BorderStyle.None,
                ReadOnly = true
            };
            pnlCenter.Controls.Add(txtLog);

            // Orden de inserción en controles
            Controls.AddRange(new Control[] { pnlCenter, tblConfig, tblBottom, menuStripMain });
        }

        private Button CreateFlatButton(string text, Point location, int width, int height)
        {
            Button btn = new Button
            {
                Text = text,
                Location = location,
                Size = new Size(width, height),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(15, 5, 15, 5)
            };
            btn.FlatAppearance.BorderSize = 0;

            btn.MouseEnter += (s, e) => btn.BackColor = LightenColor(btn.BackColor, 0.15f);
            btn.MouseLeave += (s, e) => RefreshButtonTheme(btn);

            return btn;
        }

        private void RefreshButtonTheme(Button btn)
        {
            var colors = ThemeManager.GetColors(SettingsManager.Current.Theme);
            if (btn == btnAction)
            {
                btn.BackColor = _isProcessing ? Color.FromArgb(244, 67, 54) : colors.AccentPrimary;
                btn.ForeColor = Color.White;
            }
            else if (btn == btnPause)
            {
                btn.BackColor = _engine.IsPaused ? Color.FromArgb(76, 175, 80) : Color.FromArgb(255, 152, 0);
                btn.ForeColor = Color.White;
            }
            else
            {
                btn.BackColor = colors.ButtonDefaultBack;
                btn.ForeColor = colors.ButtonDefaultFore;
            }
        }

        private static Color LightenColor(Color color, float fraction)
        {
            int r = Math.Min(255, (int)(color.R + (255 - color.R) * fraction));
            int g = Math.Min(255, (int)(color.G + (255 - color.G) * fraction));
            int b = Math.Min(255, (int)(color.B + (255 - color.B) * fraction));
            return Color.FromArgb(color.A, r, g, b);
        }

        private void LoadAppSettings()
        {
            var settings = SettingsManager.Current;

            numBuffer.Value = Math.Clamp(settings.DefaultBufferMB, (int)numBuffer.Minimum, (int)numBuffer.Maximum);
            _engine.ConfiguredLogLevel = settings.LogLevel;
            _engine.Passwords = settings.Passwords;

            if (settings.RememberLastFolders)
            {
                if (!string.IsNullOrEmpty(settings.LastSourceDir) && Directory.Exists(settings.LastSourceDir))
                {
                    txtSource.Text = settings.LastSourceDir;
                }
                else
                {
                    txtSource.Text = AppDomain.CurrentDomain.BaseDirectory;
                }

                if (!string.IsNullOrEmpty(settings.LastDestDir))
                {
                    txtDest.Text = settings.LastDestDir;
                }
            }
            else
            {
                txtSource.Text = AppDomain.CurrentDomain.BaseDirectory;
            }

            UpdateMenuChecks();
        }

        private void UpdateMenuChecks()
        {
            var settings = SettingsManager.Current;

            menuThemeDark.Checked = settings.Theme == AppTheme.Dark;
            menuThemeLight.Checked = settings.Theme == AppTheme.Light;
            menuThemeSystem.Checked = settings.Theme == AppTheme.System;

            menuLogVerbose.Checked = settings.LogLevel == AppLogLevel.Verbose;
            menuLogSummary.Checked = settings.LogLevel == AppLogLevel.Summary;
            menuLogWarnings.Checked = settings.LogLevel == AppLogLevel.WarningsAndErrors;
            menuLogErrors.Checked = settings.LogLevel == AppLogLevel.ErrorsOnly;
        }

        private void SetTheme(AppTheme theme)
        {
            SettingsManager.Current.Theme = theme;
            SettingsManager.SaveSettings();
            UpdateMenuChecks();
            ApplyCurrentTheme();
        }

        private void SetLogLevel(AppLogLevel level)
        {
            SettingsManager.Current.LogLevel = level;
            _engine.ConfiguredLogLevel = level;
            SettingsManager.SaveSettings();
            UpdateMenuChecks();
            LogToConsole($"[Ajuste] Nivel de log cambiado a: {level}", LogLevel.Info);
        }

        private void ApplyCurrentTheme()
        {
            var colors = ThemeManager.GetColors(SettingsManager.Current.Theme);

            BackColor = colors.FormBackground;
            ForeColor = colors.TextPrimary;

            // Menús
            menuStripMain.BackColor = colors.MenuBackground;
            menuStripMain.ForeColor = colors.MenuText;
            menuStripMain.Renderer = ThemeManager.CreateMenuRenderer(colors);

            // Paneles
            tblConfig.BackColor = colors.PanelBackground;
            tblBottom.BackColor = colors.PanelBackground;
            pnlCenter.BackColor = colors.FormBackground;

            // Etiquetas
            lblSource.ForeColor = colors.TextSecondary;
            lblDest.ForeColor = colors.TextSecondary;
            lblBuffer.ForeColor = colors.TextSecondary;
            lblProgress.ForeColor = colors.TextSecondary;
            lblCurrentBar.ForeColor = colors.TextMuted;
            lblOverallBar.ForeColor = colors.TextMuted;

            // Cajas de texto y campos
            txtSource.BackColor = colors.ControlBackground;
            txtSource.ForeColor = colors.TextPrimary;

            txtDest.BackColor = colors.ControlBackground;
            txtDest.ForeColor = colors.TextPrimary;

            numBuffer.BackColor = colors.ControlBackground;
            numBuffer.ForeColor = colors.TextPrimary;

            // Logs
            txtLog.BackColor = colors.LogBackground;
            txtLog.ForeColor = colors.LogText;

            // Barras de progreso
            progressBarCurrent.BackColor = colors.ControlBackground;
            progressBarCurrent.ProgressColor = colors.AccentSecondary;

            progressBarOverall.BackColor = colors.ControlBackground;
            progressBarOverall.ProgressColor = colors.AccentPrimary;

            // Botones
            RefreshButtonTheme(btnBrowseSource);
            RefreshButtonTheme(btnBrowseDest);
            RefreshButtonTheme(btnOpenSettings);
            RefreshButtonTheme(btnPause);
            RefreshButtonTheme(btnAction);

            Invalidate(true);
        }

        private void TogglePause()
        {
            if (!_isProcessing) return;

            if (_engine.IsPaused)
            {
                _engine.Resume();
            }
            else
            {
                _engine.Pause();
            }
        }

        private void UpdatePauseState(bool isPaused)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => UpdatePauseState(isPaused)));
                return;
            }

            if (isPaused)
            {
                btnPause.Text = "▶ Reanudar";
                btnPause.BackColor = Color.FromArgb(76, 175, 80); // Verde
                itemMenuPause.Text = "▶ &Reanudar Proceso";
                lblProgress.Text = "⏸ [PAUSADO] Proceso en espera. Puedes liberar espacio en disco antes de reanudar.";
            }
            else
            {
                btnPause.Text = "⏸ Pausar";
                btnPause.BackColor = Color.FromArgb(255, 152, 0); // Ámbar/Naranja
                itemMenuPause.Text = "⏸ &Pausar Proceso";
            }
        }

        private void OpenSettingsDialog()
        {
            using (var dlg = new SettingsForm())
            {
                dlg.SettingsChanged += () =>
                {
                    LoadAppSettings();
                    ApplyCurrentTheme();
                };
                dlg.ShowDialog(this);
            }
        }

        private void ShowAboutDialog()
        {
            MessageBox.Show(
                this,
                "Descompresor Inteligente v1.0.0\n\n" +
                "Herramienta avanzada de descompresión recursiva para Windows.\n" +
                "Soporta multi-volumen, verificación de espacio en disco, pausa interactiva y aplanado de carpetas raíz.\n\n" +
                "Desarrollado con .NET 10.0 y SharpCompress.",
                "Acerca de Descomprimir",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information
            );
        }

        private void OpenFolderInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                MessageBox.Show(this, "La carpeta indicada no existe actualmente.", "Aviso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true,
                    Verb = "open"
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"No se pudo abrir la carpeta: {ex.Message}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void BrowseFolder(TextBox textBox)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                if (!string.IsNullOrEmpty(textBox.Text) && Directory.Exists(textBox.Text))
                {
                    dialog.InitialDirectory = textBox.Text;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    textBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void LogToConsole(string message, LogLevel level)
        {
            _logQueue.Enqueue((message, level));
        }

        private void FlushLogQueue()
        {
            if (_logQueue.IsEmpty || txtLog.IsDisposed) return;

            bool hadMessages = false;
            while (_logQueue.TryDequeue(out var item))
            {
                hadMessages = true;
                Color color = txtLog.ForeColor;
                switch (item.Level)
                {
                    case LogLevel.Info:
                        color = txtLog.ForeColor;
                        break;
                    case LogLevel.Warning:
                        color = Color.FromArgb(255, 193, 7); // Amarillo
                        break;
                    case LogLevel.Error:
                        color = Color.FromArgb(244, 67, 54); // Rojo
                        break;
                    case LogLevel.Success:
                        color = Color.FromArgb(0, 230, 118); // Verde
                        break;
                    case LogLevel.Header:
                        color = Color.FromArgb(0, 188, 212); // Cyan
                        break;
                }

                txtLog.SelectionStart = txtLog.TextLength;
                txtLog.SelectionLength = 0;
                txtLog.SelectionColor = color;
                txtLog.AppendText(item.Message + Environment.NewLine);
                txtLog.SelectionColor = txtLog.ForeColor;
            }

            if (hadMessages && SettingsManager.Current.AutoScrollLogs)
            {
                txtLog.ScrollToCaret();
            }
        }

        private void UpdateProgress(int processed, int total)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => UpdateProgress(processed, total)));
                return;
            }

            progressBarOverall.Maximum = total;
            progressBarOverall.Value = processed;
            lblProgress.Text = $"Procesados: {processed} de {total} archivos comprimidos";
        }

        private void UpdateProgressDetailed(DecompressionProgressInfo info)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => UpdateProgressDetailed(info)));
                return;
            }

            progressBarCurrent.Maximum = 100;
            progressBarCurrent.Value = (int)Math.Round(info.CurrentArchivePercentage);

            progressBarOverall.Maximum = 100;
            progressBarOverall.Value = (int)Math.Round(info.OverallPercentage);

            lblProgress.Text = $"Archivo actual: {info.CurrentArchiveName} ({info.CurrentArchivePercentage:0}%) | Total: {info.ProcessedArchivesCount} de {info.TotalArchivesCount} ({info.OverallPercentage:0}% del tamaño total)";
        }

        private async void BtnAction_Click(object sender, EventArgs e)
        {
            if (_isProcessing)
            {
                // Modo CANCELAR
                if (SettingsManager.Current.ConfirmCancellation)
                {
                    var confirm = MessageBox.Show(
                        this,
                        "¿Estás seguro de que deseas cancelar la descompresión en curso?",
                        "Confirmar Cancelación",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question
                    );
                    if (confirm != DialogResult.Yes)
                    {
                        return;
                    }
                }

                if (_cts != null && !_cts.IsCancellationRequested)
                {
                    LogToConsole("\nCancelando proceso a petición del usuario...", LogLevel.Warning);
                    
                    // Si estaba en pausa, reanudar para permitir que la cancelación proceda
                    if (_engine.IsPaused)
                    {
                        _engine.Resume();
                    }

                    _cts.Cancel();
                    btnAction.Enabled = false;
                    btnAction.Text = "Cancelando...";
                    btnPause.Enabled = false;
                }
                return;
            }

            // Modo INICIAR
            string source = txtSource.Text.Trim();
            string dest = txtDest.Text.Trim();
            int buffer = (int)numBuffer.Value;

            if (string.IsNullOrEmpty(source) || !Directory.Exists(source))
            {
                MessageBox.Show(this, "El directorio de origen no es válido o no existe.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (string.IsNullOrEmpty(dest))
            {
                MessageBox.Show(this, "Debe especificar un directorio de destino.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            // Guardar rutas usadas si recordar está activo
            if (SettingsManager.Current.RememberLastFolders)
            {
                SettingsManager.Current.LastSourceDir = source;
                SettingsManager.Current.LastDestDir = dest;
                SettingsManager.SaveSettings();
            }

            // Cambiar estados de UI a "Procesando"
            _isProcessing = true;
            btnAction.Text = "Cancelar";
            btnAction.BackColor = Color.FromArgb(244, 67, 54);

            btnPause.Visible = true;
            btnPause.Enabled = true;
            btnPause.Text = "⏸ Pausar";
            btnPause.BackColor = Color.FromArgb(255, 152, 0);
            itemMenuPause.Enabled = true;

            txtSource.ReadOnly = true;
            txtDest.ReadOnly = true;
            numBuffer.Enabled = false;
            txtLog.Clear();
            progressBarCurrent.Value = 0;
            progressBarOverall.Value = 0;

            _cts = new CancellationTokenSource();
            _engine.ConfiguredLogLevel = SettingsManager.Current.LogLevel;
            _engine.MaxDegreeOfParallelism = SettingsManager.Current.MaxDegreeOfParallelism;
            _engine.Passwords = SettingsManager.Current.Passwords;

            bool wasCompletedWithoutCancellation = false;

            try
            {
                await Task.Run(async () =>
                {
                    await _engine.RunDecompressionAsync(source, dest, buffer, _cts.Token);
                });
                wasCompletedWithoutCancellation = true;
            }
            catch (OperationCanceledException)
            {
                LogToConsole("\n[CANCELADO] El usuario canceló la operación de descompresión.", LogLevel.Warning);
            }
            catch (Exception ex)
            {
                LogToConsole($"\n[ERROR INESPERADO] {ex.Message}", LogLevel.Error);
            }
            finally
            {
                FlushLogQueue();
                _isProcessing = false;
                RefreshButtonTheme(btnAction);
                btnAction.Text = "Iniciar Descompresión";
                btnAction.Enabled = true;

                btnPause.Visible = false;
                btnPause.Enabled = false;
                itemMenuPause.Enabled = false;

                txtSource.ReadOnly = false;
                txtDest.ReadOnly = false;
                numBuffer.Enabled = true;

                if (_cts != null)
                {
                    _cts.Dispose();
                    _cts = null;
                }

                if (wasCompletedWithoutCancellation && SettingsManager.Current.PlayCompletionSound)
                {
                    try
                    {
                        SystemSounds.Asterisk.Play();
                    }
                    catch
                    {
                    }
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_isProcessing)
            {
                var confirm = MessageBox.Show(
                    this,
                    "Hay un proceso de descompresión en curso.\n¿Deseas cancelarlo y salir de la aplicación?",
                    "Confirmar Salida",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);

                if (confirm != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }

                _cts?.Cancel();
                _engine?.Resume();
            }

            _logFlushTimer?.Stop();
            _logFlushTimer?.Dispose();
            _logFlushTimer = null;

            base.OnFormClosing(e);
        }
    }
}
