using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DescomprimirUI.Models;

namespace DescomprimirUI
{
    public class ThemeColors
    {
        public Color FormBackground { get; set; }
        public Color PanelBackground { get; set; }
        public Color CardBackground { get; set; }
        public Color CardBorder { get; set; }
        public Color ControlBackground { get; set; }
        public Color ControlBorder { get; set; }
        public Color TextPrimary { get; set; }
        public Color TextSecondary { get; set; }
        public Color TextMuted { get; set; }
        public Color LogBackground { get; set; }
        public Color LogText { get; set; }
        public Color AccentPrimary { get; set; }
        public Color AccentHover { get; set; }
        public Color AccentSecondary { get; set; }
        public Color ButtonDefaultBack { get; set; }
        public Color ButtonDefaultFore { get; set; }
        public Color MenuBackground { get; set; }
        public Color MenuText { get; set; }
        public Color MenuSelectedBack { get; set; }
        public Color MenuBorder { get; set; }
        public Color BadgeBackground { get; set; }
        public Color BadgeText { get; set; }
    }

    public static class ThemeManager
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        /// <summary>
        /// Aplica el modo oscuro nativo en la barra de título de la ventana de Windows (DWM).
        /// </summary>
        public static void ApplyImmersiveDarkMode(IntPtr hWnd, bool isDark)
        {
            if (hWnd == IntPtr.Zero) return;

            int useDarkMode = isDark ? 1 : 0;
            if (DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDarkMode, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDarkMode, sizeof(int));
            }
        }

        public static readonly ThemeColors DarkTheme = new ThemeColors
        {
            FormBackground = Color.FromArgb(28, 28, 30),        // Mica Dark
            PanelBackground = Color.FromArgb(34, 34, 37),       // Surface Dark
            CardBackground = Color.FromArgb(40, 40, 44),        // Fluent Solid Card
            CardBorder = Color.FromArgb(58, 58, 64),            // Subtle 1px Outline
            ControlBackground = Color.FromArgb(48, 48, 54),     // Input Field Dark
            ControlBorder = Color.FromArgb(70, 70, 78),
            TextPrimary = Color.FromArgb(245, 245, 247),
            TextSecondary = Color.FromArgb(170, 170, 178),
            TextMuted = Color.FromArgb(130, 130, 138),
            LogBackground = Color.FromArgb(18, 18, 20),         // Deep Terminal
            LogText = Color.FromArgb(235, 235, 240),
            AccentPrimary = Color.FromArgb(0, 168, 150),        // Vibrant Teal Accent
            AccentHover = Color.FromArgb(0, 194, 173),          // Hover Teal
            AccentSecondary = Color.FromArgb(2, 132, 199),       // Sky Blue
            ButtonDefaultBack = Color.FromArgb(54, 54, 60),
            ButtonDefaultFore = Color.FromArgb(240, 240, 245),
            MenuBackground = Color.FromArgb(34, 34, 37),
            MenuText = Color.FromArgb(235, 235, 240),
            MenuSelectedBack = Color.FromArgb(60, 60, 68),
            MenuBorder = Color.FromArgb(50, 50, 56),
            BadgeBackground = Color.FromArgb(50, 50, 58),
            BadgeText = Color.FromArgb(0, 210, 185)
        };

        public static readonly ThemeColors LightTheme = new ThemeColors
        {
            FormBackground = Color.FromArgb(243, 244, 246),     // Slate Light
            PanelBackground = Color.FromArgb(255, 255, 255),
            CardBackground = Color.FromArgb(255, 255, 255),      // Pure White Card
            CardBorder = Color.FromArgb(226, 232, 240),          // Subtle Slate Outline
            ControlBackground = Color.FromArgb(248, 250, 252),   // Soft Input
            ControlBorder = Color.FromArgb(203, 213, 225),
            TextPrimary = Color.FromArgb(15, 23, 42),            // Slate 900
            TextSecondary = Color.FromArgb(71, 85, 105),         // Slate 600
            TextMuted = Color.FromArgb(148, 163, 184),          // Slate 400
            LogBackground = Color.FromArgb(24, 24, 27),          // Dark Readability Card
            LogText = Color.FromArgb(244, 244, 245),
            AccentPrimary = Color.FromArgb(13, 148, 136),        // Deep Teal
            AccentHover = Color.FromArgb(15, 118, 110),          // Hover Deep Teal
            AccentSecondary = Color.FromArgb(2, 132, 199),       // Ocean Blue
            ButtonDefaultBack = Color.FromArgb(241, 245, 249),
            ButtonDefaultFore = Color.FromArgb(30, 41, 59),
            MenuBackground = Color.FromArgb(255, 255, 255),
            MenuText = Color.FromArgb(30, 41, 59),
            MenuSelectedBack = Color.FromArgb(241, 245, 249),
            MenuBorder = Color.FromArgb(226, 232, 240),
            BadgeBackground = Color.FromArgb(240, 253, 250),
            BadgeText = Color.FromArgb(13, 148, 136)
        };

        public static ThemeColors GetColors(AppTheme theme)
        {
            var effective = SettingsManager.GetEffectiveTheme(theme);
            return effective == AppTheme.Light ? LightTheme : DarkTheme;
        }

        public static GraphicsPath CreateRoundedRectanglePath(Rectangle bounds, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            int diameter = radius * 2;
            var arc = new Rectangle(bounds.Location, new Size(diameter, diameter));

            // Superior Izquierda
            path.AddArc(arc, 180, 90);

            // Superior Derecha
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);

            // Inferior Derecha
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);

            // Inferior Izquierda
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);

            path.CloseFigure();
            return path;
        }

        public static ToolStripRenderer CreateMenuRenderer(ThemeColors colors)
        {
            return new CustomThemeMenuRenderer(colors);
        }

        private class CustomThemeMenuRenderer : ToolStripProfessionalRenderer
        {
            private readonly ThemeColors _colors;

            public CustomThemeMenuRenderer(ThemeColors colors) : base(new CustomColorTable(colors))
            {
                _colors = colors;
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                e.TextColor = e.Item.Selected ? _colors.TextPrimary : _colors.MenuText;
                base.OnRenderItemText(e);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (e.Item.Selected || e.Item.Pressed)
                {
                    using (var brush = new SolidBrush(_colors.MenuSelectedBack))
                    {
                        e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
                    }
                }
                else
                {
                    using (var brush = new SolidBrush(_colors.MenuBackground))
                    {
                        e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
                    }
                }
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                using (var pen = new Pen(_colors.MenuBorder))
                {
                    int y = e.Item.Height / 2;
                    e.Graphics.DrawLine(pen, 6, y, e.Item.Width - 6, y);
                }
            }
        }

        private class CustomColorTable : ProfessionalColorTable
        {
            private readonly ThemeColors _colors;

            public CustomColorTable(ThemeColors colors)
            {
                _colors = colors;
                UseSystemColors = false;
            }

            public override Color MenuBorder => _colors.MenuBorder;
            public override Color MenuItemBorder => Color.Transparent;
            public override Color MenuItemSelected => _colors.MenuSelectedBack;
            public override Color MenuItemSelectedGradientBegin => _colors.MenuSelectedBack;
            public override Color MenuItemSelectedGradientEnd => _colors.MenuSelectedBack;
            public override Color MenuStripGradientBegin => _colors.MenuBackground;
            public override Color MenuStripGradientEnd => _colors.MenuBackground;
            public override Color ToolStripDropDownBackground => _colors.MenuBackground;
            public override Color ImageMarginGradientBegin => _colors.MenuBackground;
            public override Color ImageMarginGradientMiddle => _colors.MenuBackground;
            public override Color ImageMarginGradientEnd => _colors.MenuBackground;
            public override Color CheckBackground => _colors.AccentPrimary;
            public override Color CheckSelectedBackground => _colors.AccentPrimary;
            public override Color CheckPressedBackground => _colors.AccentPrimary;
            public override Color ButtonSelectedHighlight => _colors.MenuSelectedBack;
            public override Color SeparatorDark => _colors.MenuBorder;
            public override Color SeparatorLight => _colors.MenuBorder;
        }
    }
}
