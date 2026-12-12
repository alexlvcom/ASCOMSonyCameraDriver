using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ASCOM.SonyMirrorless
{
    internal static class DialogInteraction
    {
        private const string DriverThemeKey = @"HKEY_CURRENT_USER\Software\AlexLV\SonyMirrorless";
        private const string WindowsThemeKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string ThemeValue = "Theme";

        public static string LoadTheme()
        {
            return Registry.GetValue(DriverThemeKey, ThemeValue, "System") as string ?? "System";
        }

        public static void SaveTheme(string theme)
        {
            Registry.SetValue(DriverThemeKey, ThemeValue, theme);
        }

        public static Action<string> Apply(Control container)
        {
            var scope = new ThemeScope(LoadTheme());
            Attach(container, scope);
            return scope.Change;
        }

        private sealed class ThemeScope
        {
            public bool Dark { get; private set; }
            public event Action Changed;

            public ThemeScope(string theme)
            {
                Change(theme);
            }

            public void Change(string theme)
            {
                Dark = theme == "Dark" || (theme != "Light" &&
                    Equals(Registry.GetValue(WindowsThemeKey, "AppsUseLightTheme", 1), 0));
                if (Changed != null)
                    Changed();
            }
        }

        private static void Attach(Control control, ThemeScope scope)
        {
            if (control is Button || control is TextBoxBase || control is ComboBox || control is NumericUpDown)
                Style(control, scope);

            foreach (Control child in control.Controls)
                Attach(child, scope);

            control.ControlAdded += delegate(object sender, ControlEventArgs args) { Attach(args.Control, scope); };
        }

        private static void Style(Control control, ThemeScope scope)
        {
            if (SystemInformation.HighContrast)
                return;

            var button = control as Button;
            var combo = control as ComboBox;
            if (button != null)
            {
                button.FlatStyle = FlatStyle.Flat;
                button.FlatAppearance.BorderSize = 0;
                button.UseVisualStyleBackColor = false;
            }
            if (combo != null)
            {
                combo.FlatStyle = FlatStyle.Flat;
                if (combo.DropDownStyle != ComboBoxStyle.Simple)
                    new ComboArrow(combo, scope);
            }
            var text = control as TextBoxBase;
            if (text != null && text.BorderStyle == BorderStyle.Fixed3D)
                text.BorderStyle = BorderStyle.FixedSingle;

            bool over = false;
            Action refresh = delegate
            {
                var dark = scope.Dark;
                Color normal = ColorTranslator.FromHtml(dark ? "#222326" : "#FFFFFF");
                Color hover = ColorTranslator.FromHtml(dark ? "#3D3D3D" : "#E3E7EC");
                Color focus = ColorTranslator.FromHtml(dark ? "#37404E" : "#DBE9FB");
                if (button != null)
                {
                    button.FlatAppearance.MouseOverBackColor = hover;
                    button.FlatAppearance.MouseDownBackColor = Pressed(dark);
                }
                var interactiveFill = button != null || combo != null;
                var active = interactiveFill && (control.ContainsFocus || (combo != null && combo.DroppedDown));
                control.BackColor = !control.Enabled ? SystemColors.Control : active ? focus : interactiveFill && over ? hover : normal;
                control.ForeColor = !control.Enabled ? SystemColors.GrayText : dark ? Color.WhiteSmoke : Color.FromArgb(32, 32, 32);
                control.Invalidate();
            };
            control.MouseEnter += delegate { over = true; refresh(); };
            control.MouseLeave += delegate { over = false; refresh(); };
            control.Enter += delegate { refresh(); };
            control.Leave += delegate { refresh(); };
            control.EnabledChanged += delegate { refresh(); };
            if (button != null)
            {
                button.KeyDown += delegate(object sender, KeyEventArgs args)
                {
                    if (args.KeyCode == Keys.Space)
                        button.BackColor = Pressed(scope.Dark);
                };
                button.KeyUp += delegate { refresh(); };
            }
            if (combo != null)
            {
                combo.DropDown += delegate { refresh(); };
                combo.DropDownClosed += delegate { refresh(); };
            }
            scope.Changed += refresh;
            control.Disposed += delegate { scope.Changed -= refresh; };
            refresh();
        }

        private static Color Pressed(bool dark)
        {
            return ColorTranslator.FromHtml(dark ? "#191A1D" : "#CCD0D5");
        }

        private sealed class ComboArrow : NativeWindow
        {
            private const int PaintMessage = 0x000F;
            private readonly ComboBox combo;
            private readonly ThemeScope scope;

            [StructLayout(LayoutKind.Sequential)]
            private struct Rect
            {
                public int Left, Top, Right, Bottom;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct ComboInfo
            {
                public int Size;
                public Rect Item;
                public Rect Button;
                public int ButtonState;
                public IntPtr Combo, Edit, List;
            }

            [DllImport("user32.dll")]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool GetComboBoxInfo(IntPtr handle, ref ComboInfo info);

            public ComboArrow(ComboBox combo, ThemeScope scope)
            {
                this.combo = combo;
                this.scope = scope;
                combo.HandleCreated += delegate { AssignHandle(combo.Handle); };
                combo.HandleDestroyed += delegate { ReleaseHandle(); };
                if (combo.IsHandleCreated)
                    AssignHandle(combo.Handle);
            }

            protected override void WndProc(ref Message message)
            {
                base.WndProc(ref message);
                if (message.Msg != PaintMessage || !combo.Enabled ||
                    (!combo.ContainsFocus && !combo.DroppedDown) || SystemInformation.HighContrast)
                    return;

                var info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
                if (!GetComboBoxInfo(Handle, ref info))
                    return;

                var box = Rectangle.FromLTRB(info.Button.Left, info.Button.Top, info.Button.Right, info.Button.Bottom);
                if (box.Width < 8 || box.Height < 8)
                    return;

                var middle = new Point(box.Left + box.Width / 2, box.Top + box.Height / 2);
                int span = Math.Max(3, box.Width / 5);
                int direction = combo.DroppedDown ? -1 : 1;
                var fill = ColorTranslator.FromHtml(scope.Dark ? "#495A74" : "#C0DAF8");
                var ink = ColorTranslator.FromHtml(scope.Dark ? "#B6D3FF" : "#004D9E");
                using (var graphics = Graphics.FromHwnd(Handle))
                using (var brush = new SolidBrush(fill))
                using (var pen = new Pen(ink, 1.5f))
                {
                    graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    box.Inflate(-1, -1);
                    graphics.FillRectangle(brush, box);
                    graphics.DrawLines(pen, new[] {
                        new Point(middle.X - span, middle.Y - direction * span / 2),
                        new Point(middle.X, middle.Y + direction * span / 2),
                        new Point(middle.X + span, middle.Y - direction * span / 2)
                    });
                }
            }
        }
    }
}
