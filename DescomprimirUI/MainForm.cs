using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DescomprimirUI
{
    // Barra de progreso plana con diseño moderno y soporte de colores
    public class FlatProgressBar : Panel
    {
        private int _value = 0;
        private int _max = 100;
        private Color _progressColor = Color.FromArgb(0, 168, 150); // Teal accent

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set { _value = Math.Min(value, _max); Invalidate(); }
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int Maximum
        {
            get => _max;
            set { _max = value; Invalidate(); }
        }

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Color ProgressColor
        {
            get => _progressColor;
            set { _progressColor = value; Invalidate(); }
        }

        public FlatProgressBar()
        {
            DoubleBuffered = true;
            BackColor = Color.FromArgb(45, 45, 48);
            Size = new Size(200, 15);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_max <= 0) return;
            float percent = (float)_value / _max;
            int width = (int)(Width * percent);
            if (width > 0)
            {
                using (var brush = new SolidBrush(_progressColor))
                {
                    e.Graphics.FillRectangle(brush, 0, 0, width, Height);
                }
            }
        }
    }

    public class MainForm : Form
    {
        private TextBox txtSource;
        private TextBox txtDest;
        private NumericUpDown numBuffer;
        private RichTextBox txtLog;
        private FlatProgressBar progressBarCurrent;
        private FlatProgressBar progressBarOverall;
        private Label lblProgress;
        private Button btnAction;
        private bool _isProcessing = false;

        private DecompressorEngine _engine;
        private CancellationTokenSource _cts;

        public MainForm()
        {
            InitializeComponent();
            _engine = new DecompressorEngine();
            
            // Vincular eventos del motor
            _engine.OnLog += LogToConsole;
            _engine.OnProgress += UpdateProgress;
            _engine.OnDetailedProgress += UpdateProgressDetailed;

            // Carpeta inicial por defecto
            txtSource.Text = AppDomain.CurrentDomain.BaseDirectory;
        }

        private void InitializeComponent()
        {
            // Ventana Principal
            Text = "Descompresor Inteligente - Multi-Formato & Volúmenes";
            Size = new Size(800, 650);
            MinimumSize = new Size(700, 550);
            BackColor = Color.FromArgb(24, 24, 24); // Dark theme principal
            ForeColor = Color.FromArgb(240, 240, 240);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            AutoScaleMode = AutoScaleMode.Font; // Escala automática basada en fuente para DPI altos

            // TABLA DE CONFIGURACIÓN (SUPERIOR) - Receptiva y Auto-ajustable en DPI
            TableLayoutPanel tblConfig = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 4,
                Padding = new Padding(15),
                BackColor = Color.FromArgb(30, 30, 30)
            };

            // Estilos de columnas:
            // Col 0: Toma todo el espacio disponible (para TextBox)
            // Col 1: Ajusta automáticamente al tamaño del botón "Examinar..."
            // Col 2: Ajusta automáticamente al tamaño del campo "Buffer"
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tblConfig.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            // Estilos de filas: Todas AutoSize para crecer según el escalado de fuente del sistema
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblConfig.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // --- FILA 1: Origen ---
            Label lblSource = new Label 
            { 
                Text = "Directorio Origen (búsqueda recursiva):", 
                Dock = DockStyle.Fill, 
                AutoSize = true,
                ForeColor = Color.FromArgb(180, 180, 180),
                Margin = new Padding(0, 0, 0, 5)
            };
            
            txtSource = new TextBox 
            { 
                Dock = DockStyle.Fill, 
                BackColor = Color.FromArgb(45, 45, 48), 
                ForeColor = Color.White, 
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 10, 10)
            };
            
            Button btnBrowseSource = CreateFlatButton("Examinar...", Point.Empty, 110, 25, Color.FromArgb(63, 63, 70));
            btnBrowseSource.Dock = DockStyle.Fill;
            btnBrowseSource.Margin = new Padding(0, 0, 0, 10);
            btnBrowseSource.Click += (s, e) => BrowseFolder(txtSource);

            // Agregar a la tabla
            tblConfig.Controls.Add(lblSource, 0, 0);
            tblConfig.SetColumnSpan(lblSource, 3);
            tblConfig.Controls.Add(txtSource, 0, 1);
            tblConfig.Controls.Add(btnBrowseSource, 1, 1);
            tblConfig.SetColumnSpan(btnBrowseSource, 2); // Ocupa hasta la columna del buffer para alinearse

            // --- FILA 2: Destino y Buffer ---
            Label lblDest = new Label 
            { 
                Text = "Directorio Destino (extracción):", 
                Dock = DockStyle.Fill, 
                AutoSize = true,
                ForeColor = Color.FromArgb(180, 180, 180),
                Margin = new Padding(0, 5, 0, 5)
            };

            Label lblBuffer = new Label 
            { 
                Text = "Buffer (MB):", 
                Dock = DockStyle.Fill, 
                AutoSize = true,
                ForeColor = Color.FromArgb(180, 180, 180),
                Margin = new Padding(10, 5, 0, 5)
            };

            txtDest = new TextBox 
            { 
                Dock = DockStyle.Fill, 
                BackColor = Color.FromArgb(45, 45, 48), 
                ForeColor = Color.White, 
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 10, 0)
            };

            Button btnBrowseDest = CreateFlatButton("Examinar...", Point.Empty, 110, 25, Color.FromArgb(63, 63, 70));
            btnBrowseDest.Dock = DockStyle.Fill;
            btnBrowseDest.Margin = new Padding(0, 0, 10, 0);
            btnBrowseDest.Click += (s, e) => BrowseFolder(txtDest);

            numBuffer = new NumericUpDown 
            { 
                Dock = DockStyle.Fill,
                Minimum = 0, 
                Maximum = 10000, 
                Value = 50, 
                BackColor = Color.FromArgb(45, 45, 48), 
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(10, 0, 0, 0)
            };

            // Agregar a la tabla
            tblConfig.Controls.Add(lblDest, 0, 2);
            tblConfig.Controls.Add(lblBuffer, 2, 2);
            tblConfig.Controls.Add(txtDest, 0, 3);
            tblConfig.Controls.Add(btnBrowseDest, 1, 3);
            tblConfig.Controls.Add(numBuffer, 2, 3);

            // PANEL INFERIOR (CONTROLES Y PROGRESO) - Auto-ajustable
            TableLayoutPanel tblBottom = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(15),
                BackColor = Color.FromArgb(30, 30, 30)
            };
            tblBottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tblBottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            tblBottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            tblBottom.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Progreso
            lblProgress = new Label 
            { 
                Text = "Listo para iniciar", 
                Dock = DockStyle.Fill, 
                AutoSize = true,
                ForeColor = Color.FromArgb(180, 180, 180),
                Margin = new Padding(0, 0, 0, 5)
            };

            // Contenedor para la doble barra de progreso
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

            Label lblCurrentBar = new Label 
            { 
                Text = "Actual:", 
                AutoSize = true, 
                ForeColor = Color.FromArgb(150, 150, 150), 
                Dock = DockStyle.Fill, 
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 5, 5)
            };
            progressBarCurrent = new FlatProgressBar 
            { 
                Dock = DockStyle.Fill, 
                Height = 10, 
                ProgressColor = Color.FromArgb(0, 188, 212), // Cyan/Blue
                Margin = new Padding(0, 0, 0, 5)
            };

            Label lblOverallBar = new Label 
            { 
                Text = "Total:", 
                AutoSize = true, 
                ForeColor = Color.FromArgb(150, 150, 150), 
                Dock = DockStyle.Fill, 
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 5, 0)
            };
            progressBarOverall = new FlatProgressBar 
            { 
                Dock = DockStyle.Fill, 
                Height = 10, 
                ProgressColor = Color.FromArgb(0, 168, 150), // Teal/Green
                Margin = new Padding(0)
            };

            tblProgressStack.Controls.Add(lblCurrentBar, 0, 0);
            tblProgressStack.Controls.Add(progressBarCurrent, 1, 0);
            tblProgressStack.Controls.Add(lblOverallBar, 0, 1);
            tblProgressStack.Controls.Add(progressBarOverall, 1, 1);

            btnAction = CreateFlatButton("Iniciar Descompresión", Point.Empty, 180, 40, Color.FromArgb(0, 168, 150));
            btnAction.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnAction.Click += BtnAction_Click;
            btnAction.Margin = new Padding(0);

            // Agregar al panel inferior
            tblBottom.Controls.Add(lblProgress, 0, 0);
            tblBottom.SetColumnSpan(lblProgress, 2); // Ocupa todo el ancho
            tblBottom.Controls.Add(tblProgressStack, 0, 1);
            tblBottom.Controls.Add(btnAction, 1, 1);

            // PANEL CENTRAL (LOGS)
            Panel pnlCenter = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(15)
            };

            txtLog = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(18, 18, 18),
                ForeColor = Color.FromArgb(220, 220, 220),
                Font = new Font("Consolas", 9.5F, FontStyle.Regular),
                BorderStyle = BorderStyle.None,
                ReadOnly = true
            };

            pnlCenter.Controls.Add(txtLog);

            // Agregar a la ventana (orden de acoplamiento es importante)
            Controls.AddRange(new Control[] { pnlCenter, tblConfig, tblBottom });
        }

        private Button CreateFlatButton(string text, Point location, int width, int height, Color backColor)
        {
            Button btn = new Button
            {
                Text = text,
                Location = location,
                Size = new Size(width, height),
                FlatStyle = FlatStyle.Flat,
                BackColor = backColor,
                ForeColor = Color.White,
                Cursor = Cursors.Hand,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(15, 5, 15, 5) // Espaciado interno premium que escala automáticamente
            };
            btn.FlatAppearance.BorderSize = 0;
            
            // Efecto Hover
            btn.MouseEnter += (s, e) => btn.BackColor = LightenColor(btn.BackColor, 0.15f);
            btn.MouseLeave += (s, e) => {
                if (btn == btnAction)
                {
                    btn.BackColor = _isProcessing ? Color.FromArgb(244, 67, 54) : Color.FromArgb(0, 168, 150);
                }
                else
                {
                    btn.BackColor = backColor;
                }
            };

            return btn;
        }

        private static Color LightenColor(Color color, float fraction)
        {
            int r = Math.Min(255, (int)(color.R + (255 - color.R) * fraction));
            int g = Math.Min(255, (int)(color.G + (255 - color.G) * fraction));
            int b = Math.Min(255, (int)(color.B + (255 - color.B) * fraction));
            return Color.FromArgb(color.A, r, g, b);
        }

        private void BrowseFolder(TextBox textBox)
        {
            using (var dialog = new FolderBrowserDialog())
            {
                if (Directory.Exists(textBox.Text))
                {
                    dialog.InitialDirectory = textBox.Text;
                }
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    textBox.Text = dialog.SelectedPath;
                }
            }
        }

        private void LogToConsole(string message, DecompressorEngine.LogLevel level)
        {
            if (txtLog.InvokeRequired)
            {
                txtLog.Invoke(new Action(() => LogToConsole(message, level)));
                return;
            }

            Color color = Color.White;
            switch (level)
            {
                case DecompressorEngine.LogLevel.Info:
                    color = Color.FromArgb(220, 220, 220);
                    break;
                case DecompressorEngine.LogLevel.Warning:
                    color = Color.FromArgb(255, 193, 7); // Amarillo / Naranja
                    break;
                case DecompressorEngine.LogLevel.Error:
                    color = Color.FromArgb(244, 67, 54); // Rojo
                    break;
                case DecompressorEngine.LogLevel.Success:
                    color = Color.FromArgb(0, 230, 118); // Verde brillante
                    break;
                case DecompressorEngine.LogLevel.Header:
                    color = Color.FromArgb(0, 188, 212); // Cyan / Celeste
                    break;
            }

            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.SelectionLength = 0;
            txtLog.SelectionColor = color;
            txtLog.AppendText(message + Environment.NewLine);
            txtLog.SelectionColor = txtLog.ForeColor;
            txtLog.ScrollToCaret();
        }

        private void UpdateProgress(int processed, int total)
        {
            if (InvokeRequired)
            {
                Invoke(new Action(() => UpdateProgress(processed, total)));
                return;
            }

            // Fallback para OnProgress tradicional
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
                if (_cts != null && !_cts.IsCancellationRequested)
                {
                    LogToConsole("\nCancelando proceso a petición del usuario...", DecompressorEngine.LogLevel.Warning);
                    _cts.Cancel();
                    btnAction.Enabled = false; // Desactivar temporalmente para evitar clics múltiples
                    btnAction.Text = "Cancelando...";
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

            // Cambiar estados de UI a "Procesando"
            _isProcessing = true;
            btnAction.Text = "Cancelar";
            btnAction.BackColor = Color.FromArgb(244, 67, 54); // Rojo

            txtSource.ReadOnly = true;
            txtDest.ReadOnly = true;
            numBuffer.Enabled = false;
            txtLog.Clear();
            progressBarCurrent.Value = 0;
            progressBarOverall.Value = 0;

            _cts = new CancellationTokenSource();

            try
            {
                // Ejecutar motor asíncronamente para mantener fluida la interfaz
                await Task.Run(async () => {
                    await _engine.RunDecompressionAsync(source, dest, buffer, _cts.Token);
                });
            }
            catch (OperationCanceledException)
            {
                LogToConsole("\n[CANCELADO] El usuario canceló la operación de descompresión.", DecompressorEngine.LogLevel.Warning);
            }
            catch (Exception ex)
            {
                LogToConsole($"\n[ERROR INESPERADO] {ex.Message}", DecompressorEngine.LogLevel.Error);
            }
            finally
            {
                // Restaurar estados de UI a "Inactivo"
                _isProcessing = false;
                btnAction.Text = "Iniciar Descompresión";
                btnAction.BackColor = Color.FromArgb(0, 168, 150); // Teal
                btnAction.Enabled = true;

                txtSource.ReadOnly = false;
                txtDest.ReadOnly = false;
                numBuffer.Enabled = true;

                if (_cts != null)
                {
                    _cts.Dispose();
                    _cts = null;
                }
            }
        }
    }
}
