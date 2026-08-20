using System;
using System.Drawing;
using System.Windows.Forms;
using DescomprimirUI.Models;

namespace DescomprimirUI
{
    public class ThemeColors
    {
        public Color FormBackground { get; set; }
        public Color PanelBackground { get; set; }
        public Color CardBackground { get; set; }
        public Color ControlBackground { get; set; }
        public Color ControlBorder { get; set; }
        public Color TextPrimary { get; set; }
        public Color TextSecondary { get; set; }
        public Color TextMuted { get; set; }
        public Color LogBackground { get; set; }
        public Color LogText { get; set; }
        public Color AccentPrimary { get; set; }
        public Color AccentSecondary { get; set; }
        public Color ButtonDefaultBack { get; set; }
        public Color ButtonDefaultFore { get; set; }
        public Color MenuBackground { get; set; }
        public Color MenuText { get; set; }
        public Color MenuSelectedBack { get; set; }
        public Color MenuBorder { get; set; }
    }

    public static class ThemeManager
    {
        public static readonly ThemeColors DarkTheme = new ThemeColors
        {
            FormBackground = Color.FromArgb(24, 24, 24),
            PanelBackground = Color.FromArgb(30, 30, 30),
            CardBackground = Color.FromArgb(36, 36, 36),
            ControlBackground = Color.FromArgb(45, 45, 48),
            ControlBorder = Color.FromArgb(63, 63, 70),
            TextPrimary = Color.FromArgb(240, 240, 240),
            TextSecondary = Color.FromArgb(180, 180, 180),
            TextMuted = Color.FromArgb(140, 140, 140),
            LogBackground = Color.FromArgb(18, 18, 18),
            LogText = Color.FromArgb(220, 220, 220),
            AccentPrimary = Color.FromArgb(0, 168, 150),      // Teal accent
            AccentSecondary = Color.FromArgb(0, 188, 212),    // Cyan
            ButtonDefaultBack = Color.FromArgb(63, 63, 70),
            ButtonDefaultFore = Color.White,
            MenuBackground = Color.FromArgb(30, 30, 30),
            MenuText = Color.FromArgb(230, 230, 230),
            MenuSelectedBack = Color.FromArgb(55, 55, 60),
            MenuBorder = Color.FromArgb(50, 50, 50)
        };

        public static readonly ThemeColors LightTheme = new ThemeColors
        {
            FormBackground = Color.FromArgb(243, 244, 246),   // Light slate/gray
            PanelBackground = Color.FromArgb(255, 255, 255),
            CardBackground = Color.FromArgb(248, 249, 250),
            ControlBackground = Color.FromArgb(255, 255, 255),
            ControlBorder = Color.FromArgb(209, 213, 219),
            TextPrimary = Color.FromArgb(31, 41, 55),
            TextSecondary = Color.FromArgb(75, 85, 99),
            TextMuted = Color.FromArgb(107, 114, 128),
            LogBackground = Color.FromArgb(24, 24, 27),        // Keep log dark/readable or modern dark terminal card
            LogText = Color.FromArgb(244, 244, 245),
            AccentPrimary = Color.FromArgb(13, 148, 136),      // Deep teal
            AccentSecondary = Color.FromArgb(2, 132, 199),     // Ocean blue
            ButtonDefaultBack = Color.FromArgb(229, 231, 235),
            ButtonDefaultFore = Color.FromArgb(31, 41, 55),
            MenuBackground = Color.FromArgb(255, 255, 255),
            MenuText = Color.FromArgb(31, 41, 55),
            MenuSelectedBack = Color.FromArgb(229, 231, 235),
            MenuBorder = Color.FromArgb(220, 220, 220)
        };

        public static ThemeColors GetColors(AppTheme theme)
        {
            var effective = SettingsManager.GetEffectiveTheme(theme);
            return effective == AppTheme.Light ? LightTheme : DarkTheme;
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
                    e.Graphics.DrawLine(pen, 4, y, e.Item.Width - 4, y);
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
