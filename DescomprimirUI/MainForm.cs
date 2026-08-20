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

        // Tarjetas y Paneles Fluent
        private Panel pnlHeroCard;
        private Label lblHeroStatusDot;
        private Label lblHeroStatusText;
        private FlowLayoutPanel pnlHeroBadges;

        private Panel pnlConfigOuter;
        private FluentCardPanel cardConfig;
        private TableLayoutPanel tblConfig;
        private Label lblSource;
        private Label lblDest;
        private Label lblBuffer;
        private TextBox txtSource;
        private TextBox txtDest;
        private Button btnBrowseSource;
        private Button btnBrowseDest;
        private NumericUpDown numBuffer;
        private Button btnOpenSettings;

        private Panel pnlBottomActions;
        private FluentCardPanel cardProgress;
        private TableLayoutPanel tblProgress;
        private Label lblProgressStatus;
        private Label lblCurrentBar;
        private Label lblOverallBar;
        private Label lblOverallPercentBadge;
        private FlatProgressBar progressBarCurrent;
        private FlatProgressBar progressBarOverall;

        private Panel pnlLogOuter;
        private FluentCardPanel cardLog;
        private Panel pnlLogToolbar;
        private RichTextBox txtLog;
        private Button btnLogCopy;
        private Button btnLogClear;
        private CheckBox chkLogAutoScroll;

        private FlowLayoutPanel pnlActionButtons;
        private Button btnAction;
        private Button btnPause;

        private bool _isProcessing = false;
        private DecompressorEngine _engine;
        private CancellationTokenSource _cts;

        private readonly ConcurrentQueue<(string Message, LogLevel Level)> _logQueue = new ConcurrentQueue<(string, LogLevel)>();
        private System.Windows.Forms.Timer _logFlushTimer;

        public MainForm()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);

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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var effectiveTheme = SettingsManager.GetEffectiveTheme(SettingsManager.Current.Theme);
            ThemeManager.ApplyImmersiveDarkMode(Handle, effectiveTheme == AppTheme.Dark);
        }

        private void InitializeComponent()
        {
            // --- VENTANA PRINCIPAL ---
            Text = "Descompresor Inteligente - Suite de Alto Rendimiento";
            Size = new Size(940, 750);
            MinimumSize = new Size(800, 620);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;
            AllowDrop = true;
            DragEnter += MainForm_DragEnter;
            DragDrop += MainForm_DragDrop;

            // --- 1. MENÚ PRINCIPAL ---
            menuStripMain = new MenuStrip
            {
                Dock = DockStyle.Top,
                Font = new Font("Segoe UI", 9F)
            };

            var menuFile = new ToolStripMenuItem("&Archivo");
            var itemSelectSource = new ToolStripMenuItem("Seleccionar &Origen...", null, (s, e) => BrowseFolder(txtSource));
            var itemSelectDest = new ToolStripMenuItem("Seleccionar &Destino...", null, (s, e) => BrowseFolder(txtDest));
            var itemExit = new ToolStripMenuItem("&Salir", null, (s, e) => Close()) { ShortcutKeys = Keys.Alt | Keys.F4 };
            menuFile.DropDownItems.AddRange(new ToolStripItem[] { itemSelectSource, itemSelectDest, new ToolStripSeparator(), itemExit });

            var menuOptions = new ToolStripMenuItem("&Opciones");
            var itemSettings = new ToolStripMenuItem("&Configuración y Preferencias...", null, (s, e) => OpenSettingsDialog())
            {
                ShortcutKeys = Keys.Control | Keys.P
            };

            var menuTheme = new ToolStripMenuItem("&Tema de Apariencia");
            menuThemeDark = new ToolStripMenuItem("&Oscuro", null, (s, e) => SetTheme(AppTheme.Dark));
            menuThemeLight = new ToolStripMenuItem("&Claro", null, (s, e) => SetTheme(AppTheme.Light));
            menuThemeSystem = new ToolStripMenuItem("Automático (&Sistema)", null, (s, e) => SetTheme(AppTheme.System));
            menuTheme.DropDownItems.AddRange(new ToolStripItem[] { menuThemeDark, menuThemeLight, menuThemeSystem });

            var menuLogLevel = new ToolStripMenuItem("&Nivel de Registro (Logs)");
            menuLogVerbose = new ToolStripMenuItem("&Completo / Detallado", null, (s, e) => SetLogLevel(AppLogLevel.Verbose));
            menuLogSummary = new ToolStripMenuItem("&Resumen por Fichero", null, (s, e) => SetLogLevel(AppLogLevel.Summary));
            menuLogWarnings = new ToolStripMenuItem("&Advertencias y Errores", null, (s, e) => SetLogLevel(AppLogLevel.WarningsAndErrors));
            menuLogErrors = new ToolStripMenuItem("Solo &Errores", null, (s, e) => SetLogLevel(AppLogLevel.ErrorsOnly));
            menuLogLevel.DropDownItems.AddRange(new ToolStripItem[] { menuLogVerbose, menuLogSummary, menuLogWarnings, menuLogErrors });

            menuOptions.DropDownItems.AddRange(new ToolStripItem[] { itemSettings, new ToolStripSeparator(), menuTheme, menuLogLevel });

            var menuTools = new ToolStripMenuItem("&Herramientas");
            itemMenuPause = new ToolStripMenuItem("⏸ &Pausar / Reanudar Proceso", null, (s, e) => TogglePause()) { Enabled = false, ShortcutKeys = Keys.F5 };
            var itemClearLog = new ToolStripMenuItem("&Limpiar Registro", null, (s, e) => txtLog.Clear()) { ShortcutKeys = Keys.Control | Keys.L };
            var itemOpenSource = new ToolStripMenuItem("Abrir Carpeta &Origen", null, (s, e) => OpenFolderInExplorer(txtSource.Text));
            var itemOpenDest = new ToolStripMenuItem("Abrir Carpeta &Destino", null, (s, e) => OpenFolderInExplorer(txtDest.Text));
            menuTools.DropDownItems.AddRange(new ToolStripItem[] { itemMenuPause, new ToolStripSeparator(), itemClearLog, new ToolStripSeparator(), itemOpenSource, itemOpenDest });

            var menuHelp = new ToolStripMenuItem("A&yuda");
            var itemAbout = new ToolStripMenuItem("&Acerca de Descomprimir...", null, (s, e) => ShowAboutDialog());
            menuHelp.DropDownItems.Add(itemAbout);

            menuStripMain.Items.AddRange(new ToolStripItem[] { menuFile, menuOptions, menuTools, menuHelp });
            MainMenuStrip = menuStripMain;

            // --- 2. HERO STATUS BAR ---
            pnlHeroCard = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                Padding = new Padding(20, 8, 20, 8)
            };

            lblHeroStatusDot = new Label
            {
                Text = "●",
                AutoSize = true,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = Color.FromArgb(34, 197, 94),
                Dock = DockStyle.Left,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0)
            };

            lblHeroStatusText = new Label
            {
                Text = "Listo para iniciar",
                AutoSize = false,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(6, 0, 0, 0)
            };

            pnlHeroBadges = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(0)
            };

            pnlHeroBadges.Controls.Add(CreateBadgePill("⚡ Multi-Core"));
            pnlHeroBadges.Controls.Add(CreateBadgePill("📦 Multi-Volumen"));
            pnlHeroBadges.Controls.Add(CreateBadgePill("📂 Auto-Done"));

            pnlHeroCard.Controls.Add(lblHeroStatusText);
            pnlHeroCard.Controls.Add(lblHeroStatusDot);
            pnlHeroCard.Controls.Add(pnlHeroBadges);

            // --- 3. CARD CONFIGURACIÓN & RUTAS ---
            pnlConfigOuter = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 8, 16, 8)
            };

            cardConfig = new FluentCardPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BorderRadius = 8,
                Padding = new Padding(14, 12, 14, 12)
            };

            tblConfig = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 4,
                Margin = new Padding(0)
            };
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115F));
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125F));

            lblSource = new Label
            {
                Text = "📁 Carpeta Origen (escaneo recursivo):",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 4)
            };

            txtSource = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5F),
                Margin = new Padding(0, 0, 8, 10),
                AllowDrop = true
            };
            txtSource.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            txtSource.DragDrop += (s, e) => {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    txtSource.Text = Directory.Exists(files[0]) ? files[0] : Path.GetDirectoryName(files[0]);
                }
            };

            btnBrowseSource = CreateFluentButton("Examinar...", 110, 30);
            btnBrowseSource.Dock = DockStyle.Fill;
            btnBrowseSource.Margin = new Padding(0, 0, 8, 10);
            btnBrowseSource.Click += (s, e) => BrowseFolder(txtSource);

            btnOpenSettings = CreateFluentButton("⚙ Preferencias", 120, 30);
            btnOpenSettings.Dock = DockStyle.Fill;
            btnOpenSettings.Margin = new Padding(0, 0, 0, 10);
            btnOpenSettings.Click += (s, e) => OpenSettingsDialog();

            lblDest = new Label
            {
                Text = "📥 Carpeta Destino (extracción):",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 4)
            };

            lblBuffer = new Label
            {
                Text = "Margen Libre (MB):",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 4)
            };

            txtDest = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5F),
                Margin = new Padding(0, 0, 8, 0),
                AllowDrop = true
            };
            txtDest.DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            txtDest.DragDrop += (s, e) => {
                if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
                {
                    txtDest.Text = Directory.Exists(files[0]) ? files[0] : Path.GetDirectoryName(files[0]);
                }
            };

            btnBrowseDest = CreateFluentButton("Examinar...", 110, 30);
            btnBrowseDest.Dock = DockStyle.Fill;
            btnBrowseDest.Margin = new Padding(0, 0, 8, 0);
            btnBrowseDest.Click += (s, e) => BrowseFolder(txtDest);

            numBuffer = new NumericUpDown
            {
                Dock = DockStyle.Fill,
                Minimum = 0,
                Maximum = 10000,
                Value = 50,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 9.5F),
                Margin = new Padding(0)
            };

            tblConfig.Controls.Add(lblSource, 0, 0);
            tblConfig.SetColumnSpan(lblSource, 3);
            tblConfig.Controls.Add(txtSource, 0, 1);
            tblConfig.Controls.Add(btnBrowseSource, 1, 1);
            tblConfig.Controls.Add(btnOpenSettings, 2, 1);

            tblConfig.Controls.Add(lblDest, 0, 2);
            tblConfig.SetColumnSpan(lblDest, 2);
            tblConfig.Controls.Add(lblBuffer, 2, 2);

            tblConfig.Controls.Add(txtDest, 0, 3);
            tblConfig.Controls.Add(btnBrowseDest, 1, 3);
            tblConfig.Controls.Add(numBuffer, 2, 3);

            cardConfig.Controls.Add(tblConfig);
            pnlConfigOuter.Controls.Add(cardConfig);

            // --- 4. PANEL INFERIOR (Progreso y Acciones) ---
            pnlBottomActions = new Panel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 8, 16, 16)
            };

            cardProgress = new FluentCardPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BorderRadius = 8,
                Padding = new Padding(14, 10, 14, 12),
                Margin = new Padding(0, 0, 0, 10)
            };

            tblProgress = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 3,
                Margin = new Padding(0)
            };
            tblProgress.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70F));
            tblProgress.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblProgress.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70F));

            lblProgressStatus = new Label
            {
                Text = "Esperando inicio de operación...",
                Dock = DockStyle.Fill,
                AutoSize = false,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                Margin = new Padding(0, 0, 0, 6)
            };

            lblOverallPercentBadge = new Label
            {
                Text = "0%",
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                Dock = DockStyle.Right,
                TextAlign = ContentAlignment.MiddleRight,
                Margin = new Padding(0, 0, 0, 6)
            };

            lblCurrentBar = new Label
            {
                Text = "Archivo:",
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 8, 6)
            };
            progressBarCurrent = new FlatProgressBar
            {
                Dock = DockStyle.Fill,
                Height = 10,
                BorderRadius = 4,
                ProgressColor = Color.FromArgb(2, 132, 199),
                Margin = new Padding(0, 0, 0, 6)
            };

            lblOverallBar = new Label
            {
                Text = "Total:",
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 8, 0)
            };
            progressBarOverall = new FlatProgressBar
            {
                Dock = DockStyle.Fill,
                Height = 10,
                BorderRadius = 4,
                ProgressColor = Color.FromArgb(0, 168, 150),
                Margin = new Padding(0)
            };

            tblProgress.Controls.Add(lblProgressStatus, 0, 0);
            tblProgress.SetColumnSpan(lblProgressStatus, 2);
            tblProgress.Controls.Add(lblOverallPercentBadge, 2, 0);

            tblProgress.Controls.Add(lblCurrentBar, 0, 1);
            tblProgress.Controls.Add(progressBarCurrent, 1, 1);
            tblProgress.SetColumnSpan(progressBarCurrent, 2);

            tblProgress.Controls.Add(lblOverallBar, 0, 2);
            tblProgress.Controls.Add(progressBarOverall, 1, 2);
            tblProgress.SetColumnSpan(progressBarOverall, 2);

            cardProgress.Controls.Add(tblProgress);

            pnlActionButtons = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Margin = new Padding(0),
                Padding = new Padding(0, 10, 0, 0)
            };

            btnAction = CreateFluentButton("Iniciar Descompresión", 200, 42);
            btnAction.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnAction.Click += BtnAction_Click;
            btnAction.Margin = new Padding(8, 0, 0, 0);

            btnPause = CreateFluentButton("⏸ Pausar", 120, 42);
            btnPause.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnPause.Visible = false;
            btnPause.Margin = new Padding(0);
            btnPause.Click += (s, e) => TogglePause();

            pnlActionButtons.Controls.Add(btnAction);
            pnlActionButtons.Controls.Add(btnPause);

            pnlBottomActions.Controls.Add(pnlActionButtons);
            pnlBottomActions.Controls.Add(cardProgress);

            // --- 5. TARJETA CENTRAL DE TERMINAL / REGISTRO ---
            pnlLogOuter = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16, 4, 16, 4)
            };

            cardLog = new FluentCardPanel
            {
                Dock = DockStyle.Fill,
                BorderRadius = 8,
                Padding = new Padding(1)
            };

            pnlLogToolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 34,
                Padding = new Padding(10, 4, 10, 4)
            };

            Label lblLogTitle = new Label
            {
                Text = "📟 Registro y Diagnóstico en Tiempo Real",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                Dock = DockStyle.Left,
                TextAlign = ContentAlignment.MiddleLeft
            };

            FlowLayoutPanel pnlLogActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0)
            };

            chkLogAutoScroll = new CheckBox
            {
                Text = "Auto-scroll",
                Checked = true,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5F),
                Dock = DockStyle.Right,
                Margin = new Padding(0, 4, 10, 0),
                Cursor = Cursors.Hand
            };
            chkLogAutoScroll.CheckedChanged += (s, e) => SettingsManager.Current.AutoScrollLogs = chkLogAutoScroll.Checked;

            btnLogCopy = CreateToolButton("📋 Copiar", (s, e) => {
                if (!string.IsNullOrEmpty(txtLog.Text))
                {
                    Clipboard.SetText(txtLog.Text);
                    LogToConsole("  [SISTEMA] Registro copiado al portapapeles.", LogLevel.Info);
                }
            });

            btnLogClear = CreateToolButton("🧹 Limpiar", (s, e) => txtLog.Clear());

            pnlLogActions.Controls.Add(chkLogAutoScroll);
            pnlLogActions.Controls.Add(btnLogCopy);
            pnlLogActions.Controls.Add(btnLogClear);

            pnlLogToolbar.Controls.Add(pnlLogActions);
            pnlLogToolbar.Controls.Add(lblLogTitle);

            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                BorderStyle = BorderStyle.None,
                ReadOnly = true
            };

            cardLog.Controls.Add(txtLog);
            cardLog.Controls.Add(pnlLogToolbar);

            pnlLogOuter.Controls.Add(cardLog);

            // Orden jerárquico de controles
            Controls.AddRange(new Control[] { pnlLogOuter, pnlBottomActions, pnlConfigOuter, pnlHeroCard, menuStripMain });
        }

        private Control CreateBadgePill(string text)
        {
            var lbl = new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Padding = new Padding(8, 3, 8, 3),
                Margin = new Padding(4, 0, 0, 0)
            };
            return lbl;
        }

        private Button CreateFluentButton(string text, int width, int height)
        {
            Button btn = new Button
            {
                Text = text,
                Size = new Size(width, height),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.MouseEnter += (s, e) => btn.BackColor = ThemeManager.DarkTheme.AccentHover;
            btn.MouseLeave += (s, e) => RefreshButtonTheme(btn);
            return btn;
        }

        private Button CreateToolButton(string text, EventHandler onClick)
        {
            Button btn = new Button
            {
                Text = text,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8F),
                Margin = new Padding(4, 0, 0, 0),
                Padding = new Padding(6, 2, 6, 2)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += onClick;
            return btn;
        }

        private void MainForm_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effect = DragDropEffects.Copy;
            }
        }

        private void MainForm_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                string dropped = files[0];
                if (Directory.Exists(dropped))
                {
                    txtSource.Text = dropped;
                }
                else if (File.Exists(dropped))
                {
                    txtSource.Text = Path.GetDirectoryName(dropped);
                }
            }
        }

        private void ApplyCurrentTheme()
        {
            var colors = ThemeManager.GetColors(SettingsManager.Current.Theme);
            var isDark = SettingsManager.GetEffectiveTheme(SettingsManager.Current.Theme) == AppTheme.Dark;

            ThemeManager.ApplyImmersiveDarkMode(Handle, isDark);

            // Ventana Principal y Menú
            BackColor = colors.FormBackground;
            ForeColor = colors.TextPrimary;

            menuStripMain.Renderer = ThemeManager.CreateMenuRenderer(colors);
            menuStripMain.BackColor = colors.MenuBackground;
            menuStripMain.ForeColor = colors.MenuText;

            // Hero Card
            pnlHeroCard.BackColor = colors.PanelBackground;
            lblHeroStatusText.ForeColor = colors.TextPrimary;

            foreach (Control badge in pnlHeroBadges.Controls)
            {
                badge.BackColor = colors.BadgeBackground;
                badge.ForeColor = colors.BadgeText;
            }

            // Card Configuración
            pnlConfigOuter.BackColor = colors.FormBackground;
            cardConfig.CardBackColor = colors.CardBackground;
            cardConfig.BorderColor = colors.CardBorder;
            tblConfig.BackColor = colors.CardBackground;

            lblSource.ForeColor = colors.TextPrimary;
            lblDest.ForeColor = colors.TextPrimary;
            lblBuffer.ForeColor = colors.TextPrimary;

            txtSource.BackColor = colors.ControlBackground;
            txtSource.ForeColor = colors.TextPrimary;
            txtDest.BackColor = colors.ControlBackground;
            txtDest.ForeColor = colors.TextPrimary;
            numBuffer.BackColor = colors.ControlBackground;
            numBuffer.ForeColor = colors.TextPrimary;

            // Card Progreso
            pnlBottomActions.BackColor = colors.FormBackground;
            cardProgress.CardBackColor = colors.CardBackground;
            cardProgress.BorderColor = colors.CardBorder;

            lblProgressStatus.ForeColor = colors.TextSecondary;
            lblOverallPercentBadge.ForeColor = colors.AccentPrimary;
            lblCurrentBar.ForeColor = colors.TextMuted;
            lblOverallBar.ForeColor = colors.TextMuted;

            progressBarCurrent.BackColor = colors.ControlBackground;
            progressBarCurrent.BorderColor = colors.CardBorder;
            progressBarCurrent.ProgressColor = colors.AccentSecondary;

            progressBarOverall.BackColor = colors.ControlBackground;
            progressBarOverall.BorderColor = colors.CardBorder;
            progressBarOverall.ProgressColor = colors.AccentPrimary;

            // Card Terminal
            pnlLogOuter.BackColor = colors.FormBackground;
            cardLog.CardBackColor = colors.LogBackground;
            cardLog.BorderColor = colors.CardBorder;
            pnlLogToolbar.BackColor = colors.CardBackground;

            txtLog.BackColor = colors.LogBackground;
            txtLog.ForeColor = colors.LogText;

            chkLogAutoScroll.ForeColor = colors.TextSecondary;
            btnLogCopy.BackColor = colors.ButtonDefaultBack;
            btnLogCopy.ForeColor = colors.ButtonDefaultFore;
            btnLogClear.BackColor = colors.ButtonDefaultBack;
            btnLogClear.ForeColor = colors.ButtonDefaultFore;

            // Botones
            RefreshButtonTheme(btnBrowseSource);
            RefreshButtonTheme(btnBrowseDest);
            RefreshButtonTheme(btnOpenSettings);
            RefreshButtonTheme(btnPause);
            RefreshButtonTheme(btnAction);

            Invalidate(true);
        }

        private void RefreshButtonTheme(Button btn)
        {
            var colors = ThemeManager.GetColors(SettingsManager.Current.Theme);
            if (btn == btnAction)
            {
                btn.BackColor = _isProcessing ? Color.FromArgb(239, 68, 68) : colors.AccentPrimary;
                btn.ForeColor = Color.White;
            }
            else if (btn == btnPause)
            {
                btn.BackColor = _engine.IsPaused ? Color.FromArgb(34, 197, 94) : Color.FromArgb(245, 158, 11);
                btn.ForeColor = Color.White;
            }
            else
            {
                btn.BackColor = colors.ButtonDefaultBack;
                btn.ForeColor = colors.ButtonDefaultFore;
            }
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
            SettingsManager.SaveSettings();
            _engine.ConfiguredLogLevel = level;
            UpdateMenuChecks();
            LogToConsole($"  [CONFIG] Nivel de log actualizado a: {level}", LogLevel.Info);
        }

        private void UpdateMenuChecks()
        {
            var theme = SettingsManager.Current.Theme;
            menuThemeDark.Checked = theme == AppTheme.Dark;
            menuThemeLight.Checked = theme == AppTheme.Light;
            menuThemeSystem.Checked = theme == AppTheme.System;

            var logLevel = SettingsManager.Current.LogLevel;
            menuLogVerbose.Checked = logLevel == AppLogLevel.Verbose;
            menuLogSummary.Checked = logLevel == AppLogLevel.Summary;
            menuLogWarnings.Checked = logLevel == AppLogLevel.WarningsAndErrors;
            menuLogErrors.Checked = logLevel == AppLogLevel.ErrorsOnly;
        }

        private void UpdateProgress(int processed, int total)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => UpdateProgress(processed, total)));
                return;
            }

            progressBarOverall.Maximum = total > 0 ? total : 1;
            progressBarOverall.Value = processed;

            int pct = total > 0 ? (int)((processed * 100.0) / total) : 0;
            lblOverallPercentBadge.Text = $"{pct}%";
            lblProgressStatus.Text = $"Archivos procesados: {processed} de {total}";
        }

        private void UpdateProgressDetailed(DecompressionProgressInfo info)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => UpdateProgressDetailed(info)));
                return;
            }

            progressBarCurrent.Maximum = 100;
            progressBarCurrent.Value = (int)Math.Clamp(info.CurrentArchivePercentage, 0, 100);

            progressBarOverall.Maximum = 100;
            progressBarOverall.Value = (int)Math.Clamp(info.OverallPercentage, 0, 100);
            lblOverallPercentBadge.Text = $"{info.OverallPercentage:0.0}%";

            if (!string.IsNullOrEmpty(info.CurrentArchiveName))
            {
                lblProgressStatus.Text = $"Extrayendo: {info.CurrentArchiveName} ({info.CurrentArchivePercentage:0.0}%)";
            }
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
                btnPause.BackColor = Color.FromArgb(34, 197, 94);
                itemMenuPause.Text = "▶ &Reanudar Proceso";
                lblHeroStatusDot.ForeColor = Color.FromArgb(245, 158, 11);
                lblHeroStatusText.Text = "Pausado (libera espacio en disco o reanuda)";
            }
            else
            {
                btnPause.Text = "⏸ Pausar";
                btnPause.BackColor = Color.FromArgb(245, 158, 11);
                itemMenuPause.Text = "⏸ &Pausar Proceso";
                lblHeroStatusDot.ForeColor = Color.FromArgb(2, 132, 199);
                lblHeroStatusText.Text = "Descomprimiendo en paralelo...";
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
                "Descompresor Inteligente v1.0.0 (Fluent Design Edition)\n\n" +
                "Herramienta avanzada de descompresión recursiva multinúcleo para Windows.\n" +
                "Arquitectura .NET 10.0 con SharpCompress, soporte multi-volumen y seguridad anti-Zip Slip.",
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
                    case LogLevel.Debug:
                        color = Color.FromArgb(192, 132, 252); // Violeta/Púrpura Fluent
                        break;
                    case LogLevel.Info:
                        color = txtLog.ForeColor;
                        break;
                    case LogLevel.Warning:
                        color = Color.FromArgb(245, 158, 11); // Ámbar Fluent
                        break;
                    case LogLevel.Error:
                        color = Color.FromArgb(239, 68, 68);  // Rojo Fluent
                        break;
                    case LogLevel.Success:
                        color = Color.FromArgb(34, 197, 94);  // Verde Fluent
                        break;
                    case LogLevel.Header:
                        color = Color.FromArgb(56, 189, 248); // Cyan Fluent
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

        private void LoadAppSettings()
        {
            var settings = SettingsManager.Current;

            numBuffer.Value = Math.Clamp(settings.DefaultBufferMB, (int)numBuffer.Minimum, (int)numBuffer.Maximum);
            _engine.ConfiguredLogLevel = settings.LogLevel;
            _engine.Passwords = settings.Passwords;
            chkLogAutoScroll.Checked = settings.AutoScrollLogs;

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

        private async void BtnAction_Click(object sender, EventArgs e)
        {
            if (_isProcessing)
            {
                if (SettingsManager.Current.ConfirmCancellation)
                {
                    var confirm = MessageBox.Show(
                        this,
                        "¿Estás seguro de que deseas cancelar la descompresión en curso?",
                        "Confirmar Cancelación",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);

                    if (confirm != DialogResult.Yes)
                    {
                        return;
                    }
                }

                _cts?.Cancel();
                _engine?.Resume();
                btnAction.Enabled = false;
                btnAction.Text = "Cancelando...";
                return;
            }

            string source = txtSource.Text.Trim();
            string dest = txtDest.Text.Trim();
            int buffer = (int)numBuffer.Value;

            if (string.IsNullOrEmpty(dest))
            {
                MessageBox.Show(this, "Por favor, especifica una carpeta de destino para descomprimir los archivos.", "Falta Carpeta de Destino", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtDest.Focus();
                return;
            }

            if (!Directory.Exists(source))
            {
                MessageBox.Show(this, $"La carpeta de origen indicada no existe:\n{source}", "Carpeta No Encontrada", MessageBoxButtons.OK, MessageBoxIcon.Error);
                txtSource.Focus();
                return;
            }

            if (SettingsManager.Current.RememberLastFolders)
            {
                SettingsManager.Current.LastSourceDir = source;
                SettingsManager.Current.LastDestDir = dest;
                SettingsManager.SaveSettings();
            }

            _isProcessing = true;
            _cts = new CancellationTokenSource();

            btnAction.Text = "🛑 Detener";
            RefreshButtonTheme(btnAction);

            btnPause.Visible = true;
            btnPause.Enabled = true;
            btnPause.Text = "⏸ Pausar";
            btnPause.BackColor = Color.FromArgb(245, 158, 11);
            itemMenuPause.Enabled = true;

            txtSource.ReadOnly = true;
            txtDest.ReadOnly = true;
            numBuffer.Enabled = false;

            lblHeroStatusDot.ForeColor = Color.FromArgb(2, 132, 199);
            lblHeroStatusText.Text = "Descomprimiendo en paralelo...";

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

                lblHeroStatusDot.ForeColor = Color.FromArgb(34, 197, 94);
                lblHeroStatusText.Text = "Listo";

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
