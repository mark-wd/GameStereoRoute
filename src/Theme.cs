// SPDX-License-Identifier: MPL-2.0
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GameStereoRoute
{
    internal static class Palette
    {
        internal static readonly Color Window = Color.FromArgb(18, 22, 25);
        internal static readonly Color Field = Color.FromArgb(28, 34, 38);
        internal static readonly Color FieldHover = Color.FromArgb(36, 43, 48);
        internal static readonly Color Line = Color.FromArgb(44, 52, 58);
        internal static readonly Color Edge = Color.FromArgb(62, 73, 81);
        internal static readonly Color EdgeHover = Color.FromArgb(96, 110, 120);
        internal static readonly Color Ink = Color.FromArgb(232, 238, 242);
        internal static readonly Color Muted = Color.FromArgb(150, 165, 176);
        internal static readonly Color Faint = Color.FromArgb(98, 112, 122);
        internal static readonly Color Accent = Color.FromArgb(68, 214, 44);
        internal static readonly Color AccentHover = Color.FromArgb(98, 226, 76);
        internal static readonly Color AccentPressed = Color.FromArgb(54, 178, 34);
        internal static readonly Color OnAccent = Color.FromArgb(10, 14, 10);
        internal static readonly Color Focus = Accent;
        internal static readonly Color Selection = Color.FromArgb(32, 72, 26);
    }

    internal static class DarkTitleBar
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        // DWMWA_USE_IMMERSIVE_DARK_MODE is 20, or 19 on Windows 10 builds before 18985.
        // DWMWA_CAPTION_COLOR (35) exists from Windows 11 and is ignored elsewhere.
        internal static void Apply(IntPtr hwnd, Color caption)
        {
            int on = 1;
            if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref on, 4);
            int colorref = ColorTranslator.ToWin32(caption);
            DwmSetWindowAttribute(hwnd, 35, ref colorref, 4);
        }
    }

    // Visual styles ignore BackColor on a drop-down list, so the closed box and the items are painted here.
    internal sealed class DarkComboBox : ComboBox
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ComboInfo
        {
            internal int Size, ItemLeft, ItemTop, ItemRight, ItemBottom, ButtonLeft, ButtonTop, ButtonRight, ButtonBottom, ButtonState;
            internal IntPtr Combo, Edit, List;
        }
        [DllImport("user32.dll")] static extern bool GetComboBoxInfo(IntPtr hwnd, ref ComboInfo info);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        bool hover;

        internal DarkComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            BackColor = Palette.Field;
            ForeColor = Palette.Ink;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var info = new ComboInfo { Size = Marshal.SizeOf(typeof(ComboInfo)) };
            if (GetComboBoxInfo(Handle, ref info)) SetWindowTheme(info.List, "DarkMode_Explorer", null);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ItemHeight = Font.Height * 4 / 3;
        }

        protected override void OnPaint(PaintEventArgs e) { Render(e.Graphics); }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if ((e.State & DrawItemState.ComboBoxEdit) != 0) { Render(e.Graphics); return; }
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selected ? Palette.Selection : Palette.Field)) e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index >= 0) DrawLabel(e.Graphics, GetItemText(Items[e.Index]), e.Bounds, Palette.Ink);
        }

        void Render(Graphics g)
        {
            var r = ClientRectangle;
            bool open = DroppedDown;
            bool focus = open || (Focused && ShowFocusCues);
            Color fill, edge;
            if (!Enabled) { fill = Palette.Window; edge = Palette.Line; }
            else
            {
                fill = hover || open ? Palette.FieldHover : Palette.Field;
                edge = focus ? Palette.Focus : hover ? Palette.EdgeHover : Palette.Edge;
            }
            using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, r);
            using (var pen = new Pen(edge)) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
            DrawLabel(g, SelectedIndex < 0 ? "" : GetItemText(SelectedItem), new Rectangle(r.X, r.Y, r.Width - r.Height, r.Height), Enabled ? Palette.Ink : Palette.Faint);
            // The arrow is a chevron centred in the square at the right end of the box.
            float x = r.Right - r.Height / 2f, y = r.Height / 2f, s = r.Height / 9f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Enabled ? Palette.Muted : Palette.Faint, Math.Max(1.5f, s / 2.5f)))
                g.DrawLines(pen, new[] { new PointF(x - s, y - s / 2), new PointF(x, y + s / 2), new PointF(x + s, y - s / 2) });
        }

        void DrawLabel(Graphics g, string text, Rectangle bounds, Color color)
        {
            int inset = Font.Height / 2;
            TextRenderer.DrawText(g, text, Font, new Rectangle(bounds.X + inset, bounds.Y, Math.Max(0, bounds.Width - inset), bounds.Height), color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void Hover(bool value) { hover = value; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { Hover(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover(false); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnChangeUICues(UICuesEventArgs e) { Invalidate(); base.OnChangeUICues(e); }
        protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }
        protected override void OnDropDown(EventArgs e) { Invalidate(); base.OnDropDown(e); }
        protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }
    }

    internal sealed class DarkButton : Button
    {
        readonly bool primary;
        bool hover, pressed;

        internal DarkButton(bool primary)
        {
            this.primary = primary;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var r = ClientRectangle;
            Color fill, edge, text;
            if (!Enabled) { fill = Palette.Field; edge = Palette.Line; text = Palette.Faint; }
            else if (primary) { fill = edge = pressed ? Palette.AccentPressed : hover ? Palette.AccentHover : Palette.Accent; text = Palette.OnAccent; }
            else { fill = pressed ? Palette.Window : hover ? Palette.FieldHover : Palette.Field; edge = hover ? Palette.EdgeHover : Palette.Edge; text = Palette.Ink; }
            bool focus = Enabled && Focused && ShowFocusCues;
            if (focus) edge = primary ? Palette.Ink : Palette.Focus;
            using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, r);
            using (var pen = new Pen(edge))
            {
                g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                if (focus) g.DrawRectangle(pen, r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
            }
            TextRenderer.DrawText(g, Text, Font, r, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        void State(bool isHover, bool isPressed) { hover = isHover; pressed = isPressed; Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { State(true, pressed); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { State(false, false); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) State(hover, true); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { State(hover, false); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnChangeUICues(UICuesEventArgs e) { Invalidate(); base.OnChangeUICues(e); }
    }
}
