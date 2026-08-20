using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace DescomprimirUI.Controls
{
    /// <summary>
    /// Barra de progreso plana con renderizado GDI+ optimizado, doble búfer y colores configurables.
    /// </summary>
    public class FlatProgressBar : Panel
    {
        private int _value = 0;
        private int _max = 100;
        private Color _progressColor = Color.FromArgb(0, 168, 150); // Acento Teal por defecto

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int Value
        {
            get => _value;
            set
            {
                _value = Math.Clamp(value, 0, _max);
                Invalidate();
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
        public Color ProgressColor
        {
            get => _progressColor;
            set
            {
                _progressColor = value;
                Invalidate();
            }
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
}
