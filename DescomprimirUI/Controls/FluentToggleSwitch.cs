using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DescomprimirUI.Controls
{
    /// <summary>
    /// Control Toggle Switch moderno con estilo Fluent (Windows 11) para reemplazar CheckBoxes convencionales.
    /// </summary>
    public class FluentToggleSwitch : Control
    {
        private bool _checked = false;
        private Color _onColor = Color.FromArgb(0, 168, 150);
        private Color _offColor = Color.FromArgb(70, 70, 78);
        private Color _thumbColor = Color.White;
        private string _label = "";

        public event EventHandler CheckedChanged;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Checked
        {
            get => _checked;
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    CheckedChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color OnColor
        {
            get => _onColor;
            set { _onColor = value; Invalidate(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color OffColor
        {
            get => _offColor;
            set { _offColor = value; Invalidate(); }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public string Label
        {
            get => _label;
            set { _label = value; Invalidate(); }
        }

        public FluentToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.Selectable, true);

            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Size = new Size(300, 26);
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Checked = !Checked;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            int switchWidth = 38;
            int switchHeight = 20;
            int switchY = (Height - switchHeight) / 2;

            var switchRect = new Rectangle(0, switchY, switchWidth, switchHeight);
            int radius = switchHeight / 2;

            // Dibujar fondo de píldora
            using (var trackPath = ThemeManager.CreateRoundedRectanglePath(switchRect, radius))
            using (var trackBrush = new SolidBrush(_checked ? _onColor : _offColor))
            {
                e.Graphics.FillPath(trackBrush, trackPath);

                // Si tiene el foco del teclado, dibujar anillo sutil
                if (Focused)
                {
                    using (var focusPen = new Pen(Color.FromArgb(100, _onColor), 2f))
                    {
                        e.Graphics.DrawPath(focusPen, trackPath);
                    }
                }
            }

            // Dibujar perilla (Thumb)
            int thumbDiameter = switchHeight - 4;
            int thumbX = _checked ? switchWidth - thumbDiameter - 2 : 2;
            int thumbY = switchY + 2;

            var thumbRect = new Rectangle(thumbX, thumbY, thumbDiameter, thumbDiameter);
            using (var thumbBrush = new SolidBrush(_thumbColor))
            {
                e.Graphics.FillEllipse(thumbBrush, thumbRect);
            }

            // Dibujar etiqueta de texto
            if (!string.IsNullOrEmpty(_label))
            {
                int textX = switchWidth + 10;
                var textRect = new Rectangle(textX, 0, Width - textX, Height);
                TextRenderer.DrawText(
                    e.Graphics,
                    _label,
                    Font,
                    textRect,
                    ForeColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak
                );
            }
        }
    }
}
