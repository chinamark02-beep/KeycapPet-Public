using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("键盘桌宠")]
[assembly: AssemblyDescription("透明桌面键盘与独立键帽行程动画")]
[assembly: AssemblyVersion("1.17.1.0")]

namespace Nut65Desk
{
    internal sealed class Pet : Form
    {
        private KeyboardArt art;
        private readonly KeyboardLibrary library;
        private readonly string settingsPath;
        private readonly Preferences settings;
        private KeyboardPackage selected;
        private readonly Dictionary<string, KeyTravel> physical = new Dictionary<string, KeyTravel>(StringComparer.Ordinal);
        private KeyTravel[] keys;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 15 };
        private readonly NotifyIcon tray;
        private readonly Icon trayIcon;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem moveItem;
        private readonly ToolStripMenuItem clearGapItem;
        private readonly ToolStripMenuItem keyboards = new ToolStripMenuItem("选择键盘");
        private readonly ToolStripMenuItem effects = new ToolStripMenuItem("按键效果");
        private readonly ToolStripMenuItem lighting = new ToolStripMenuItem("键盘灯光");
        private readonly ToolStripMenuItem pawItem = new ToolStripMenuItem("猫爪敲击");
        private string activeEffect;
        private readonly ToolStripMenuItem sizes = new ToolStripMenuItem("键盘大小");
        private readonly ToolStripMenuItem modes = new ToolStripMenuItem("显示模式");
        private readonly ToolStripMenuItem mode2d = new ToolStripMenuItem("2D 配列");
        private readonly ToolStripMenuItem mode3d = new ToolStripMenuItem("3D 模型");
        private readonly ToolStripMenuItem angles = new ToolStripMenuItem("三维视角");
        private OverlayControls controlsBar;
        private string[] availableViews = new string[0];
        private BakedViewSpec viewSpec;
        private readonly TrackBar sizeSlider = new TrackBar();
        private readonly System.Windows.Forms.Timer sizeTimer = new System.Windows.Forms.Timer { Interval = 280 };
        private Screen sizeScreen;
        private Point sizeOrigin;
        private Rectangle sizeRollback;
        private bool sizePending, syncingSize;
        private WindowSurface surface;
        private KeyboardHook hook;
        private bool dragging, unlocked, sessionLocked, sleeping, sessionRegistered, resourcesDisposed;
        private Point dragOffset;
        internal Pet(KeyboardLibrary available, string prefsPath)
        {
            library = available;
            settingsPath = prefsPath;
            settings = Preferences.Read(settingsPath);
            unlocked = settings.unlocked;
            Text = "键盘桌宠";
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            timer.Tick += delegate { Animate(false); };

            menu = new ContextMenuStrip();
            moveItem = new ToolStripMenuItem("解锁桌宠") { CheckOnClick = true, Checked = unlocked };
            moveItem.CheckedChanged += delegate { SetMovable(moveItem.Checked); };
            menu.Items.Add(moveItem);
            mode2d.Click += delegate { ChangeMode(false); };
            mode3d.Click += delegate { ChangeMode(true); };
            modes.DropDownItems.AddRange(new ToolStripItem[] { mode2d, mode3d });
            menu.Items.Add(modes);
            for (int i = 0; i < PetViews.Ids.Length; i++)
            {
                string id = PetViews.Ids[i];
                angles.DropDownItems.Add(new ToolStripMenuItem(PetViews.Names[i], null, delegate { ChooseView(id); }) { Tag = id });
            }
            menu.Items.Add(angles);
            AddSizeMenu();
            AddBrightnessMenu();
            clearGapItem = new ToolStripMenuItem("透明键缝") { Checked = settings.clearGaps };
            for (int i = 0; i < Effects.Ids.Length; i++)
            {
                string id = Effects.Ids[i];
                var option = new ToolStripMenuItem(Effects.Names[i]) { Tag = id, Checked = settings.effect == id };
                option.Click += delegate { ChangeSelection(selected, settings.clearGaps, id); };
                effects.DropDownItems.Add(option);
            }
            menu.Items.Insert(0, effects);
            menu.Items.Insert(1, keyboards);
            lighting.DropDownItems.Add(new ToolStripMenuItem("常驻幻彩", null, delegate { ChooseLight(AmbientLights.Rainbow); }) { Tag = AmbientLights.Rainbow });
            lighting.DropDownItems.Add(new ToolStripMenuItem("常亮红光", null, delegate { ChooseLight(AmbientLights.Red); }) { Tag = AmbientLights.Red });
            lighting.DropDownItems.Add(new ToolStripMenuItem("按键涟漪", null, delegate { ChooseLight(AmbientLights.Ripple); }) { Tag = AmbientLights.Ripple });
            lighting.DropDownItems.Add(new ToolStripMenuItem("关闭灯光", null, delegate { ChooseLight(AmbientLights.Off); }) { Tag = AmbientLights.Off });
            menu.Items.Insert(1, lighting);
            pawItem.Click += delegate { TogglePaws(); };
            menu.Items.Insert(2, pawItem);
            menu.Items.Insert(0, new ToolStripMenuItem("素材库…", null, delegate { OpenGallery(); }));
            keyboards.DropDownOpening += delegate { RefreshKeyboards(); };
            clearGapItem.Click += delegate { ChangeSelection(selected, !settings.clearGaps, settings.effect); };
            menu.Items.Add(clearGapItem);
            menu.Items.Add("移到当前屏幕右上角", null, delegate { MoveToCorner(Corner.TopRight); });
            menu.Items.Add("移到当前屏幕右下角", null, delegate { MoveToCorner(Corner.BottomRight); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { Close(); });
            trayIcon = MakeIcon();
            tray = new NotifyIcon { Icon = trayIcon, Text = "键盘桌宠", ContextMenuStrip = menu };
            tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) OpenGallery();
            };
            StartWithAvailableKeyboard();
            RefreshKeyboards();
            UpdateControls();
        }

        private void OpenGallery()
        {
            try
            {
                if (GalleryLink.Activate()) return;
                string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "KeycapPet.Gallery.exe");
                using (Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })) { }
            }
            catch (Exception) { Notify("无法启动素材库，请检查安装文件。"); }
        }

        private void StartWithAvailableKeyboard()
        {
            var packages = library.Scan().OrderBy(k => String.Equals(k.id, settings.keyboard, StringComparison.OrdinalIgnoreCase) ? 0 :
                String.Equals(k.id, "mint68", StringComparison.OrdinalIgnoreCase) ? 1 : 2);
            Exception last = null;
            bool positioned = settings.x.HasValue && settings.y.HasValue;
            var monitor = positioned
                ? Screen.FromPoint(new Point(settings.x.Value, settings.y.Value)) : Screen.FromPoint(Cursor.Position);
            foreach (var package in packages)
            {
                foreach (string id in new[] { settings.effect }.Concat(package.SupportedEffects).Distinct())
                {
                    try
                    {
                        if (positioned) Location = new Point(settings.x.Value, settings.y.Value);
                        ApplySelection(package, settings.clearGaps, id, monitor);
                        Place(monitor, positioned ? Corner.Keep : Corner.TopRight);
                        return;
                    }
                    catch (Exception e) { last = e; }
                }
            }
            throw new InvalidDataException("没有可载入的键盘包。请检查 assets\\keyboards 或用户键盘目录。" +
                (last == null ? "" : Environment.NewLine + last.Message), last);
        }

        // Package names are data. Ampersands in WinForms labels otherwise mark accelerators.
        private static string MenuLabel(string value)
        {
            return value.Replace("&", "&&");
        }

        private void RefreshKeyboards()
        {
            while (keyboards.DropDownItems.Count > 0) keyboards.DropDownItems[0].Dispose();
            var match = StringComparer.OrdinalIgnoreCase;
            var order = StringComparer.CurrentCultureIgnoreCase;
            // Build only paths with a ready-to-load assembly. Models and colours
            // are navigation only; a package id belongs exclusively to a leaf.
            foreach (var model in library.Scan().GroupBy(p => p.menu.model, match).OrderBy(g => g.Key, order))
            {
                var modelItem = new ToolStripMenuItem(MenuLabel(model.Key));
                foreach (var color in model.GroupBy(p => p.menu.color, match).OrderBy(g => g.Key, order))
                {
                    var colorItem = new ToolStripMenuItem(MenuLabel(color.Key));
                    var keysets = color.GroupBy(p => p.menu.keycaps, match)
                        .OrderBy(g => g.Key == "原配键帽" ? 0 : 1).ThenBy(g => g.Key, order);
                    foreach (var group in keysets)
                    {
                        bool duplicate = group.Count() > 1;
                        foreach (var package in group.OrderBy(p => p.id, match))
                        {
                            var choice = package;
                            string label = choice.menu.keycaps + (duplicate ? "（" + choice.id + "）" : "");
                            var item = new ToolStripMenuItem(MenuLabel(label)) { Tag = choice.id };
                            item.Click += delegate { ChangeSelection(choice, settings.clearGaps, settings.effect); };
                            colorItem.DropDownItems.Add(item);
                        }
                    }
                    modelItem.DropDownItems.Add(colorItem);
                }
                keyboards.DropDownItems.Add(modelItem);
            }
            MarkKeyboardPath(keyboards, selected.id);
            keyboards.DropDownItems.Add(new ToolStripSeparator());
            keyboards.DropDownItems.Add("打开键盘目录", null, delegate {
                try {
                    Directory.CreateDirectory(library.UserFolder);
                    Process.Start(new ProcessStartInfo(library.UserFolder) { UseShellExecute = true });
                } catch (Exception err) { Notify(err.Message); }
            });
        }

        private static bool MarkKeyboardPath(ToolStripMenuItem parent, string packageId)
        {
            bool found = false;
            foreach (var item in parent.DropDownItems.OfType<ToolStripMenuItem>())
            {
                if (item.HasDropDownItems) item.Checked = MarkKeyboardPath(item, packageId);
                else if (item.Tag is string) item.Checked = String.Equals((string)item.Tag, packageId, StringComparison.OrdinalIgnoreCase);
                else continue; // "打开键盘目录"
                found |= item.Checked;
            }
            return found;
        }

        private void Notify(string text)
        {
            tray.ShowBalloonTip(3500, "键盘桌宠", text, ToolTipIcon.Warning);
        }

        private void Save()
        {
            settings.x = Left;
            settings.y = Top;
            try { settings.Write(settingsPath); }
            catch (Exception e) { Notify("本次设置已生效，保存失败。" + Environment.NewLine + e.Message); }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 /* layered */ | 0x08000000 /* no activate */ | 0x80 /* tool window */;
                if (!unlocked) cp.ExStyle |= 0x20 /* click through */;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            hook = new KeyboardHook(Handle);
            GalleryLink.Mark(Handle, false, true);
            // Same lock/unlock boundary as OverKeys v0.3.5 lib/utils/hooks.dart.
            sessionRegistered = WTSRegisterSessionNotification(Handle, 0);
            if (!sessionRegistered)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法订阅 Windows 锁屏通知。");
            tray.Visible = true;
            Animate(true);
            controlsBar = new OverlayControls(this);
            UpdateControls();
            controlsBar.StartWatching();
        }

        private void UpdateControls()
        {
            bool in3D = viewSpec != null;
            mode2d.Available = mode2d.Enabled = selected.Has2D;
            mode2d.Checked = !in3D;
            mode3d.Checked = in3D;
            mode3d.Available = mode3d.Enabled = availableViews.Length > 0;
            angles.Available = angles.Enabled = in3D;
            string activeView = in3D ? viewSpec.Id : settings.fixedView;
            foreach (ToolStripMenuItem item in angles.DropDownItems)
            {
                item.Checked = (string)item.Tag == activeView;
                item.Available = item.Enabled = Array.IndexOf(availableViews, (string)item.Tag) >= 0;
            }
            clearGapItem.Available = clearGapItem.Enabled = !in3D;
            pawItem.Available = pawItem.Enabled = TypingPaws.Available(viewSpec);
            pawItem.Checked = surface.Paws != null;
            var baked = surface as BakedSurface;
            lighting.Available = selected.Lights.Any(mode => mode != AmbientLights.Off);
            lighting.Enabled = baked != null && baked.HasLightPixels;
            lighting.Text = lighting.Enabled ? "键盘灯光" : in3D ? "键盘灯光（此视角不可用）" : "键盘灯光（切换到 3D 后可用）";
            foreach (ToolStripMenuItem item in lighting.DropDownItems)
            {
                item.Available = item.Enabled = selected.Lights.Contains((string)item.Tag);
                item.Enabled = item.Enabled && baked != null && baked.SupportsLight((string)item.Tag);
                item.Checked = item.Enabled && (string)item.Tag == CurrentLight;
            }
            foreach (ToolStripMenuItem item in effects.DropDownItems)
            {
                item.Available = item.Enabled = selected.SupportedEffects.Contains((string)item.Tag);
                item.Checked = (string)item.Tag == activeEffect;
            }
            Cursor = unlocked ? Cursors.SizeAll : Cursors.Default;
            if (controlsBar != null) controlsBar.ShowState(unlocked, selected.Has2D, in3D, activeView, availableViews);
        }

        private string CurrentLight
        {
            get {
                string preferred = settings.LightFor(selected.id);
                return selected.Lights.Contains(preferred) ? preferred : AmbientLights.Off;
            }
        }

        private void ChooseLight(string mode)
        {
            var baked = surface as BakedSurface;
            if (baked == null || !baked.SupportsLight(mode) || !selected.Lights.Contains(mode)) return;
            string saved;
            if (settings.lightingByKeyboard.TryGetValue(selected.id, out saved) && saved == mode) return;
            try
            {
                baked.SetAmbient(mode, clock.Elapsed.TotalSeconds);
                settings.lightingByKeyboard[selected.id] = mode;
                Animate(true);
                UpdateControls();
                Save();
            }
            catch (Exception e) { Notify("灯光切换失败。" + Environment.NewLine + e.Message); }
        }

        internal void ChangeMode(bool useModel)
        {
            if (useModel == (viewSpec != null)) return;
            if (useModel ? availableViews.Length == 0 : !selected.Has2D) return;
            ChangeView(useModel ? "3d" : "2d", settings.fixedView);
        }

        internal void ChooseView(string view)
        {
            if (viewSpec == null || viewSpec.Id == view || Array.IndexOf(availableViews, view) < 0) return;
            ChangeView("3d", view);
        }

        private void ChangeView(string mode, string id)
        {
            CommitSize();
            try
            {
                var monitor = Screen.FromRectangle(Bounds);
                var spec = mode == "3d" ? ReadView(selected, availableViews, id) : null;
                ReplaceSurface(art, spec, monitor.WorkingArea, SelectedPercent, settings.clearGaps, activeEffect);
                if (selected.Has2D && availableViews.Length != 0) settings.displayMode = mode;
                settings.fixedView = id;
                Place(monitor);
                UpdateControls();
                Save();
            }
            catch (Exception e) { Notify("视角切换失败。" + Environment.NewLine + e.Message); }
        }

        internal void ToggleLocked() { moveItem.Checked = !moveItem.Checked; }

        private Size ViewSize(int width)
        {
            return new Size(width, viewSpec == null
                ? Math.Max(1, (int)Math.Round((double)width * art.Layout.height / art.Layout.width))
                : viewSpec.HeightFor(width));
        }

        private int SelectedPercent { get { return (int)Math.Round(settings.size * 100); } }

        private void AddSizeMenu()
        {
            string[] labels = { "小", "中", "大" };
            int[] presets = { Preferences.DefaultSizePercent, 30, 42 };
            for (int i = 0; i < presets.Length; i++)
            {
                int percent = presets[i];
                var entry = new ToolStripMenuItem(labels[i] + " · " + percent + "%") { Tag = percent };
                entry.Click += delegate { sizeSlider.Value = percent; CommitSize(); };
                sizes.DropDownItems.Add(entry);
            }
            sizes.DropDownItems.Add(new ToolStripSeparator());
            sizeSlider.AccessibleName = "键盘大小（当前屏幕工作区宽度百分比）";
            sizeSlider.Minimum = Preferences.MinSizePercent;
            sizeSlider.Maximum = Preferences.MaxSizePercent;
            sizeSlider.SmallChange = 1;
            sizeSlider.LargeChange = sizeSlider.TickFrequency = 5;
            sizeSlider.Width = menu.Font.Height * 14;
            sizeSlider.Value = SelectedPercent;
            sizes.DropDownItems.Add(new ToolStripControlHost(sizeSlider) { AutoSize = false, Size = sizeSlider.Size });
            sizes.DropDownOpened += delegate
            {
                sizeScreen = Screen.FromRectangle(Bounds);
                sizeOrigin = Location;
                sizeSlider.Focus();
            };
            sizes.DropDownClosed += delegate { CommitSize(); sizeScreen = null; };
            sizeSlider.ValueChanged += delegate { if (!syncingSize) PreviewSize(); };
            sizeSlider.MouseUp += delegate { CommitSize(); };
            sizeTimer.Tick += delegate { if (!sizeSlider.Capture) CommitSize(); };
            menu.Items.Add(sizes);
        }

        private void ShowSize(int percent, int pixels)
        {
            sizes.Text = "键盘大小 " + percent + "% · " + pixels + " px";
            foreach (ToolStripItem entry in sizes.DropDownItems)
                if (entry.Tag is int) ((ToolStripMenuItem)entry).Checked = (int)entry.Tag == percent;
            syncingSize = true;
            try { sizeSlider.Value = percent; }
            finally { syncingSize = false; }
        }

        private void PreviewSize()
        {
            sizeTimer.Stop();
            if (!sizePending) sizeRollback = Bounds;
            if (sizeScreen == null)
            {
                sizeScreen = Screen.FromRectangle(Bounds);
                sizeOrigin = Location;
            }
            sizePending = true;
            try
            {
                Rectangle area = sizeScreen.WorkingArea;
                int width = WidthFor(art, viewSpec, area, sizeSlider.Value);
                var size = ViewSize(width);
                Bounds = new Rectangle(Constrain(sizeOrigin, area, size.Width, size.Height), size);
                surface.Present(Handle, Location, size);
                ShowSize(sizeSlider.Value, width);
                sizeTimer.Start();
            }
            catch (Exception error) { RestoreSize(error); }
        }

        private void CommitSize()
        {
            if (!sizePending || resourcesDisposed) return;
            sizeTimer.Stop();
            WindowSurface next = null;
            try
            {
                if (surface.Width != Width)
                {
                    next = CreateSurface(art, viewSpec, Width, settings.clearGaps, activeEffect);
                    double now = clock.Elapsed.TotalMilliseconds;
                    for (int i = 0; i < keys.Length; i++)
                        next.SetFrame(i, keys[i].Frame(art.Layout.frames, now, activeEffect));
                    var baked = next as BakedSurface;
                    if (baked != null && baked.SupportsAmbient)
                        baked.SetAmbient(CurrentLight, now / 1000);
                    next.Present(Handle, Location);
                    var previous = surface; surface = next; next = null;
                    if (surface.Paws != null && surface.Paws.Moving) timer.Start();
                    previous.Dispose();
                }
                settings.size = sizeSlider.Value / 100.0;
                sizePending = false;
                if (!sizes.DropDown.Visible) sizeScreen = null;
                Save();
            }
            catch (Exception error) { RestoreSize(error); }
            finally { if (next != null) next.Dispose(); }
        }

        private void RestoreSize(Exception error)
        {
            sizeTimer.Stop();
            sizePending = false;
            sizeScreen = null;
            Bounds = sizeRollback;
            ShowSize(SelectedPercent, surface.Width);
            Animate(true);
            if (error != null) Notify("键盘大小调整失败。" + Environment.NewLine + error.Message);
        }

        private void AddBrightnessMenu()
        {
            var item = new ToolStripMenuItem("键盘亮度 " + settings.brightness + "%");
            var slider = new TrackBar {
                AccessibleName = "键盘亮度（百分比）",
                Minimum = Preferences.MinBrightness, Maximum = Preferences.MaxBrightness,
                TickFrequency = 25, SmallChange = 1, LargeChange = 10,
                Value = settings.brightness, Width = menu.Font.Height * 12
            };
            item.DropDownItems.Add(new ToolStripControlHost(slider) { AutoSize = false, Size = slider.Size });
            int savedValue = settings.brightness;
            Action saveChange = delegate
            {
                if (savedValue == settings.brightness) return;
                Save();
                savedValue = settings.brightness;
            };
            item.DropDownItems.Add("恢复 100%", null, delegate { slider.Value = Preferences.DefaultBrightness; saveChange(); });
            item.DropDownOpened += delegate { slider.Focus(); };
            slider.ValueChanged += delegate
            {
                settings.brightness = slider.Value;
                item.Text = "键盘亮度 " + slider.Value + "%";
                surface.Brightness = slider.Value;
                PresentCurrent();
            };
            slider.MouseUp += delegate { saveChange(); };
            item.DropDownClosed += delegate { saveChange(); };
            menu.Items.Add(item);
        }

        private int WidthFor(KeyboardArt model, BakedViewSpec spec, Rectangle area, int percent)
        {
            int width = Math.Min((int)((long)area.Width * percent / 100),
                (int)(area.Height * .85 * (spec == null ? (double)model.Layout.width / model.Layout.height : (double)spec.width / spec.height)));
            return Math.Max(1, Math.Min(area.Width, width));
        }

        private enum Corner { Keep, TopRight, BottomRight }

        private void MoveToCorner(Corner corner)
        {
            CommitSize();
            Place(Screen.FromPoint(Cursor.Position), corner);
            Save();
        }

        private void Place(Screen monitor, Corner corner = Corner.Keep)
        {
            Rectangle area = monitor.WorkingArea;
            int width = WidthFor(art, viewSpec, area, SelectedPercent);
            if (surface == null || surface.Width != width)
            {
                var next = CreateSurface(art, viewSpec, width, settings.clearGaps, activeEffect);
                var previous = surface; surface = next;
                if (previous != null) previous.Dispose();
            }
            Size size = ViewSize(width);
            Point position = Location;
            // Leave room for the floating lock and controls above the keys.
            if (corner == Corner.TopRight) position = new Point(area.Right - size.Width - 24, area.Top + 48);
            if (corner == Corner.BottomRight) position = new Point(area.Right - size.Width - 24, area.Bottom - size.Height - 24);
            Bounds = new Rectangle(Constrain(position, area, size.Width, size.Height), size);
            ShowSize(SelectedPercent, surface.Width);
            if (IsHandleCreated) Animate(true);
        }

        private void ChangeSelection(KeyboardPackage package, bool clear, string effect)
        {
            CommitSize();
            if (selected.id == package.id && settings.clearGaps == clear && settings.effect == effect) return;
            try
            {
                var monitor = Screen.FromRectangle(Bounds);
                ApplySelection(package, clear, effect, monitor);
                settings.effect = effect;
                Place(monitor);
                UpdateControls();
                Save();
            }
            catch (Exception e) { Notify("外观切换失败。" + Environment.NewLine + e.Message); }
        }

        private void FitCurrentScreen()
        {
            var monitor = Screen.FromRectangle(Bounds);
            try { Place(monitor); }
            catch (Exception error)
            {
                Location = Constrain(Location, monitor.WorkingArea, Width, Height);
                ShowSize(SelectedPercent, surface.Width);
                Notify(error.Message);
            }
        }

        internal static BakedViewSpec ReadView(KeyboardPackage package, string[] views, string requested)
        {
            if (views.Length == 0) return null;
            string id = Array.IndexOf(views, requested) >= 0 ? requested : views[0];
            var spec = BakedViewSpec.Read(Path.Combine(package.Folder, "baked", id), id);
            var pawViews = package.capabilities == null ? null : package.capabilities.pawViews;
            spec.SupportsPaws = pawViews != null && pawViews.Contains(id);
            spec.AllowAmbient = package.Lights.Contains(AmbientLights.Rainbow);
            spec.AllowRed = package.Lights.Contains(AmbientLights.Red);
            spec.AllowRipple = package.Lights.Contains(AmbientLights.Ripple);
            return spec;
        }

        private WindowSurface CreateSurface(KeyboardArt model, BakedViewSpec spec, int width, bool clear, string effect)
        {
            WindowSurface next = spec == null ? (WindowSurface)new KeyboardSurface(model, width, clear, effect)
                                              : new BakedSurface(model.Layout, spec, width, effect);
            next.Brightness = settings.brightness;
            if (settings.typingPaws && TypingPaws.Available(spec))
            {
                try { EnablePaws(next, spec); }
                catch (Exception error)
                {
                    // A damaged optional sprite must not prevent the 3D keyboard from starting.
                    if (tray.Visible) Notify("猫爪素材读取失败，已保留键盘显示。" + Environment.NewLine + error.Message);
                }
            }
            return next;
        }

        private void EnablePaws(WindowSurface target, BakedViewSpec spec)
        {
            var paws = new TypingPaws(spec,target.Width);
            double now = clock.Elapsed.TotalMilliseconds;
            foreach (var key in physical)
                if (key.Value.Held) paws.Input(key.Key, true, now);
            target.Paws = paws;
        }

        private void TogglePaws()
        {
            if (!TypingPaws.Available(viewSpec)) return;
            try
            {
                if (surface.Paws == null) EnablePaws(surface,viewSpec);
                else surface.Paws = null;
                settings.typingPaws = surface.Paws != null;
                Animate(true);
                UpdateControls();
                Save();
            }
            catch (Exception error) { Notify("猫爪切换失败。" + Environment.NewLine + error.Message); }
        }

        private void ReplaceSurface(KeyboardArt model, BakedViewSpec spec, Rectangle area, int percent, bool clear, string effect)
        {
            var next = CreateSurface(model, spec, WidthFor(model, spec, area, percent), clear, effect);
            var previous = surface;
            surface = next; viewSpec = spec;
            if (previous != null) previous.Dispose();
        }

        private void ApplySelection(KeyboardPackage package, bool clear, string effect, Screen monitor, bool reload = false)
        {
            bool changed = reload || selected == null || !String.Equals(selected.Folder, package.Folder, StringComparison.OrdinalIgnoreCase);
            var model = changed ? new KeyboardArt(package.Folder) : art;
            var views = package.Views;
            effect = package.EffectFor(effect);
            bool use3D = !package.Has2D || (settings.displayMode == "3d" && views.Length != 0);
            try
            {
                try
                {
                    var spec = use3D ? ReadView(package, views, settings.fixedView) : null;
                    ReplaceSurface(model, spec, monitor.WorkingArea, SelectedPercent, clear, effect);
                }
                catch (Exception)
                {
                    if (reload || !use3D || !package.Has2D) throw;
                    ReplaceSurface(model, null, monitor.WorkingArea, SelectedPercent, clear, effect);
                    if (tray.Visible) Notify("此键盘的固定视角资源无法读取，已显示 2D 配列。");
                }
            }
            catch (Exception)
            {
                if (changed) model.Dispose();
                throw;
            }
            if (changed)
            {
                availableViews = views;
                var nextKeys = new KeyTravel[model.Layout.keys.Length];
                for (int i = 0; i < nextKeys.Length; i++)
                {
                    string code = model.Layout.keys[i].code;
                    if (!physical.TryGetValue(code, out nextKeys[i]))
                        physical.Add(code, nextKeys[i] = new KeyTravel());
                }
                keys = nextKeys;
                if (art != null) art.Dispose();
            }
            art = model; selected = package;
            activeEffect = effect;
            settings.keyboard = package.id; settings.clearGaps = clear;
            clearGapItem.Checked = clear;
            MarkKeyboardPath(keyboards, package.id);
            Text = "键盘桌宠 · " + package.name;
            const string shortcut = " · 双击打开素材库";
            tray.Text = (Text.Length > 63 - shortcut.Length ? Text.Substring(0, 62 - shortcut.Length) + "…" : Text) + shortcut;
        }

        private static Point Constrain(Point p, Rectangle area, int width, int height)
        {
            return new Point(Math.Max(area.Left, Math.Min(area.Right - width, p.X)),
                Math.Max(area.Top, Math.Min(area.Bottom - height, p.Y)));
        }

        private void SetMovable(bool enable)
        {
            unlocked = enable;
            settings.unlocked = enable;
            if (!IsHandleCreated) return;
            int style = GetWindowLong(Handle, -20);
            SetWindowLong(Handle, -20, enable ? style & ~0x20 : style | 0x20);
            if (!enable) { dragging = false; Capture = false; }
            UpdateControls();
            Save();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!unlocked || e.Button != MouseButtons.Left) return;
            StartPositionDrag();
            Capture = true;
        }

        internal void StartPositionDrag()
        {
            if (!unlocked) return;
            var cursor = Cursor.Position;
            dragOffset = new Point(cursor.X - Left, cursor.Y - Top);
            dragging = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            UpdatePositionDrag();
        }

        internal void UpdatePositionDrag()
        {
            if (!dragging || !unlocked) return;
            var p = Cursor.Position;
            Location = new Point(p.X - dragOffset.X, p.Y - dragOffset.Y);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            FinishPositionDrag();
            Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (Capture) return;
            FinishPositionDrag();
        }

        internal void FinishPositionDrag()
        {
            if (!dragging) return;
            dragging = false;
            FitCurrentScreen();
            Save();
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            if (controlsBar != null && !controlsBar.IsDisposed) controlsBar.AnchorToPet();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (controlsBar != null && !controlsBar.IsDisposed) controlsBar.AnchorToPet();
        }

        private void Animate(bool force)
        {
            if (surface == null) return;
            double now = clock.Elapsed.TotalMilliseconds;
            bool changed = false, moving = false;
            bool flowing = false;
            var baked = surface as BakedSurface;
            if (!sessionLocked && !sleeping && baked != null && baked.SupportsAmbient)
            {
                string mode = CurrentLight;
                changed = baked.SetAmbient(mode, now / 1000);
                flowing = baked.LightMoving;
            }
            for (int i = 0; i < keys.Length; i++)
            {
                changed |= surface.SetFrame(i, keys[i].Frame(art.Layout.frames, now, activeEffect));
                moving |= keys[i].Moving(now, activeEffect);
            }
            if (surface.Paws != null)
            {
                changed |= surface.Paws.Update(now);
                moving |= surface.Paws.Moving;
            }
            if (force || changed) PresentCurrent();
            timer.Interval = moving ? 15 : 30;
            timer.Enabled = moving || flowing;
        }

        private void PresentCurrent()
        {
            if (sizePending) surface.Present(Handle, Location, Size);
            else surface.Present(Handle, Location);
        }

        private void ClearKeys()
        {
            foreach (var key in physical.Values) key.Clear();
            if (surface.Paws != null) surface.Paws.Clear();
            var baked = surface as BakedSurface;
            if (baked != null)
            {
                baked.ClearPulses();
                if (sleeping || sessionLocked) baked.SetAmbient(AmbientLights.Off,clock.Elapsed.TotalSeconds);
            }
            Animate(true);
        }

        private int FromGallery(string id, string view)
        {
            if (resourcesDisposed || selected == null || sleeping || sessionLocked) return 0;
            if (view == "active") return String.Equals(id, selected.id, StringComparison.OrdinalIgnoreCase) ? 1 : 2;
            string oldMode = settings.displayMode, oldView = settings.fixedView;
            try
            {
                var package = library.Scan().FirstOrDefault(p => String.Equals(p.id, id, StringComparison.OrdinalIgnoreCase));
                if (package == null || (view == "2d" ? !package.Has2D : !package.Views.Contains(view))) return 0;
                CommitSize();
                var monitor = Screen.FromRectangle(Bounds);
                settings.displayMode = view == "2d" ? "2d" : "3d";
                if (view != "2d") settings.fixedView = view;
                // A newly installed revision can have the same ID and folder.
                ApplySelection(package, settings.clearGaps, settings.effect, monitor, true);
                Place(monitor);
                UpdateControls();
                Save();
                return 1;
            }
            catch (Exception err)
            {
                settings.displayMode = oldMode; settings.fixedView = oldView;
                Notify("未能应用素材。" + Environment.NewLine + err.Message);
                return 0;
            }
        }

        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == GalleryLink.Message)
            {
                string id, view;
                m.Result = new IntPtr(GalleryLink.Read(m.LParam, out id, out view) ? FromGallery(id, view) : 0);
                return;
            }
            if (m.Msg == KeyboardHook.PhysicalKeyMessage)
            {
                if (!sessionLocked && !sleeping)
                {
                    int position = m.WParam.ToInt32();
                    string code = ScanCodes.ResolvePosition(position);
                    if (code != null)
                    {
                        KeyTravel key;
                        if (!physical.TryGetValue(code, out key)) physical.Add(code, key = new KeyTravel());
                        bool down = m.LParam != IntPtr.Zero;
                        double now = clock.Elapsed.TotalMilliseconds;
                        var baked = surface as BakedSurface;
                        if (down && !key.Held && baked != null && CurrentLight == AmbientLights.Ripple)
                            baked.TriggerLight(code,now/1000);
                        double approach = surface.Paws != null && key.Held != down
                            ? surface.Paws.Input(code,down,now) : 0;
                        key.Set(down, now, activeEffect, approach);
                        if (key.Moving(clock.Elapsed.TotalMilliseconds, activeEffect))
                        {
                            timer.Interval = 15;
                            timer.Start();
                        }
                    }
                }
                return;
            }
            if (m.Msg == 0x21 /* WM_MOUSEACTIVATE */) { m.Result = new IntPtr(3); return; }
            if (m.Msg == 0x02B1 /* WM_WTSSESSION_CHANGE */)
            {
                int evt = m.WParam.ToInt32();
                if (evt == 7 || evt == 8 || evt == 2 || evt == 4 || evt == 1 || evt == 3)
                {
                    sessionLocked = evt == 7 || evt == 2 || evt == 4;
                    ClearKeys();
                }
            }
            if (m.Msg == 0x0218 /* WM_POWERBROADCAST */)
            {
                int evt = m.WParam.ToInt32();
                if (evt == 4 || evt == 7 || evt == 18)
                {
                    sleeping = evt == 4;
                    ClearKeys();
                }
            }
            if (m.Msg == 0x007E /* WM_DISPLAYCHANGE */ && surface != null && IsHandleCreated)
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    if (sizePending) RestoreSize(null);
                    sizeScreen = null;
                    FitCurrentScreen();
                    Save();
                });
            base.WndProc(ref m);
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */ && controlsBar != null && !controlsBar.IsDisposed)
                controlsBar.AnchorToPet();
        }

        protected override void OnPaint(PaintEventArgs e) { }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CommitSize();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !resourcesDisposed)
            {
                if (IsHandleCreated) GalleryLink.Mark(Handle, false, false);
                resourcesDisposed = true;
                if (controlsBar != null) { controlsBar.Dispose(); controlsBar = null; }
                timer.Dispose();
                sizeTimer.Dispose();
                if (hook != null) { hook.Dispose(); hook = null; }
                if (sessionRegistered && IsHandleCreated)
                {
                    WTSUnRegisterSessionNotification(Handle);
                    sessionRegistered = false;
                }
                if (art != null) art.Dispose();
                tray.Visible = false;
                tray.Dispose();
                trayIcon.Dispose();
                menu.Dispose();
                if (surface != null) { surface.Dispose(); surface = null; }
            }
            base.Dispose(disposing);
        }

        private static Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            using (var red = new SolidBrush(Color.FromArgb(190, 39, 53)))
            using (var ivory = new SolidBrush(Color.FromArgb(241, 243, 232)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillRectangle(red, 1, 6, 30, 21);
                for (int row = 0; row < 2; row++)
                    for (int col = 0; col < 5; col++)
                        g.FillRectangle(ivory, 4 + col * 5, 9 + row * 5, 4, 4);
                g.FillRectangle(ivory, 8, 20, 16, 3);
                IntPtr nativeIcon = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(nativeIcon).Clone(); }
                finally { DestroyIcon(nativeIcon); }
            }
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr hwnd, int index, int val);
        [DllImport("wtsapi32.dll", SetLastError = true)] private static extern bool WTSRegisterSessionNotification(IntPtr hwnd, uint flags);
        [DllImport("wtsapi32.dll")] private static extern bool WTSUnRegisterSessionNotification(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    }

    internal static class Program
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();

        [STAThread]
        public static int Main(string[] args)
        {
            bool bakedTest = args.Length != 0 && args[0] == "--self-test-view";
            bool selfTest = bakedTest || (args.Length != 0 && (args[0] == "--self-test" || args[0] == "-selftest"));
            try
            {
                if (bakedTest) return TestBakedView(args);
                if (selfTest) return SelfTest(args);
                try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
                catch (EntryPointNotFoundException) { SetProcessDPIAware(); }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                bool first;
                using (var single = new Mutex(true, @"Local\Nut65DeskPet_2b3e145b", out first))
                {
                    if (!first) return 0;
                    string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeycapPet");
                    var library = new KeyboardLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "keyboards"), Path.Combine(data, "Keyboards"));
                    using (var form = new Pet(library, Path.Combine(data, "settings.json"))) Application.Run(form);
                }
                return 0;
            }
            catch (Exception e)
            {
                if (selfTest) Console.Error.WriteLine(e.ToString());
                else MessageBox.Show(e.Message, "键盘桌宠", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int TestBakedView(string[] args)
        {
            int width;
            if (args.Length < 5 || args.Length > 11 || Array.IndexOf(PetViews.Ids, args[2]) < 0 ||
                !Int32.TryParse(args[4], out width) || width < 32 || width > 4096)
                throw new ArgumentException("--self-test-view <keyboard-folder> <view> <output.png> <width> [effect] [brightness] [KeyA=6,Space=3|-] [off|rainbow|red|ripple] [seconds] [KeyA@0,Space@0.1]");
            string folder = Path.GetFullPath(args[1]);
            KeyboardPackage package = null;
            if (File.Exists(Path.Combine(folder, "keyboard.json")))
            {
                package = KeyboardLibrary.ReadPackage(folder);
                if (package == null) throw new InvalidDataException("No usable modes in keyboard package.");
            }
            if (package != null && !package.Views.Contains(args[2])) throw new ArgumentException("Unsupported package view.");
            string effect = args.Length > 5 ? args[5] : package == null ? "tone" : package.EffectFor("tone");
            if (Array.IndexOf(Effects.Ids, effect) < 0) throw new ArgumentException("Unknown effect.");
            if (package != null && !package.SupportedEffects.Contains(effect)) throw new ArgumentException("Unsupported package effect.");
            var spec = package == null ? BakedViewSpec.Read(Path.Combine(folder, "baked", args[2]), args[2]) :
                Pet.ReadView(package, package.Views, args[2]);
            using (var art = new KeyboardArt(folder))
            using (var frame = new BakedSurface(art.Layout, spec, width, effect))
            {
                frame.Brightness = args.Length > 6 ? Int32.Parse(args[6]) : 100;
                if (args.Length > 7 && args[7] != "-" && args[7].Length != 0)
                    foreach (string token in args[7].Split(','))
                    {
                        string[] pair = token.Split('=');
                        int index = Array.FindIndex(art.Layout.keys, k => k.code == pair[0]), level;
                        if (index < 0 || pair.Length != 2 || !Int32.TryParse(pair[1], out level) || level < 0 || level >= art.Layout.frames)
                            throw new ArgumentException("Invalid state: " + token);
                        frame.SetFrame(index, level);
                    }
                if (args.Length > 8)
                {
                    string mode = args[8];
                    if (!AmbientLights.IsKnown(mode) || !frame.SupportsLight(mode))
                        throw new ArgumentException("Unsupported lighting mode for this view: " + mode);
                    double seconds = args.Length > 9 ? Double.Parse(args[9], System.Globalization.CultureInfo.InvariantCulture) : 0;
                    if (seconds < 0 || Double.IsInfinity(seconds) || Double.IsNaN(seconds))
                        throw new ArgumentOutOfRangeException("seconds");
                    if (args.Length > 10)
                    {
                        if (mode != AmbientLights.Ripple) throw new ArgumentException("Pulse events require ripple mode.");
                        foreach (string token in args[10].Split(','))
                        {
                            var pair = token.Split('@');
                            double time;
                            if (pair.Length != 2 || !Double.TryParse(pair[1],System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture,out time) || Double.IsNaN(time) ||
                                time < 0 || time > seconds || !frame.TriggerLight(pair[0],time))
                                throw new ArgumentException("Invalid press event: " + token);
                        }
                    }
                    frame.SetAmbient(mode, seconds);
                }
                frame.Save(args[3]);
            }
            return 0;
        }

        private static int SelfTest(string[] args)
        {
            if (ScanCodes.Resolve(0x1C, false) != "Enter" || ScanCodes.Resolve(0x1C, true) != "NumpadEnter" ||
                ScanCodes.Resolve(0x48, false) != "Numpad8" || ScanCodes.Resolve(0x48, true) != "ArrowUp" ||
                ScanCodes.Resolve(0x36, false) != "ShiftRight" || ScanCodes.Resolve(0x1D, true) != "ControlRight" ||
                ScanCodes.Resolve(0x44, false) != "F10" || ScanCodes.Resolve(0x2C, false) != "KeyZ" ||
                ScanCodes.ResolvePosition(0x64) != "F13" || ScanCodes.ResolvePosition(0x65) != "F14" ||
                ScanCodes.ResolvePosition(0x66) != "F15" || ScanCodes.ResolvePosition(0x67) != "F16" ||
                ScanCodes.ResolvePosition(0x165) != null || ScanCodes.ResolvePosition(ScanCodes.PausePosition) != "Pause" ||
                ScanCodes.ResolvePosition(0x45) != "NumLock" || ScanCodes.ResolvePosition(0x145) != "NumLock" ||
                ScanCodes.ResolvePosition(0x135) != "NumpadDivide" || ScanCodes.ResolvePosition(0x137) != "PrintScreen" ||
                ScanCodes.ResolvePosition(0x4E) != "NumpadAdd" || ScanCodes.ResolvePosition(0x53) != "NumpadDecimal")
                throw new InvalidOperationException("Scan-code mapping test failed.");
            var travel = new KeyTravel();
            travel.Set(true, 0); travel.Set(false, 4);
            if (travel.Frame(7, 48) != 6 || travel.Frame(7, 200) != 0 || travel.Moving(200))
                throw new InvalidOperationException("Short-tap travel test failed.");
            travel.Set(true, 300);
            if (travel.Frame(7, 1000) != 6 || travel.Moving(1000))
                throw new InvalidOperationException("Held-key travel test failed.");
            travel.Set(false, 1000);
            if (travel.Frame(7, 1000) != 6 || travel.Frame(7, 1050) >= 6 || travel.Frame(7, 1090) != 0)
                throw new InvalidOperationException("Key release test failed.");
            string folder = args.Length >= 2 ? Path.GetFullPath(args[1]) :
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "keyboards");
            KeyboardPackage package = null;
            if (!File.Exists(Path.Combine(folder, "layout.json")))
            {
                if (Directory.Exists(Path.Combine(folder, "keyboards"))) folder = Path.Combine(folder, "keyboards");
                var packs = new KeyboardLibrary(folder, null).Scan();
                var pick = packs.Find(k => k.id == "mint68") ?? packs.FirstOrDefault();
                if (pick == null) throw new InvalidDataException("No usable keyboard packages.");
                folder = pick.Folder;
                package = pick;
            }
            else if (File.Exists(Path.Combine(folder, "keyboard.json")))
            {
                package = KeyboardLibrary.ReadPackage(folder);
                if (package == null) throw new InvalidDataException("No usable modes in keyboard package.");
            }
            string effect = args.Length >= 4 ? args[3] : package == null ? "tone" : package.EffectFor("tone");
            if (package != null && !package.SupportedEffects.Contains(effect))
                throw new ArgumentException("Unsupported package effect.");
            bool clear = args.Length < 5 || args[4] != "dark";
            string renderer = args.Length >= 6 && args[5] == "png" ? "" : null;
            using (var model = new KeyboardArt(folder, renderer))
            using (var surface = package != null && !package.Has2D
                ? (WindowSurface)new BakedSurface(model.Layout, Pet.ReadView(package, package.Views, "top"), 900, effect)
                : new KeyboardSurface(model, Math.Min(900, model.Layout.width), clear, effect))
            {
                for (int i = 0; i < model.Layout.keys.Length; i++)
                {
                    string code = model.Layout.keys[i].code;
                    if (code == "KeyA" || code == "Space" || code == "Enter")
                        surface.SetFrame(i, model.Layout.frames - 1);
                }
                if (args.Length >= 3) surface.Save(args[2]);
            }
            return 0;
        }
    }
}
