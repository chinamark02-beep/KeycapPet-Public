using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Nut65Desk
{
    // A separate owned tool window keeps the lock reachable even while the
    // keyboard HWND is completely click-through. No control takes typing focus.
    internal sealed class OverlayControls : Form
    {
        private readonly ToolStrip strip = new ToolStrip();
        private readonly ToolStripButton grip, flat, model;
        private readonly ToolStripDropDownButton views;
        private readonly LockTab padlock;
        private readonly Pet pet;
        private readonly Timer hover = new Timer { Interval = 80 };
        private Rectangle wakeArea;
        private bool moving, unlocked;
        private int dpi, lastInside;
        private Font scaledFont;

        internal OverlayControls(Pet owner)
        {
            pet = owner;
            Owner = owner;
            padlock = new LockTab(owner);
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            Text = "键盘桌宠控制条";
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(48, 51, 55);
            Font = SystemFonts.MessageBoxFont;
            strip.Font = Font;
            strip.GripStyle = ToolStripGripStyle.Hidden;
            strip.CanOverflow = false;
            strip.TabStop = false;
            strip.LayoutStyle = ToolStripLayoutStyle.HorizontalStackWithOverflow;
            strip.Renderer = new BarRenderer();
            strip.BackColor = BackColor;
            strip.ForeColor = Color.WhiteSmoke;
            strip.Padding = new Padding(2);
            strip.Dock = DockStyle.None;
            strip.AutoSize = false;
            Controls.Add(strip);

            grip = Button("移动桌宠", null);
            grip.DisplayStyle = ToolStripItemDisplayStyle.None;
            grip.AutoSize = false;
            grip.ToolTipText = "拖动此处移动桌宠";
            grip.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                moving = true;
                strip.Capture = true;
                pet.StartPositionDrag();
            };
            strip.MouseMove += delegate { if (moving) pet.UpdatePositionDrag(); };
            strip.MouseUp += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) FinishMove();
            };
            strip.MouseCaptureChanged += delegate { if (!strip.Capture) FinishMove(); };

            flat = Button("2D", delegate { pet.ChangeMode(false); });
            model = Button("3D", delegate { pet.ChangeMode(true); });
            views = new ToolStripDropDownButton("俯视") { DisplayStyle = ToolStripItemDisplayStyle.Text, AccessibleName = "固定视角" };
            views.ToolTipText = "选择固定视角";
            for (int i = 0; i < PetViews.Ids.Length; i++)
            {
                string id = PetViews.Ids[i];
                views.DropDownItems.Add(new ToolStripMenuItem(PetViews.Names[i], null,
                    delegate { pet.ChooseView(id); }) { Tag = id });
            }
            strip.Items.Add(views);
            hover.Tick += delegate { PollPointer(); };
        }

        private ToolStripButton Button(string title, EventHandler action)
        {
            var item = new ToolStripButton(title) { AccessibleName = title,
                DisplayStyle = ToolStripItemDisplayStyle.Text, Margin = new Padding(1, 1, 1, 1) };
            if (action != null) item.Click += action;
            strip.Items.Add(item);
            return item;
        }

        private void FinishMove()
        {
            if (!moving) return;
            moving = false;
            strip.Capture = false;
            pet.FinishPositionDrag();
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            base.WndProc(ref m);
        }

        internal void ShowState(bool unlocked, bool has2D, bool in3D, string view, string[] availableViews)
        {
            this.unlocked = unlocked;
            strip.SuspendLayout();
            grip.Available = unlocked;
            flat.Available = unlocked && has2D;
            model.Available = unlocked && availableViews.Length > 0;
            views.Available = unlocked && in3D;
            flat.Checked = !in3D;
            model.Checked = in3D;
            flat.Enabled = has2D;
            model.Enabled = availableViews.Length > 0;
            model.ToolTipText = "切换为三维模型";
            flat.ToolTipText = "切换为二维配列";
            views.Enabled = in3D;
            int i = Math.Max(0, Array.IndexOf(PetViews.Ids, view));
            views.Text = PetViews.Names[i];
            foreach (ToolStripMenuItem item in views.DropDownItems)
            {
                item.Checked = (string)item.Tag == view;
                item.Available = item.Enabled = Array.IndexOf(availableViews, (string)item.Tag) >= 0;
            }
            padlock.SetUnlocked(unlocked);
            strip.ResumeLayout(true);
            AnchorToPet();
            if (padlock.Visible) ShowTools(unlocked);
        }

        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point point);

        internal void StartWatching()
        {
            PollPointer();
            hover.Start();
        }

        private void PollPointer()
        {
            Point p;
            if (!GetCursorPos(out p)) p = new Point(Int32.MinValue, Int32.MinValue);
            TrackPointer(p, Environment.TickCount);
        }

        // The hotspot is geometric only. Both HWNDs are hidden when idle.
        internal void TrackPointer(Point p, int now)
        {
            bool inArea = wakeArea.Contains(p) || (Visible && Rectangle.Inflate(Bounds, P(3), P(3)).Contains(p));
            if (pet.Visible && (inArea || moving || padlock.Capture || views.DropDown.Visible))
            {
                lastInside = now;
                if (!padlock.Visible) padlock.Show();
                ShowTools(unlocked);
            }
            else if (!pet.Visible || (padlock.Visible && unchecked(now - lastInside) >= 200))
            {
                ShowTools(false);
                padlock.Hide();
            }
        }

        private void ShowTools(bool show)
        {
            if (show == Visible) return;
            if (show) Show(); else Hide();
        }

        private int P(float value) { return Math.Max(1, (int)Math.Round(value * dpi / 96f)); }

        internal void AnchorToPet()
        {
            int newDpi;
            try { newDpi = (int)GetDpiForWindow(pet.Handle); }
            catch (EntryPointNotFoundException) { using (var g = pet.CreateGraphics()) newDpi = (int)g.DpiX; }
            if (newDpi <= 0) newDpi = 96;
            if (dpi != newDpi)
            {
                dpi = newDpi;
                var previous = scaledFont;
                var system = SystemFonts.MessageBoxFont;
                scaledFont = new Font(system.FontFamily, system.SizeInPoints * dpi / 72f, system.Style, GraphicsUnit.Pixel);
                strip.Font = scaledFont;
                if (previous != null) previous.Dispose();
                grip.Size = new Size(P(18), P(21));
                strip.Padding = new Padding(P(2), P(1), P(2), P(1));
            }
            strip.Size = strip.GetPreferredSize(Size.Empty);
            ClientSize = strip.Size;
            var b = pet.Bounds;
            var work = Screen.FromRectangle(b).WorkingArea;
            int side = P(20), gap = P(3), row = Math.Max(Height, P(26));
            int right = Math.Max(work.Left + side, Math.Min(work.Right, b.Right));
            // Keep the same accessible corner even when the pet touches the top edge.
            int y = Math.Max(work.Top, Math.Min(work.Bottom - row, b.Top - gap - row));
            // A tiny keyboard can be placed right against the left edge.
            // In that case let the toolbar grow rightward from the lock.
            int lockX = right - side, barX = lockX - gap - Width;
            if (barX < work.Left) barX = lockX + side + gap;
            Location = new Point(Math.Min(work.Right - Width, Math.Max(work.Left, barX)), y + (row-Height)/2);
            padlock.SetBounds(lockX, y + (row-side)/2, side, side);
            wakeArea = Rectangle.Union(Rectangle.Inflate(padlock.Bounds, P(3), P(3)),
                new Rectangle(right-P(32), b.Top, P(32), P(16)));
        }

        private static GraphicsPath Rounded(RectangleF b, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(b.Width, b.Height));
            var p = new GraphicsPath();
            p.AddArc(b.Left, b.Top, d, d, 180, 90); p.AddArc(b.Right - d, b.Top, d, d, 270, 90);
            p.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90); p.AddArc(b.Left, b.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }

        // This independent per-pixel-alpha HWND contains only the small lock.
        // The outer curve and the glyph are rasterized at the monitor's native DPI.
        private sealed class LockTab : Form
        {
            private readonly Pet pet;
            private WindowSurface.Dib surface;
            private bool open, pressed, hot;

            internal LockTab(Pet owner)
            {
                pet = owner;
                Owner = pet;
                Text = "桌宠锁";
                FormBorderStyle = FormBorderStyle.None;
                AutoScaleMode = AutoScaleMode.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                TopMost = true;
                AccessibleRole = AccessibleRole.PushButton;
                Cursor = Cursors.Hand;
                SetUnlocked(false);
            }
            internal void SetUnlocked(bool value)
            {
                open = value;
                AccessibleName = open ? "锁定桌宠" : "解锁桌宠";
                DrawTab();
            }
            protected override bool ShowWithoutActivation { get { return true; } }
            protected override AccessibleObject CreateAccessibilityInstance() { return new LockAction(this); }
            private sealed class LockAction : Control.ControlAccessibleObject
            {
                private readonly LockTab tab;
                internal LockAction(LockTab tab) : base(tab) { this.tab = tab; }
                public override string DefaultAction { get { return tab.AccessibleName; } }
                public override void DoDefaultAction() { if (tab.Visible) tab.pet.ToggleLocked(); }
            }
            protected override CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80 | 0x80000; return cp; }
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
                base.WndProc(ref m);
            }
            protected override void OnVisibleChanged(EventArgs e)
            {
                base.OnVisibleChanged(e);
                if (!Visible) hot = pressed = false;
                DrawTab();
            }
            protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); DrawTab(); }
            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; DrawTab(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; DrawTab(); }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left) { pressed = Capture = true; DrawTab(); }
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                bool click = pressed && ClientRectangle.Contains(e.Location);
                pressed = false; Capture = false;
                if (click) pet.ToggleLocked();
                DrawTab();
                base.OnMouseUp(e);
            }
            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (pressed && !Capture) { pressed = false; DrawTab(); }
            }
            private void DrawTab()
            {
                if (!Visible || !IsHandleCreated || Width <= 0 || Height <= 0) return;
                if (surface == null || surface.Size != ClientSize)
                {
                    if (surface != null) surface.Dispose();
                    surface = new WindowSurface.Dib(ClientSize);
                }
                using (var bmp = surface.AsBitmap())
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.ScaleTransform(Width / 20f, Height / 20f);
                    Color tint = pressed ? Color.FromArgb(249,40,48,52) : hot ? Color.FromArgb(246,61,70,75) : Color.FromArgb(232,44,49,53);
                    using (var bg = new SolidBrush(tint))
                    using (var tile = Rounded(new RectangleF(.5f,.5f,19,19),6))
                    using (var edge = new Pen(Color.FromArgb(90,216,224,225),.65f))
                    using (var body = Rounded(new RectangleF(5.5f,9.2f,9,6.75f),1.45f))
                    using (var shackle = new Pen(Color.WhiteSmoke,1.45f))
                    {
                        g.FillPath(bg,tile);
                        g.DrawPath(edge,tile);
                        shackle.StartCap = shackle.EndCap = LineCap.Round;
                        float x = open ? 9.0f : 7.4f;
                        g.DrawArc(shackle,x,4.5f,5.2f,5.4f,180,180);
                        g.DrawLine(shackle,x,7.2f,x,10.0f);
                        g.DrawLine(shackle,x+5.2f,7.2f,x+5.2f,open ? 7.8f : 10.0f);
                        g.FillPath(Brushes.WhiteSmoke,body);
                        g.FillEllipse(bg,9.25f,11.4f,1.5f,2.15f);
                    }
                }
                surface.Present(Handle, Location);
            }
            protected override void Dispose(bool disposing)
            {
                if (disposing && surface != null) { surface.Dispose(); surface = null; }
                base.Dispose(disposing);
            }
        }

        private sealed class BarRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                var button = (ToolStripButton)e.Item;
                if (button.Selected || button.Checked)
                    using (var b = new SolidBrush(button.Checked ? Color.FromArgb(53, 100, 111) : Color.FromArgb(77, 82, 87)))
                        e.Graphics.FillRectangle(b, new Rectangle(Point.Empty, button.Size));
                if (button.DisplayStyle != ToolStripItemDisplayStyle.None) return;
                float s = button.Height / 21f;
                for (int y = -1; y <= 1; y++)
                    for (int x = 0; x < 2; x++)
                        e.Graphics.FillRectangle(Brushes.Gainsboro,(int)(button.Width*.5f + (x*4-3)*s),
                            (int)(button.Height*.5f + (y*4-1)*s), Math.Max(1,(int)(2*s)), Math.Max(1,(int)(2*s)));
            }
            protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected) return;
                using (var b = new SolidBrush(Color.FromArgb(77, 82, 87)))
                    e.Graphics.FillRectangle(b, new Rectangle(Point.Empty, e.Item.Size));
            }
            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                e.ArrowColor = e.Item.Enabled ? Color.WhiteSmoke : Color.Silver; base.OnRenderArrow(e);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hover.Stop();
                hover.Dispose();
                padlock.Dispose();
                if (scaledFont != null) scaledFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
