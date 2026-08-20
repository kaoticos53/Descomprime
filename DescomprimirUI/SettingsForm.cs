using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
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
        private CheckBox chkRememberFolders;
        private CheckBox chkAutoScroll;
        private CheckBox chkPlaySound;
        private CheckBox chkConfirmCancel;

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

        private void InitializeComponent()
        {
            Text = "Configuración y Preferencias";
            ClientSize = new Size(640, 530);
            MinimumSize = new Size(540, 480);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font;

            // --- PANEL INFERIOR FIJO PARA BOTONES (SIEMPRE VISIBLE Y SIN CORTES) ---
            pnlBottomBar = new Panel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(15, 12, 15, 15)
            };

            TableLayoutPanel pnlButtons = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                AutoSize = true,
                Margin = new Padding(0)
            };
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));          // Restablecer
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));      // Separador flexible
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));          // Guardar
            pnlButtons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));          // Cancelar

            btnReset = new Button
            {
                Text = "Restablecer",
                Size = new Size(110, 34),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0),
                Cursor = Cursors.Hand
            };
            btnReset.Click += BtnReset_Click;

            btnSave = new Button
            {
                Text = "Guardar",
                DialogResult = DialogResult.OK,
                Size = new Size(110, 34),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold)
            };
            btnSave.Click += BtnSave_Click;

            btnCancel = new Button
            {
                Text = "Cancelar",
                DialogResult = DialogResult.Cancel,
                Size = new Size(100, 34),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            btnCancel.Click += (s, e) => Close();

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
                Padding = new Padding(15),
                AutoScroll = true
            };

            tabPasswords = new TabPage("  🔑 Contraseñas  ")
            {
                Padding = new Padding(15),
                AutoScroll = true
            };

            tabPreferences = new TabPage("  ⚙ Opciones Generales  ")
            {
                Padding = new Padding(15),
                AutoScroll = true
            };

            // ==========================================
            // PESTAÑA 1: APARIENCIA Y LOGS
            // ==========================================
            tblAppearance = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0)
            };
            tblAppearance.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblAppearance.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblAppearance.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Grupo Tema
            grpTheme = new GroupBox
            {
                Text = "Tema de la Aplicación",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(15, 14, 15, 16),
                Margin = new Padding(0, 0, 0, 15)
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

            rbThemeDark = new RadioButton { Text = "Oscuro (Dark)", AutoSize = true, Margin = new Padding(0, 5, 25, 5), Cursor = Cursors.Hand };
            rbThemeLight = new RadioButton { Text = "Claro (Light)", AutoSize = true, Margin = new Padding(0, 5, 25, 5), Cursor = Cursors.Hand };
            rbThemeSystem = new RadioButton { Text = "Automático (Sistema Windows)", AutoSize = true, Margin = new Padding(0, 5, 10, 5), Cursor = Cursors.Hand };

            pnlTheme.Controls.AddRange(new Control[] { rbThemeDark, rbThemeLight, rbThemeSystem });
            grpTheme.Controls.Add(pnlTheme);
            tblAppearance.Controls.Add(grpTheme, 0, 0);

            // Grupo Logs
            grpLogs = new GroupBox
            {
                Text = "Nivel de Detalle del Registro (Logs)",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(15, 14, 15, 16),
                Margin = new Padding(0)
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
                Margin = new Padding(0, 0, 0, 8)
            };

            cmbLogLevel = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Height = 28,
                Margin = new Padding(0, 0, 0, 4)
            };
            cmbLogLevel.Items.Add("Completo / Detallado (todos los eventos y pasos)");
            cmbLogLevel.Items.Add("Resumen por fichero (tamaño, resultado y tiempo)");
            cmbLogLevel.Items.Add("Advertencias y Errores únicamente");
            cmbLogLevel.Items.Add("Solo Errores críticos");

            tblLogs.Controls.Add(lblLogHelp, 0, 0);
            tblLogs.Controls.Add(cmbLogLevel, 0, 1);
            grpLogs.Controls.Add(tblLogs);
            tblAppearance.Controls.Add(grpLogs, 0, 1);

            tabAppearance.Controls.Add(tblAppearance);

            // ==========================================
            // PESTAÑA 2: CONTRASEÑAS (ENCRIPTADOS)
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
                Text = "Lista de posibles contraseñas para archivos comprimidos protegidos (.zip, .rar, .7z):\nEl motor probará automáticamente cada clave de la lista (una contraseña por línea).",
                AutoSize = true,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };

            txtPasswords = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 10F, FontStyle.Regular),
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };
            txtPasswords.TextChanged += (s, e) => UpdatePasswordCount();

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
                Size = new Size(130, 30),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand
            };
            btnClearPasswords.Click += (s, e) =>
            {
                if (txtPasswords.Text.Length > 0 && MessageBox.Show(this, "¿Deseas vaciar la lista de contraseñas?", "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    txtPasswords.Clear();
                }
            };

            btnPastePasswords = new Button
            {
                Text = "📋 Pegar Portapapeles",
                Size = new Size(150, 30),
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 15, 0),
                Cursor = Cursors.Hand
            };
            btnPastePasswords.Click += (s, e) =>
            {
                if (Clipboard.ContainsText())
                {
                    string clip = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(txtPasswords.Text) && !txtPasswords.Text.EndsWith(Environment.NewLine))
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
                Margin = new Padding(0, 7, 0, 0)
            };

            pnlPasswordActions.Controls.AddRange(new Control[] { btnClearPasswords, btnPastePasswords, lblPasswordCount });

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
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 1,
                Margin = new Padding(0)
            };
            tblPreferences.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblPreferences.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            grpOptions = new GroupBox
            {
                Text = "Comportamiento y Preferencias",
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(15, 14, 15, 16),
                Margin = new Padding(0)
            };

            tblOptions = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 2,
                RowCount = 5,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            tblOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 72F));
            tblOptions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 28F));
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
                Margin = new Padding(0, 0, 0, 10)
            };

            numDefaultBuffer = new NumericUpDown
            {
                Minimum = 0,
                Maximum = 10000,
                Value = 50,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 10)
            };

            chkRememberFolders = new CheckBox
            {
                Text = "Recordar últimas carpetas de origen y destino al iniciar",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 8),
                Cursor = Cursors.Hand
            };

            chkAutoScroll = new CheckBox
            {
                Text = "Desplazamiento automático hacia el mensaje más reciente",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 8),
                Cursor = Cursors.Hand
            };

            chkPlaySound = new CheckBox
            {
                Text = "Reproducir sonido del sistema al finalizar lote",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 8),
                Cursor = Cursors.Hand
            };

            chkConfirmCancel = new CheckBox
            {
                Text = "Confirmar antes de cancelar un proceso activo",
                Dock = DockStyle.Fill,
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 4),
                Cursor = Cursors.Hand
            };

            tblOptions.Controls.Add(lblDefaultBuffer, 0, 0);
            tblOptions.Controls.Add(numDefaultBuffer, 1, 0);
            tblOptions.Controls.Add(chkRememberFolders, 0, 1);
            tblOptions.SetColumnSpan(chkRememberFolders, 2);
            tblOptions.Controls.Add(chkAutoScroll, 0, 2);
            tblOptions.SetColumnSpan(chkAutoScroll, 2);
            tblOptions.Controls.Add(chkPlaySound, 0, 3);
            tblOptions.SetColumnSpan(chkPlaySound, 2);
            tblOptions.Controls.Add(chkConfirmCancel, 0, 4);
            tblOptions.SetColumnSpan(chkConfirmCancel, 2);

            grpOptions.Controls.Add(tblOptions);
            tblPreferences.Controls.Add(grpOptions, 0, 0);
            tabPreferences.Controls.Add(tblPreferences);

            tabControlMain.TabPages.Add(tabAppearance);
            tabControlMain.TabPages.Add(tabPasswords);
            tabControlMain.TabPages.Add(tabPreferences);

            Controls.Add(tabControlMain);
            Controls.Add(pnlBottomBar);

            AcceptButton = btnSave;
            CancelButton = btnCancel;

            Resize += (s, e) => AdjustLayoutOnResize();
            tabControlMain.Resize += (s, e) => AdjustLayoutOnResize();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            AdjustLayoutOnResize();
        }

        private void AdjustLayoutOnResize()
        {
            if (tabAppearance == null || tabPreferences == null || tabControlMain == null) return;

            int paddingHorizontal = 36;
            int availWidth = tabControlMain.ClientSize.Width - paddingHorizontal;
            if (availWidth < 220) availWidth = 220;

            if (tblAppearance != null)
            {
                tblAppearance.Width = availWidth;
                tblAppearance.MaximumSize = new Size(availWidth, 0);
            }

            if (tblPreferences != null)
            {
                tblPreferences.Width = availWidth;
                tblPreferences.MaximumSize = new Size(availWidth, 0);
            }

            if (grpTheme != null && pnlTheme != null)
            {
                grpTheme.Width = availWidth;
                pnlTheme.Width = Math.Max(180, grpTheme.ClientSize.Width - 30);
                grpTheme.Height = pnlTheme.PreferredSize.Height + 38;
            }

            if (grpLogs != null && tblLogs != null)
            {
                grpLogs.Width = availWidth;
                tblLogs.Width = Math.Max(180, grpLogs.ClientSize.Width - 30);
                grpLogs.Height = tblLogs.PreferredSize.Height + 38;
            }

            if (grpOptions != null && tblOptions != null)
            {
                grpOptions.Width = availWidth;
                tblOptions.Width = Math.Max(180, grpOptions.ClientSize.Width - 30);
                grpOptions.Height = tblOptions.PreferredSize.Height + 38;
            }
        }

        private void UpdatePasswordCount()
        {
            if (txtPasswords == null || lblPasswordCount == null) return;
            var count = txtPasswords.Lines
                .Select(l => l.Trim())
                .Count(l => !string.IsNullOrEmpty(l));
            lblPasswordCount.Text = $"{count} contraseña(s) configurada(s)";
        }

        private void LoadCurrentSettings()
        {
            var current = SettingsManager.Current;

            switch (current.Theme)
            {
                case AppTheme.Dark:
                    rbThemeDark.Checked = true;
                    break;
                case AppTheme.Light:
                    rbThemeLight.Checked = true;
                    break;
                default:
                    rbThemeSystem.Checked = true;
                    break;
            }

            cmbLogLevel.SelectedIndex = Math.Clamp((int)current.LogLevel, 0, cmbLogLevel.Items.Count - 1);
            numDefaultBuffer.Value = Math.Clamp(current.DefaultBufferMB, (int)numDefaultBuffer.Minimum, (int)numDefaultBuffer.Maximum);
            chkRememberFolders.Checked = current.RememberLastFolders;
            chkAutoScroll.Checked = current.AutoScrollLogs;
            chkPlaySound.Checked = current.PlayCompletionSound;
            chkConfirmCancel.Checked = current.ConfirmCancellation;

            if (current.Passwords != null && current.Passwords.Count > 0)
            {
                txtPasswords.Text = string.Join(Environment.NewLine, current.Passwords);
            }
            else
            {
                txtPasswords.Text = string.Empty;
            }
            UpdatePasswordCount();
        }

        private void BtnSave_Click(object sender, EventArgs e)
        {
            var current = SettingsManager.Current;

            if (rbThemeDark.Checked) current.Theme = AppTheme.Dark;
            else if (rbThemeLight.Checked) current.Theme = AppTheme.Light;
            else current.Theme = AppTheme.System;

            current.LogLevel = (AppLogLevel)cmbLogLevel.SelectedIndex;
            current.DefaultBufferMB = (int)numDefaultBuffer.Value;
            current.RememberLastFolders = chkRememberFolders.Checked;
            current.AutoScrollLogs = chkAutoScroll.Checked;
            current.PlayCompletionSound = chkPlaySound.Checked;
            current.ConfirmCancellation = chkConfirmCancel.Checked;

            var rawLines = txtPasswords.Lines ?? Array.Empty<string>();
            current.Passwords = rawLines
                .Select(l => l.Trim())
                .Where(l => !string.IsNullOrEmpty(l))
                .Distinct()
                .ToList();

            SettingsManager.SaveSettings(current);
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

                cmbLogLevel.SelectedIndex = (int)def.LogLevel;
                numDefaultBuffer.Value = def.DefaultBufferMB;
                chkRememberFolders.Checked = def.RememberLastFolders;
                chkAutoScroll.Checked = def.AutoScrollLogs;
                chkPlaySound.Checked = def.PlayCompletionSound;
                chkConfirmCancel.Checked = def.ConfirmCancellation;
                txtPasswords.Text = string.Empty;
                UpdatePasswordCount();
            }
        }

        private void ApplyThemeToForm()
        {
            var colors = ThemeManager.GetColors(SettingsManager.Current.Theme);

            BackColor = colors.FormBackground;
            ForeColor = colors.TextPrimary;

            pnlBottomBar.BackColor = colors.PanelBackground;
            tabAppearance.BackColor = colors.FormBackground;
            tabPasswords.BackColor = colors.FormBackground;
            tabPreferences.BackColor = colors.FormBackground;

            ApplyThemeRecursive(this, colors);

            // Ajuste específico de botones
            btnSave.BackColor = colors.AccentPrimary;
            btnSave.ForeColor = Color.White;
            btnSave.FlatAppearance.BorderSize = 0;

            btnCancel.BackColor = colors.ButtonDefaultBack;
            btnCancel.ForeColor = colors.ButtonDefaultFore;
            btnCancel.FlatAppearance.BorderColor = colors.ControlBorder;

            btnReset.BackColor = colors.ButtonDefaultBack;
            btnReset.ForeColor = colors.ButtonDefaultFore;
            btnReset.FlatAppearance.BorderColor = colors.ControlBorder;

            btnClearPasswords.BackColor = colors.ButtonDefaultBack;
            btnClearPasswords.ForeColor = colors.ButtonDefaultFore;
            btnClearPasswords.FlatAppearance.BorderColor = colors.ControlBorder;

            btnPastePasswords.BackColor = colors.ButtonDefaultBack;
            btnPastePasswords.ForeColor = colors.ButtonDefaultFore;
            btnPastePasswords.FlatAppearance.BorderColor = colors.ControlBorder;
        }

        private void ApplyThemeRecursive(Control parent, ThemeColors colors)
        {
            foreach (Control ctrl in parent.Controls)
            {
                if (ctrl == pnlBottomBar)
                {
                    ctrl.BackColor = colors.PanelBackground;
                }
                else if (ctrl is GroupBox grp)
                {
                    grp.ForeColor = colors.TextPrimary;
                    grp.BackColor = colors.PanelBackground;
                }
                else if (ctrl is Label lbl)
                {
                    lbl.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is RadioButton rb)
                {
                    rb.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is CheckBox chk)
                {
                    chk.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is ComboBox cmb)
                {
                    cmb.BackColor = colors.ControlBackground;
                    cmb.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is NumericUpDown num)
                {
                    num.BackColor = colors.ControlBackground;
                    num.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is TextBox txt)
                {
                    txt.BackColor = colors.ControlBackground;
                    txt.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is TabControl tab)
                {
                    tab.BackColor = colors.FormBackground;
                    tab.ForeColor = colors.TextPrimary;
                }
                else if (ctrl is TabPage page)
                {
                    page.BackColor = colors.FormBackground;
                    page.ForeColor = colors.TextPrimary;
                }

                if (ctrl.HasChildren && ctrl != pnlBottomBar)
                {
                    ApplyThemeRecursive(ctrl, colors);
                }
            }
        }
    }
}
