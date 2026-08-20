using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace DescomprimirUI.Controls
{
    /// <summary>
    /// Barra de progreso moderna Fluent con esquinas redondeadas, antialiasing GDI+, doble búfer y colores configurables.
    /// </summary>
    public class FlatProgressBar : Panel
    {
        private int _value = 0;
        private int _max = 100;
        private int _borderRadius = 5;
        private Color _progressColor = Color.FromArgb(0, 168, 150); // Acento Teal por defecto
        private Color _borderColor = Color.FromArgb(60, 60, 68);

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set
            {
                int clamped = Math.Clamp(value, 0, _max);
                if (_value != clamped)
                {
                    _value = clamped;
                    Invalidate();
                }
            }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Maximum
        {
            get => _max;
            set
            {
                _max = Math.Max(1, value);
                Invalidate();
            }
        }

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
        public Color ProgressColor
        {
            get => _progressColor;
            set
            {
                _progressColor = value;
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

        public FlatProgressBar()
        {
            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);

            DoubleBuffered = true;
            BackColor = Color.FromArgb(40, 40, 44);
            Size = new Size(200, 14);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (_max <= 0 || Width <= 2 || Height <= 2) return;

            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

            var bgRect = new Rectangle(0, 0, Width - 1, Height - 1);

            // Dibujar fondo redondeado
            using (var bgPath = ThemeManager.CreateRoundedRectanglePath(bgRect, _borderRadius))
            using (var bgBrush = new SolidBrush(BackColor))
            using (var borderPen = new Pen(_borderColor, 1f))
            {
                e.Graphics.FillPath(bgBrush, bgPath);

                // Dibujar relleno de progreso si hay valor
                float percent = Math.Clamp((float)_value / _max, 0f, 1f);
                int fillWidth = (int)(bgRect.Width * percent);

                if (fillWidth > 2)
                {
                    var fillRect = new Rectangle(0, 0, fillWidth, bgRect.Height);
                    using (var fillPath = ThemeManager.CreateRoundedRectanglePath(fillRect, _borderRadius))
                    using (var fillBrush = new SolidBrush(_progressColor))
                    {
                        e.Graphics.FillPath(fillBrush, fillPath);
                    }
                }

                // Dibujar borde sutil exterior
                e.Graphics.DrawPath(borderPen, bgPath);
            }
        }
    }
}
