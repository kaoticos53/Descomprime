using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DescomprimirUI.Controls
{
    /// <summary>
    /// Contenedor de tarjeta Fluent con bordes redondeados antialiased, doble búfer y renderizado adaptativo.
    /// </summary>
    public class FluentCardPanel : Panel
    {
        private int _borderRadius = 8;
        private Color _borderColor = Color.FromArgb(58, 58, 64);
        private Color _cardBackColor = Color.FromArgb(40, 40, 44);

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int BorderRadius
        {
            get => _borderRadius;
            set
            {
                _borderRadius = Math.Max(0, value);
                Invalidate();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color BorderColor
        {
            get => _borderColor;
            set
            {
                _borderColor = value;
                Invalidate();
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public Color CardBackColor
        {
            get => _cardBackColor;
            set
            {
                _cardBackColor = value;
                Invalidate();
            }
        }

        public FluentCardPanel()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            DoubleBuffered = true;
            BackColor = Color.Transparent;
            Padding = new Padding(12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width <= 2 || Height <= 2) return;

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var bounds = new Rectangle(0, 0, Width - 1, Height - 1);

            using (var path = ThemeManager.CreateRoundedRectanglePath(bounds, _borderRadius))
            using (var brush = new SolidBrush(_cardBackColor))
            using (var pen = new Pen(_borderColor, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(pen, path);
            }
        }
    }
}
