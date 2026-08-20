using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using DescomprimirUI.Controls;
using DescomprimirUI.Models;

namespace DescomprimirUI
{
    public class SettingsForm : Form
    {
        private TabControl tabControlMain;
        private TabPage tabAppearance;
        private TabPage tabPasswords;
        private TabPage tabPreferences;

        private TableLayoutPanel tblAppearance;
        private TableLayoutPanel tblPreferences;

        private GroupBox grpTheme;
        private FlowLayoutPanel pnlTheme;
        private GroupBox grpLogs;
        private TableLayoutPanel tblLogs;
        private GroupBox grpOptions;
        private TableLayoutPanel tblOptions;

        private RadioButton rbThemeDark;
        private RadioButton rbThemeLight;
        private RadioButton rbThemeSystem;

        private ComboBox cmbLogLevel;
        private NumericUpDown numDefaultBuffer;
        private FluentToggleSwitch swRememberFolders;
        private FluentToggleSwitch swAutoScroll;
        private FluentToggleSwitch swPlaySound;
        private FluentToggleSwitch swConfirmCancel;

        private TextBox txtPasswords;
        private Label lblPasswordCount;
        private Button btnClearPasswords;
        private Button btnPastePasswords;

        private Panel pnlBottomBar;
        private Button btnSave;
        private Button btnCancel;
        private Button btnReset;

        public event Action SettingsChanged;

        public SettingsForm()
        {
            InitializeComponent();
            LoadCurrentSettings();
            ApplyThemeToForm();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var isDark = SettingsManager.GetEffectiveTheme(SettingsManager.Current.Theme) == AppTheme.Dark;
            ThemeManager.ApplyImmersiveDarkMode(Handle, isDark);
        }

        private void InitializeComponent()
        {
            Text = "Configuración y Preferencias";
            ClientSize = new Size(680, 560);
            MinimumSize = new Size(580, 500);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;

            // --- PANEL INFERIOR FIJO PARA BOTONES ---
            pnlBottomBar = new Panel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 12, 16, 16)
            };

            TableLayoutPanel pnlButtons = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                AutoSize = true,
                Margin = new Padding(0)
            };
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            btnReset = new Button
            {
                Text = "Restablecer",
                Size = new Size(110, 36),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F)
            };
            btnReset.FlatAppearance.BorderSize = 0;
            btnReset.Click += BtnReset_Click;

            btnSave = new Button
            {
                Text = "Guardar",
                Size = new Size(110, 36),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += BtnSave_Click;

            btnCancel = new Button
            {
                Text = "Cancelar",
                DialogResult = DialogResult.Cancel,
                Size = new Size(100, 36),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F)
            };
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Click += (s, e) => Close();

            CancelButton = btnCancel;

            pnlButtons.Controls.Add(btnReset, 0, 0);
            pnlButtons.Controls.Add(new Panel { Dock = DockStyle.Fill }, 1, 0);
            pnlButtons.Controls.Add(btnSave, 2, 0);
            pnlButtons.Controls.Add(btnCancel, 3, 0);
            pnlBottomBar.Controls.Add(pnlButtons);

            // --- TAB CONTROL PRINCIPAL ---
            tabControlMain = new TabControl
            {
                Dock = DockStyle.Fill,
                Padding = new Point(16, 8),
                Font = new Font("Segoe UI", 9.5F, FontStyle.Regular)
            };

            tabAppearance = new TabPage("  🎨 Apariencia y Registro  ")
            {
                Padding = new Padding(16),
                AutoScroll = true
            };

            tabPasswords = new TabPage("  🔒 Contraseñas y Claves  ")
            {
                Padding = new Padding(16),
                AutoScroll = true
            };

            tabPreferences = new TabPage("  ⚙ Opciones Generales  ")
            {
                Padding = new Padding(16),
                AutoScroll = true
            };

            tabControlMain.TabPages.AddRange(new TabPage[] { tabAppearance, tabPasswords, tabPreferences });

            // ==========================================
            // PESTAÑA 1: APARIENCIA Y LOGS
            // ==========================================
            tblAppearance = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0)
            };
            tblAppearance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblAppearance.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblAppearance.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Grupo Tema
            grpTheme = new GroupBox
            {
                Text = "Tema Visual de la Aplicación",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 14, 16, 16),
                Margin = new Padding(0, 0, 0, 14),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            pnlTheme = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Margin = new Padding(0)
            };

            rbThemeDark = new RadioButton
            {
                Text = "🌙 Modo Oscuro",
                AutoSize = true,
                Margin = new Padding(0, 0, 24, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            rbThemeLight = new RadioButton
            {
                Text = "☀ Modo Claro",
                AutoSize = true,
                Margin = new Padding(0, 0, 24, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            rbThemeSystem = new RadioButton
            {
                Text = "💻 Sincronizar con el Sistema",
                AutoSize = true,
                Margin = new Padding(0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular)
            };

            pnlTheme.Controls.Add(rbThemeDark);
            pnlTheme.Controls.Add(rbThemeLight);
            pnlTheme.Controls.Add(rbThemeSystem);
            grpTheme.Controls.Add(pnlTheme);
            tblAppearance.Controls.Add(grpTheme, 0, 0);

            // Grupo Logs
            grpLogs = new GroupBox
            {
                Text = "Nivel de Detalle del Registro (Logs)",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 14, 16, 16),
                Margin = new Padding(0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            tblLogs = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            tblLogs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblLogs.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblLogs.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label lblLogHelp = new Label
            {
                Text = "Selecciona qué información mostrar durante la descompresión:",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                Margin = new Padding(0, 0, 0, 8)
            };

            cmbLogLevel = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Height = 30,
                Font = new Font("Segoe UI", 9.5F),
                Margin = new Padding(0, 0, 0, 4)
            };
#if DEBUG
            cmbLogLevel.Items.Add(new LogLevelItem(AppLogLevel.Debug, "🐞 Depuración / Debug (rutas internas, comandos 7z, streams y tiempos)"));
#endif
            cmbLogLevel.Items.Add(new LogLevelItem(AppLogLevel.Verbose, "Completo / Detallado (todos los eventos y pasos)"));
            cmbLogLevel.Items.Add(new LogLevelItem(AppLogLevel.Summary, "Resumen por fichero (tamaño, resultado y tiempo)"));
            cmbLogLevel.Items.Add(new LogLevelItem(AppLogLevel.WarningsAndErrors, "Advertencias y Errores únicamente"));
            cmbLogLevel.Items.Add(new LogLevelItem(AppLogLevel.ErrorsOnly, "Solo Errores críticos"));

            tblLogs.Controls.Add(lblLogHelp, 0, 0);
            tblLogs.Controls.Add(cmbLogLevel, 0, 1);
            grpLogs.Controls.Add(tblLogs);
            tblAppearance.Controls.Add(grpLogs, 0, 1);

            tabAppearance.Controls.Add(tblAppearance);

            // ==========================================
            // PESTAÑA 2: CONTRASEÑAS
            // ==========================================
            TableLayoutPanel tblPasswords = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Margin = new Padding(0)
            };
            tblPasswords.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblPasswords.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblPasswords.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tblPasswords.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label lblPasswordIntro = new Label
            {
                Text = "Lista de posibles contraseñas para archivos comprimidos protegidos (.zip, .rar, .7z):\nEl motor probará automáticamente cada clave (una por línea). Pulsa Enter para añadir una nueva línea o Ctrl+Enter para guardar.",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                Margin = new Padding(0, 0, 0, 8)
            };

            txtPasswords = new TextBox
            {
                Multiline = true,
                AcceptsReturn = true,
                AcceptsTab = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 10F, FontStyle.Regular),
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };
            txtPasswords.TextChanged += (s, e) => UpdatePasswordCount();
            txtPasswords.KeyDown += (s, e) =>
            {
                if (e.Control && e.KeyCode == Keys.Enter)
                {
                    BtnSave_Click(s, e);
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };

            FlowLayoutPanel pnlPasswordActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0)
            };

            btnClearPasswords = new Button
            {
                Text = "🗑 Limpiar Lista",
                Size = new Size(130, 32),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5F)
            };
            btnClearPasswords.FlatAppearance.BorderSize = 0;
            btnClearPasswords.Click += (s, e) =>
            {
                if (txtPasswords.Text.Length > 0 && MessageBox.Show(this, "¿Deseas vaciar la lista de contraseñas?", "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    txtPasswords.Clear();
                }
            };

            btnPastePasswords = new Button
            {
                Text = "📋 Pegar del Portapapeles",
                Size = new Size(180, 32),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 16, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8.5F)
            };
            btnPastePasswords.FlatAppearance.BorderSize = 0;
            btnPastePasswords.Click += (s, e) =>
            {
                if (Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(txtPasswords.Text) && !txtPasswords.Text.EndsWith(Environment.NewLine))
                    {
                        txtPasswords.AppendText(Environment.NewLine);
                    }
                    txtPasswords.AppendText(clip);
                }
            };

            lblPasswordCount = new Label
            {
                Text = "0 contraseñas configuradas",
                AutoSize = true,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.5F, FontStyle.Italic),
                Margin = new Padding(0, 6, 0, 0)
            };

            pnlPasswordActions.Controls.Add(btnClearPasswords);
            pnlPasswordActions.Controls.Add(btnPastePasswords);
            pnlPasswordActions.Controls.Add(lblPasswordCount);

            tblPasswords.Controls.Add(lblPasswordIntro, 0, 0);
            tblPasswords.Controls.Add(txtPasswords, 0, 1);
            tblPasswords.Controls.Add(pnlPasswordActions, 0, 2);

            tabPasswords.Controls.Add(tblPasswords);

            // ==========================================
            // PESTAÑA 3: PREFERENCIAS GENERALES
            // ==========================================
            tblPreferences = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 1,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0)
            };
            tblPreferences.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblPreferences.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            grpOptions = new GroupBox
            {
                Text = "Comportamiento y Parámetros",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(16, 14, 16, 16),
                Margin = new Padding(0),
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };

            tblOptions = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                RowCount = 5,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            tblOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 70F));
            tblOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30F));
            tblOptions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblOptions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblOptions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblOptions.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblOptions.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            Label lblDefaultBuffer = new Label
            {
                Text = "Margen de seguridad por defecto (Buffer en MB):",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                Margin = new Padding(0, 0, 0, 12)
            };

            numDefaultBuffer = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 10000,
                Value = 50,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.5F),
                Margin = new Padding(0, 0, 0, 12)
            };

            swRememberFolders = new FluentToggleSwitch
            {
                Label = "Recordar últimas carpetas de origen y destino al iniciar",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 10)
            };

            swAutoScroll = new FluentToggleSwitch
            {
                Label = "Desplazamiento automático hacia el mensaje más reciente",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 10)
            };

            swPlaySound = new FluentToggleSwitch
            {
                Label = "Reproducir sonido del sistema al finalizar lote",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 10)
            };

            swConfirmCancel = new FluentToggleSwitch
            {
                Label = "Confirmar antes de cancelar un proceso activo",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 6)
            };

            tblOptions.Controls.Add(lblDefaultBuffer, 0, 0);
            tblOptions.Controls.Add(numDefaultBuffer, 1, 0);
            tblOptions.Controls.Add(swRememberFolders, 0, 1);
            tblOptions.SetColumnSpan(swRememberFolders, 2);
            tblOptions.Controls.Add(swAutoScroll, 0, 2);
            tblOptions.SetColumnSpan(swAutoScroll, 2);
            tblOptions.Controls.Add(swPlaySound, 0, 3);
            tblOptions.SetColumnSpan(swPlaySound, 2);
            tblOptions.Controls.Add(swConfirmCancel, 0, 4);
            tblOptions.SetColumnSpan(swConfirmCancel, 2);

            grpOptions.Controls.Add(tblOptions);
            tblPreferences.Controls.Add(grpOptions, 0, 0);
            tabPreferences.Controls.Add(tblPreferences);

            Controls.Add(tabControlMain);
            Controls.Add(pnlBottomBar);
        }

        private void UpdatePasswordCount()
        {
            var lines = txtPasswords.Text
                .Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrEmpty(p))
                .Distinct()
                .ToList();

            lblPasswordCount.Text = $"{lines.Count} contraseña(s) configurada(s)";
        }

        private void LoadCurrentSettings()
        {
            var settings = SettingsManager.Current;

            switch (settings.Theme)
            {
                case AppTheme.Dark:
                    rbThemeDark.Checked = true;
                    break;
                case AppTheme.Light:
                    rbThemeLight.Checked = true;
                    break;
                case AppTheme.System:
                default:
                    rbThemeSystem.Checked = true;
                    break;
            }

            int matchIdx = -1;
            for (int i = 0; i < cmbLogLevel.Items.Count; i++)
            {
                if (cmbLogLevel.Items[i] is LogLevelItem item && item.Level == settings.LogLevel)
                {
                    matchIdx = i;
                    break;
                }
            }
            cmbLogLevel.SelectedIndex = matchIdx >= 0 ? matchIdx : 0;

            numDefaultBuffer.Value = Math.Clamp(settings.DefaultBufferMB, (int)numDefaultBuffer.Minimum, (int)numDefaultBuffer.Maximum);
            swRememberFolders.Checked = settings.RememberLastFolders;
            swAutoScroll.Checked = settings.AutoScrollLogs;
            swPlaySound.Checked = settings.PlayCompletionSound;
            swConfirmCancel.Checked = settings.ConfirmCancellation;

            if (settings.Passwords != null && settings.Passwords.Count > 0)
            {
                txtPasswords.Text = string.Join(Environment.NewLine, settings.Passwords);
            }
            else
            {
                txtPasswords.Text = string.Empty;
            }
            UpdatePasswordCount();
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            var settings = SettingsManager.Current;

            if (rbThemeDark.Checked) settings.Theme = AppTheme.Dark;
            else if (rbThemeLight.Checked) settings.Theme = AppTheme.Light;
            else settings.Theme = AppTheme.System;

            if (cmbLogLevel.SelectedItem is LogLevelItem selectedLogLevel)
            {
                settings.LogLevel = selectedLogLevel.Level;
            }
            else
            {
                settings.LogLevel = AppLogLevel.Verbose;
            }

            settings.DefaultBufferMB = (int)numDefaultBuffer.Value;
            settings.RememberLastFolders = swRememberFolders.Checked;
            settings.AutoScrollLogs = swAutoScroll.Checked;
            settings.PlayCompletionSound = swPlaySound.Checked;
            settings.ConfirmCancellation = swConfirmCancel.Checked;

            var passList = txtPasswords.Text
                .Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Trim())
                .Where(p => !string.IsNullOrEmpty(p))
                .Distinct()
                .ToList();

            settings.Passwords = passList;

            SettingsManager.SaveSettings(settings);
            SettingsChanged?.Invoke();
            Close();
        }

        private void BtnReset_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "¿Deseas restablecer todos los valores por defecto?", "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                var def = new AppSettings();
                rbThemeDark.Checked = def.Theme == AppTheme.Dark;
                rbThemeLight.Checked = def.Theme == AppTheme.Light;
                rbThemeSystem.Checked = def.Theme == AppTheme.System;

                int defIdx = -1;
                for (int i = 0; i < cmbLogLevel.Items.Count; i++)
                {
                    if (cmbLogLevel.Items[i] is LogLevelItem item && item.Level == def.LogLevel)
                    {
                        defIdx = i;
                        break;
                    }
                }
                cmbLogLevel.SelectedIndex = defIdx >= 0 ? defIdx : 0;

                numDefaultBuffer.Value = def.DefaultBufferMB;
                swRememberFolders.Checked = def.RememberLastFolders;
                swAutoScroll.Checked = def.AutoScrollLogs;
                swPlaySound.Checked = def.PlayCompletionSound;
                swConfirmCancel.Checked = def.ConfirmCancellation;
                txtPasswords.Text = string.Empty;
                UpdatePasswordCount();
            }
        }

        private void ApplyThemeToForm()
        {
            var colors = ThemeManager.GetColors(SettingsManager.Current.Theme);
            var isDark = SettingsManager.GetEffectiveTheme(SettingsManager.Current.Theme) == AppTheme.Dark;

            ThemeManager.ApplyImmersiveDarkMode(Handle, isDark);

            BackColor = colors.FormBackground;
            ForeColor = colors.TextPrimary;

            pnlBottomBar.BackColor = colors.PanelBackground;
            tabAppearance.BackColor = colors.FormBackground;
            tabPasswords.BackColor = colors.FormBackground;
            tabPreferences.BackColor = colors.FormBackground;

            ApplyThemeRecursive(this, colors);

            // Ajustes específicos
            btnSave.BackColor = colors.AccentPrimary;
            btnSave.ForeColor = Color.White;

            btnCancel.BackColor = colors.ButtonDefaultBack;
            btnCancel.ForeColor = colors.ButtonDefaultFore;

            btnReset.BackColor = colors.ButtonDefaultBack;
            btnReset.ForeColor = colors.ButtonDefaultFore;

            btnClearPasswords.BackColor = colors.ButtonDefaultBack;
            btnClearPasswords.ForeColor = colors.ButtonDefaultFore;

            btnPastePasswords.BackColor = colors.ButtonDefaultBack;
            btnPastePasswords.ForeColor = colors.ButtonDefaultFore;

            swRememberFolders.OnColor = colors.AccentPrimary;
            swRememberFolders.OffColor = colors.ControlBorder;
            swRememberFolders.ForeColor = colors.TextPrimary;

            swAutoScroll.OnColor = colors.AccentPrimary;
            swAutoScroll.OffColor = colors.ControlBorder;
            swAutoScroll.ForeColor = colors.TextPrimary;

            swPlaySound.OnColor = colors.AccentPrimary;
            swPlaySound.OffColor = colors.ControlBorder;
            swPlaySound.ForeColor = colors.TextPrimary;

            swConfirmCancel.OnColor = colors.AccentPrimary;
            swConfirmCancel.OffColor = colors.ControlBorder;
            swConfirmCancel.ForeColor = colors.TextPrimary;

            Invalidate(true);
        }

        private void ApplyThemeRecursive(Control parent, ThemeColors colors)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is GroupBox grp)
                {
                    grp.ForeColor = colors.TextPrimary;
                    grp.BackColor = colors.FormBackground;
                }
                else if (c is RadioButton rb)
                {
                    rb.ForeColor = colors.TextPrimary;
                }
                else if (c is Label lbl && lbl != lblPasswordCount)
                {
                    lbl.ForeColor = colors.TextPrimary;
                }
                else if (c is TextBox txt)
                {
                    txt.BackColor = colors.ControlBackground;
                    txt.ForeColor = colors.TextPrimary;
                }
                else if (c is ComboBox cmb)
                {
                    cmb.BackColor = colors.ControlBackground;
                    cmb.ForeColor = colors.TextPrimary;
                }
                else if (c is NumericUpDown num)
                {
                    num.BackColor = colors.ControlBackground;
                    num.ForeColor = colors.TextPrimary;
                }

                if (c.HasChildren && !(c is FluentToggleSwitch))
                {
                    ApplyThemeRecursive(c, colors);
                }
            }
        }

        private sealed class LogLevelItem
        {
            public AppLogLevel Level { get; }
            public string DisplayText { get; }

            public LogLevelItem(AppLogLevel level, string displayText)
            {
                Level = level;
                DisplayText = displayText;
            }

            public override string ToString() => DisplayText;
        }
    }
}
