using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Ink;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyTitle("SeriPen")]
[assembly: System.Reflection.AssemblyProduct("SeriPen")]
[assembly: System.Reflection.AssemblyDescription("Windows screen annotation with pen and mouse input")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace SeriPen
{
    internal sealed class Preferences
    {
        private sealed class InkOptions
        {
            internal Color Color;
            internal double Size;

            internal InkOptions(Color color, double size)
            {
                Color = color;
                Size = size;
            }
        }

        internal static readonly string[] Tools = { "Pen", "Highlighter", "Eraser" };
        internal static readonly Color[] Palette = { Color.FromRgb(255, 77, 105), Colors.Yellow,
            Color.FromRgb(39, 199, 121), Color.FromRgb(35, 143, 255), Colors.White, Colors.Black };
        internal static readonly string[] ColorNames = { "Red", "Yellow", "Green", "Blue", "White", "Black" };
        private readonly InkOptions pen = new InkOptions(Colors.Black, 5);
        private readonly InkOptions highlighter = new InkOptions(Colors.Yellow, 15);
        private InkOptions CurrentInk { get { return Mode == 1 ? highlighter : pen; } }
        internal bool HasInkTool { get { return Mode != 2; } }
        internal Color Color
        {
            get { return CurrentInk.Color; }
            set { if (HasInkTool) CurrentInk.Color = value; }
        }
        internal double Size
        {
            get { return CurrentInk.Size; }
            set { if (HasInkTool) CurrentInk.Size = value; }
        }
        internal bool Pressure = true;
        internal int Mode;
        internal int Shortcut;
        internal int QuickModifier;

        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SeriPen", "settings.txt");

        internal static Preferences Load(string path = null)
        {
            var settings = new Preferences();
            if (path == null)
            {
                path = FilePath;
                if (!File.Exists(path))
                {
                    // Import preferences from the earlier app name on first launch.
                    path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "EkranaYaz", "settings.txt");
                }
            }
            try
            {
                string[] lines = File.ReadAllLines(path);
                int mode, shortcut;
                bool pressure;
                if (lines.Length < 5) return settings;
                if (bool.TryParse(lines[2], out pressure)) settings.Pressure = pressure;
                if (int.TryParse(lines[3], out mode) && mode >= 0 && mode <= 2) settings.Mode = mode;
                if (int.TryParse(lines[4], out shortcut) && shortcut >= 0 && shortcut < PenApp.Shortcuts.Length)
                    settings.Shortcut = shortcut;
                if (lines.Length >= 6 && int.TryParse(lines[5], out shortcut) &&
                    shortcut >= 0 && shortcut < PenApp.QuickModifiers.Length) settings.QuickModifier = shortcut;
                if (lines.Length >= 8)
                {
                    ReadInk(settings.pen, lines[0], lines[1], false);
                    ReadInk(settings.highlighter, lines[6], lines[7], false);
                }
                else
                {
                    ReadInk(settings.CurrentInk, lines[0], lines[1], true);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return settings;
        }

        private static void ReadInk(InkOptions ink, string value, string width, bool legacy)
        {
            try
            {
                object parsed = ColorConverter.ConvertFromString(value);
                if (parsed is Color)
                {
                    var color = (Color)parsed;
                    if (!legacy || color != Palette[0]) ink.Color = color;
                }
            }
            catch (FormatException) { }
            catch (NotSupportedException) { }
            double size;
            if (double.TryParse(width, NumberStyles.Float, CultureInfo.InvariantCulture, out size) &&
                size >= 1 && size <= 40 && (!legacy || size != 5)) ink.Size = size;
        }

        internal void Save(string path = null)
        {
            path = path ?? FilePath;
            string temporary = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllLines(temporary, new[] { pen.Color.ToString(), pen.Size.ToString(CultureInfo.InvariantCulture),
                    Pressure.ToString(), Mode.ToString(), Shortcut.ToString(), QuickModifier.ToString(),
                    highlighter.Color.ToString(), highlighter.Size.ToString(CultureInfo.InvariantCulture) });
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed class PenApp : Application
    {
        private const uint CtrlAlt = 0x4003;
        private const int FirstToolHotkey = 10, UndoHotkey = 30;
        private static readonly uint[] QuickKeys = { 0x31, 0x32, 0x33, 0x57 };
        private static readonly string[] QuickKeyNames = { "1", "2", "3", "W" };
        internal static readonly string[] QuickModifiers = { "Ctrl + Alt", "Ctrl + Shift", "Alt + Shift" };
        private static readonly uint[] QuickModifierFlags = { CtrlAlt, 0x4006, 0x4005 };
        internal static readonly string[] Shortcuts = { "Ctrl + Alt + P", "Ctrl + Alt + F8", "Ctrl + Alt + F10" };
        private static readonly uint[] ShortcutKeys = { 0x50, 0x77, 0x79 };
        private readonly Dictionary<string, InkOverlay> overlays = new Dictionary<string, InkOverlay>();
        private readonly HashSet<string> connected = new HashSet<string>();
        private readonly Stack<Action> history = new Stack<Action>();
        private readonly Preferences preferences = Preferences.Load();
        private readonly HashSet<int> quickHotkeys = new HashSet<int>();
        private readonly DispatcherTimer saveTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
        private LauncherWindow menu;
        private SettingsWindow settings;
        private QuickWheel wheel;
        private Forms.NotifyIcon tray;
        private Forms.ToolStripMenuItem trayToggle;
        private HwndSource messages;
        private int registered = -1;
        private bool drawing;
        private bool undoRegistered, replayingInk;

        [STAThread]
        private static void Main()
        {
            using (var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\SeriPen.Reopen.v1"))
            using (var instance = new Mutex(false, @"Local\SeriPen.Instance.v1"))
            {
                try
                {
                    if (!instance.WaitOne(0))
                    {
                        reopen.Set();
                        return;
                    }
                }
                catch (AbandonedMutexException) { }

                var app = new PenApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var listener = ThreadPool.RegisterWaitForSingleObject(reopen, delegate
                {
                    app.Dispatcher.BeginInvoke(new Action(app.ShowMenu));
                }, null, Timeout.Infinite, false);
                try { app.Run(); }
                finally
                {
                    listener.Unregister(null);
                    instance.ReleaseMutex();
                }
            }
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            saveTimer.Tick += delegate
            {
                saveTimer.Stop();
                preferences.Save();
            };
            messages = new HwndSource(new HwndSourceParameters("SeriPen shortcuts")
            {
                ParentWindow = new IntPtr(-3)
            });
            messages.AddHook(HandleMessage);
            int preferred = preferences.Shortcut;
            RegisterShortcut(preferred);
            for (int index = 0; registered < 0 && index < Shortcuts.Length; index++)
                if (index != preferred) RegisterShortcut(index);
            RegisterQuickShortcuts(preferences.QuickModifier, true);

            menu = new LauncherWindow(this);
            menu.Closing += HideMenu;
            MainWindow = menu;
            var trayMenu = new Forms.ContextMenuStrip();
            trayToggle = trayMenu.Items.Add("Start drawing", null, delegate { ToggleDrawing(); }) as Forms.ToolStripMenuItem;
            trayMenu.Items.Add("Open menu", null, delegate { ShowMenu(); });
            trayMenu.Items.Add("Settings", null, delegate { OpenSettings(); });
            trayMenu.Items.Add("Quick wheel", null, delegate { ToggleWheel(); });
            trayMenu.Items.Add("Undo last stroke", null, delegate { Undo(); });
            trayMenu.Items.Add("Clear ink", null, delegate { Clear(); });
            trayMenu.Items.Add("Exit", null, delegate { Shutdown(); });
            tray = new Forms.NotifyIcon
            {
                Icon = System.Drawing.SystemIcons.Information,
                Text = "SeriPen",
                ContextMenuStrip = trayMenu,
                Visible = true
            };
            tray.DoubleClick += delegate { ShowMenu(); };
            RefreshOverlays();
            SystemEvents.DisplaySettingsChanged += DisplaysChanged;
            ShowMenu();
        }

        internal bool RegisterShortcut(int index)
        {
            if (registered == index) return true;
            if (!Native.RegisterHotKey(messages.Handle, index + 1, CtrlAlt, ShortcutKeys[index]))
                return false;
            if (registered >= 0) Native.UnregisterHotKey(messages.Handle, registered + 1);
            registered = preferences.Shortcut = index;
            if (menu != null) menu.UpdateShortcut(index);
            ScheduleSave();
            return true;
        }

        internal int RegisteredShortcut { get { return registered; } }

        internal bool RegisterQuickShortcuts(int modifier, bool allowPartial = false)
        {
            if (!allowPartial && modifier == preferences.QuickModifier) return true;
            var acquired = new List<int>();
            int firstId = FirstToolHotkey + modifier * QuickKeys.Length;
            for (int index = 0; index < QuickKeys.Length; index++)
            {
                int id = firstId + index;
                if (Native.RegisterHotKey(messages.Handle, id, QuickModifierFlags[modifier], QuickKeys[index]))
                    acquired.Add(id);
            }
            if (!allowPartial && acquired.Count != QuickKeys.Length)
            {
                foreach (int id in acquired) Native.UnregisterHotKey(messages.Handle, id);
                return false;
            }
            foreach (int id in quickHotkeys) Native.UnregisterHotKey(messages.Handle, id);
            quickHotkeys.Clear();
            foreach (int id in acquired) quickHotkeys.Add(id);
            preferences.QuickModifier = modifier;
            ScheduleSave();
            return true;
        }

        internal string QuickShortcutStatus()
        {
            var unavailable = new List<string>();
            int firstId = FirstToolHotkey + preferences.QuickModifier * QuickKeys.Length;
            for (int index = 0; index < QuickKeys.Length; index++)
                if (!quickHotkeys.Contains(firstId + index)) unavailable.Add(QuickKeyNames[index]);
            return unavailable.Count == 0 ? string.Empty :
                "Unavailable shortcuts: " + string.Join(", ", unavailable) + ".";
        }

        internal void SelectTool(int mode)
        {
            preferences.Mode = mode;
            UpdatePen();
        }

        internal void UpdatePen()
        {
            foreach (var overlay in overlays.Values) overlay.Apply(preferences);
            if (settings != null) settings.SyncPen();
            if (wheel != null) wheel.SyncPen();
            ScheduleSave();
        }

        private void ScheduleSave()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        internal void ToggleWheel()
        {
            ToggleWheel(0);
        }

        private void ToggleWheel(int virtualKey)
        {
            if (wheel == null) wheel = new QuickWheel(this, preferences);
            if (wheel.IsOpen) wheel.Dismiss();
            else wheel.OpenAtCursor(virtualKey);
        }

        internal void ToggleDrawing()
        {
            if (wheel != null) wheel.Dismiss();
            drawing = !drawing;
            if (drawing)
                undoRegistered = Native.RegisterHotKey(messages.Handle, UndoHotkey, 0x4002, 0x5A);
            else if (undoRegistered)
            {
                Native.UnregisterHotKey(messages.Handle, UndoHotkey);
                undoRegistered = false;
            }
            if (drawing && registered >= 0)
            {
                menu.Hide();
                if (settings != null) settings.Hide();
            }
            foreach (var entry in overlays)
                if (connected.Contains(entry.Key)) entry.Value.SetDrawing(drawing);
            if (drawing && registered < 0) ShowMenu();
            trayToggle.Text = drawing ? "Stop drawing" : "Start drawing";
            tray.Text = drawing ? "SeriPen • Drawing" : "SeriPen";
            menu.UpdateDrawing(drawing);
        }

        internal void Undo()
        {
            if (history.Count == 0) return;
            WithoutHistory(history.Pop());
        }

        internal void Clear()
        {
            var snapshots = new Dictionary<StrokeCollection, StrokeCollection>();
            foreach (var overlay in overlays.Values)
            {
                var strokes = overlay.Canvas.Strokes;
                if (strokes.Count > 0) snapshots.Add(strokes, new StrokeCollection(strokes));
            }
            if (snapshots.Count == 0) return;
            WithoutHistory(delegate { foreach (var strokes in snapshots.Keys) strokes.Clear(); });
            history.Push(delegate
            {
                foreach (var snapshot in snapshots) snapshot.Key.Add(snapshot.Value);
            });
        }

        private void WithoutHistory(Action action)
        {
            replayingInk = true;
            try { action(); }
            finally { replayingInk = false; }
        }

        internal void OpenSettings()
        {
            if (wheel != null) wheel.Dismiss();
            if (settings == null)
            {
                settings = new SettingsWindow(this, preferences);
                settings.Closed += delegate { settings = null; };
            }
            ShowAboveOverlay(settings);
        }

        private void ShowMenu()
        {
            if (menu == null) return;
            if (wheel != null) wheel.Dismiss();
            ShowAboveOverlay(menu);
        }

        private static void ShowAboveOverlay(Window window)
        {
            window.Show();
            Native.SetWindowPos(new WindowInteropHelper(window).Handle, Native.Topmost, 0, 0, 0, 0,
                Native.KeepPosition | Native.KeepSize | Native.PositionWithoutActivation);
            window.Activate();
        }

        private void HideMenu(object sender, CancelEventArgs e)
        {
            e.Cancel = true;
            if (drawing && registered < 0) ToggleDrawing();
            menu.Hide();
        }

        private void DisplaysChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RefreshOverlays));
        }

        private void RefreshOverlays()
        {
            connected.Clear();
            foreach (var screen in Forms.Screen.AllScreens)
            {
                string name = screen.DeviceName;
                connected.Add(name);
                InkOverlay overlay;
                if (!overlays.TryGetValue(name, out overlay))
                {
                    overlay = new InkOverlay(screen);
                    var canvas = overlay.Canvas;
                    canvas.Strokes.StrokesChanged += delegate(object sender, StrokeCollectionChangedEventArgs e)
                    {
                        if (replayingInk) return;
                        history.Push(delegate
                        {
                            canvas.Strokes.Remove(e.Added);
                            canvas.Strokes.Add(e.Removed);
                        });
                    };
                    overlay.Apply(preferences);
                    overlays.Add(name, overlay);
                }
                overlay.Position(screen);
                overlay.SetDrawing(drawing);
            }
            foreach (var entry in overlays)
                if (!connected.Contains(entry.Key)) entry.Value.SetDrawing(false);
        }

        private IntPtr HandleMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != Native.Hotkey) return IntPtr.Zero;
            int id = wParam.ToInt32();
            if (registered >= 0 && id == registered + 1) ToggleDrawing();
            else if (id == UndoHotkey && undoRegistered) Undo();
            else if (!quickHotkeys.Contains(id)) return IntPtr.Zero;
            else
            {
                int action = (id - FirstToolHotkey) % QuickKeys.Length;
                if (action == QuickKeys.Length - 1) ToggleWheel((int)QuickKeys[action]);
                else SelectTool(action);
            }
            handled = true;
            return IntPtr.Zero;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            saveTimer.Stop();
            SystemEvents.DisplaySettingsChanged -= DisplaysChanged;
            if (tray != null)
            {
                tray.Visible = false;
                tray.ContextMenuStrip.Dispose();
                tray.Dispose();
            }
            if (messages != null)
            {
                if (registered >= 0) Native.UnregisterHotKey(messages.Handle, registered + 1);
                if (undoRegistered) Native.UnregisterHotKey(messages.Handle, UndoHotkey);
                foreach (int id in quickHotkeys) Native.UnregisterHotKey(messages.Handle, id);
                messages.Dispose();
            }
            preferences.Save();
            base.OnExit(e);
        }
    }
}
