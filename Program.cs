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
        private const int WheelSettingsOffset = 8 + (int)ShortcutAction.Redo;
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
        internal readonly ShortcutBinding[] Shortcuts = new ShortcutBinding[ShortcutBinding.ActionNames.Length];
        internal readonly Color[] WheelPalette = (Color[])Palette.Clone();
        internal int WheelScale = 100, FadeIn = 90, FadeOut = 120, SizeDeadZone = 10, SizeStepDistance = 7;

        internal Preferences()
        {
            for (int index = 0; index < Shortcuts.Length; index++)
                Shortcuts[index] = ShortcutBinding.Default((ShortcutAction)index);
        }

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
                int mode;
                bool pressure;
                if (lines.Length < 5) return settings;
                if (bool.TryParse(lines[2], out pressure)) settings.Pressure = pressure;
                if (int.TryParse(lines[3], out mode) && mode >= 0 && mode <= 2) settings.Mode = mode;
                settings.ReadShortcuts(lines);
                if (lines.Length >= 8)
                {
                    ReadInk(settings.pen, lines[0], lines[1], false);
                    ReadInk(settings.highlighter, lines[6], lines[7], false);
                }
                else
                {
                    ReadInk(settings.CurrentInk, lines[0], lines[1], true);
                }
                settings.ReadWheel(lines);
                settings.ReadRedoShortcut(lines);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return settings;
        }

        private void ReadShortcuts(string[] lines)
        {
            uint[] legacyDrawingKeys = { 0x50, 0x77, 0x79 };
            uint[] legacyModifiers = { 3, 6, 5 };
            int draw = ReadNumber(lines, 4, 0, 2, 0);
            uint quick = legacyModifiers[ReadNumber(lines, 5, 0, 2, 0)];
            Shortcuts[(int)ShortcutAction.Drawing] = new ShortcutBinding(3, legacyDrawingKeys[draw]);
            for (int index = (int)ShortcutAction.Wheel; index <= (int)ShortcutAction.Eraser; index++)
                Shortcuts[index] = new ShortcutBinding(quick, Shortcuts[index].Key);
            for (int index = 0; index < (int)ShortcutAction.Redo; index++)
            {
                ShortcutBinding binding;
                if (lines.Length > 8 + index && ShortcutBinding.TryParse(lines[8 + index], out binding))
                    Shortcuts[index] = binding;
            }
        }

        private void ReadWheel(string[] lines)
        {
            int offset = WheelSettingsOffset;
            WheelScale = ReadNumber(lines, offset, 75, 140, WheelScale);
            FadeIn = ReadNumber(lines, offset + 1, 0, 300, FadeIn);
            FadeOut = ReadNumber(lines, offset + 2, 0, 300, FadeOut);
            SizeDeadZone = ReadNumber(lines, offset + 3, 0, 25, SizeDeadZone);
            SizeStepDistance = ReadNumber(lines, offset + 4, 3, 18, SizeStepDistance);
            for (int index = 0; index < WheelPalette.Length && offset + 5 + index < lines.Length; index++)
                WheelPalette[index] = ReadColor(lines[offset + 5 + index], Palette[index]);
        }

        private void ReadRedoShortcut(string[] lines)
        {
            int offset = WheelSettingsOffset + 5 + WheelPalette.Length;
            int redo = (int)ShortcutAction.Redo;
            ShortcutBinding binding;
            if (offset < lines.Length && ShortcutBinding.TryParse(lines[offset], out binding))
            {
                Shortcuts[redo] = binding;
                return;
            }
            for (int index = 0; index < redo; index++)
                if (Shortcuts[index].Matches(Shortcuts[redo]))
                {
                    Shortcuts[redo] = default(ShortcutBinding);
                    return;
                }
        }

        private static int ReadNumber(string[] lines, int index, int min, int max, int fallback)
        {
            int value;
            return index < lines.Length && int.TryParse(lines[index], out value) &&
                value >= min && value <= max ? value : fallback;
        }

        private static Color ReadColor(string text, Color fallback)
        {
            try
            {
                object parsed = ColorConverter.ConvertFromString(text);
                if (parsed is Color) return (Color)parsed;
            }
            catch (FormatException) { }
            catch (NotSupportedException) { }
            return fallback;
        }

        private static void ReadInk(InkOptions ink, string value, string width, bool legacy)
        {
            var color = ReadColor(value, ink.Color);
            if (!legacy || color != Palette[0]) ink.Color = color;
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
                var lines = new List<string> { pen.Color.ToString(), pen.Size.ToString(CultureInfo.InvariantCulture),
                    Pressure.ToString(), Mode.ToString(), "0", "0",
                    highlighter.Color.ToString(), highlighter.Size.ToString(CultureInfo.InvariantCulture) };
                for (int index = 0; index < (int)ShortcutAction.Redo; index++)
                    lines.Add(Shortcuts[index].Serialize());
                lines.AddRange(new[] { WheelScale.ToString(), FadeIn.ToString(), FadeOut.ToString(),
                    SizeDeadZone.ToString(), SizeStepDistance.ToString() });
                foreach (var color in WheelPalette) lines.Add(color.ToString());
                lines.Add(Shortcuts[(int)ShortcutAction.Redo].Serialize());
                File.WriteAllLines(temporary, lines);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal sealed class PenApp : Application
    {
        private readonly Dictionary<string, InkOverlay> overlays = new Dictionary<string, InkOverlay>();
        private readonly HashSet<string> connected = new HashSet<string>();
        private readonly Stack<Action<bool>> history = new Stack<Action<bool>>();
        private readonly Stack<Action<bool>> redoHistory = new Stack<Action<bool>>();
        private readonly Preferences preferences = Preferences.Load();
        private readonly Dictionary<ShortcutAction, int> activeShortcuts = new Dictionary<ShortcutAction, int>();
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
        private bool drawing;
        private bool replayingInk;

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
            for (int index = 0; index < preferences.Shortcuts.Length; index++)
                if (!RequiresDrawing((ShortcutAction)index))
                    StartShortcut((ShortcutAction)index, preferences.Shortcuts[index]);

            menu = new LauncherWindow(this);
            menu.Closing += HideMenu;
            MainWindow = menu;
            var trayMenu = new Forms.ContextMenuStrip();
            trayToggle = trayMenu.Items.Add("Start drawing", null, delegate { ToggleDrawing(); }) as Forms.ToolStripMenuItem;
            trayMenu.Items.Add("Open menu", null, delegate { ShowMenu(); });
            trayMenu.Items.Add("Settings", null, delegate { OpenSettings(); });
            trayMenu.Items.Add("Quick wheel", null, delegate { ToggleWheel(); });
            trayMenu.Items.Add("Undo ink", null, delegate { Undo(); });
            trayMenu.Items.Add("Redo ink", null, delegate { Redo(); });
            trayMenu.Items.Add("Clear all", null, delegate { Clear(); });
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

        internal bool IsShortcutActive(ShortcutAction action)
        {
            return activeShortcuts.ContainsKey(action);
        }

        internal string ShortcutLabel(ShortcutAction action)
        {
            var binding = preferences.Shortcuts[(int)action];
            if (!binding.Enabled) return "Disabled";
            if (!IsShortcutActive(action) && (!RequiresDrawing(action) || drawing)) return "Unavailable";
            return binding.ToString();
        }

        internal string SetShortcut(ShortcutAction action, ShortcutBinding binding)
        {
            int index = (int)action;
            for (int other = 0; other < preferences.Shortcuts.Length; other++)
                if (binding.Enabled && other != index && preferences.Shortcuts[other].Matches(binding))
                    return "That shortcut is assigned to " + ShortcutBinding.ActionNames[other] + ".";
            if (binding.Enabled && preferences.Shortcuts[index].Matches(binding) && IsShortcutActive(action))
                return null;

            int newId = 0;
            if (binding.Enabled)
            {
                newId = NextShortcutId(action);
                if (!Native.RegisterHotKey(messages.Handle, newId, binding.Modifiers | 0x4000, binding.Key))
                    return "Windows could not register that shortcut. It may be reserved or already in use.";
            }

            StopShortcut(action);
            if (newId != 0)
            {
                if (RequiresDrawing(action) && !drawing) Native.UnregisterHotKey(messages.Handle, newId);
                else activeShortcuts.Add(action, newId);
            }
            preferences.Shortcuts[index] = binding;
            menu.UpdateShortcut();
            if (action == ShortcutAction.Drawing && drawing && !binding.Enabled)
            {
                ShowAboveOverlay(menu);
                if (settings != null && settings.IsVisible) ShowAboveOverlay(settings);
            }
            if (wheel != null) wheel.SyncPen();
            ScheduleSave();
            return null;
        }

        private int NextShortcutId(ShortcutAction action)
        {
            int first = (int)action + 1;
            int current;
            return activeShortcuts.TryGetValue(action, out current) && current == first
                ? first + preferences.Shortcuts.Length : first;
        }

        private void StartShortcut(ShortcutAction action, ShortcutBinding binding)
        {
            if (!binding.Enabled) return;
            int id = NextShortcutId(action);
            if (Native.RegisterHotKey(messages.Handle, id, binding.Modifiers | 0x4000, binding.Key))
                activeShortcuts.Add(action, id);
        }

        private void StopShortcut(ShortcutAction action)
        {
            int id;
            if (!activeShortcuts.TryGetValue(action, out id)) return;
            Native.UnregisterHotKey(messages.Handle, id);
            activeShortcuts.Remove(action);
        }

        private static bool RequiresDrawing(ShortcutAction action)
        {
            return action == ShortcutAction.Undo || action == ShortcutAction.Redo;
        }

        internal void SelectTool(int mode)
        {
            preferences.Mode = mode;
            UpdatePen(true);
        }

        internal void UpdatePen(bool reselectTool = false)
        {
            foreach (var overlay in overlays.Values) overlay.Apply(preferences, reselectTool);
            if (settings != null) settings.SyncPen();
            if (wheel != null) wheel.SyncPen();
            ScheduleSave();
        }

        private void ScheduleSave()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        internal void UpdateWheelSettings()
        {
            if (wheel != null) wheel.SyncPen();
            ScheduleSave();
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
            {
                StartShortcut(ShortcutAction.Undo, preferences.Shortcuts[(int)ShortcutAction.Undo]);
                StartShortcut(ShortcutAction.Redo, preferences.Shortcuts[(int)ShortcutAction.Redo]);
            }
            else
            {
                StopShortcut(ShortcutAction.Undo);
                StopShortcut(ShortcutAction.Redo);
            }
            if (settings != null) settings.SyncShortcuts();
            if (drawing && IsShortcutActive(ShortcutAction.Drawing))
            {
                menu.Hide();
                if (settings != null) settings.Hide();
            }
            foreach (var entry in overlays)
                if (connected.Contains(entry.Key)) entry.Value.SetDrawing(drawing);
            if (drawing && !IsShortcutActive(ShortcutAction.Drawing)) ShowMenu();
            trayToggle.Text = drawing ? "Stop drawing" : "Start drawing";
            tray.Text = drawing ? "SeriPen • Drawing" : "SeriPen";
            menu.UpdateDrawing(drawing);
        }

        internal void Undo()
        {
            Replay(history, redoHistory, false);
        }

        internal void Redo()
        {
            Replay(redoHistory, history, true);
        }

        private void Replay(Stack<Action<bool>> source, Stack<Action<bool>> destination, bool forward)
        {
            if (source.Count == 0) return;
            var change = source.Peek();
            WithoutHistory(delegate { change(forward); });
            destination.Push(source.Pop());
        }

        private void RecordChange(Action<bool> change)
        {
            history.Push(change);
            redoHistory.Clear();
        }

        internal void Clear()
        {
            if (wheel != null) wheel.Dismiss();
            var snapshots = new Dictionary<StrokeCollection, StrokeCollection>();
            foreach (var overlay in overlays.Values)
            {
                var strokes = overlay.Canvas.Strokes;
                if (strokes.Count > 0) snapshots.Add(strokes, new StrokeCollection(strokes));
            }
            if (snapshots.Count == 0) return;
            WithoutHistory(delegate { foreach (var strokes in snapshots.Keys) strokes.Clear(); });
            RecordChange(delegate(bool forward)
            {
                foreach (var snapshot in snapshots)
                {
                    if (forward) snapshot.Key.Remove(snapshot.Value);
                    else snapshot.Key.Add(snapshot.Value);
                }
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
            if (drawing && !IsShortcutActive(ShortcutAction.Drawing)) ToggleDrawing();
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
                        RecordChange(delegate(bool forward)
                        {
                            canvas.Strokes.Remove(forward ? e.Removed : e.Added);
                            canvas.Strokes.Add(forward ? e.Added : e.Removed);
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
            ShortcutAction? action = null;
            foreach (var pair in activeShortcuts)
            {
                if (pair.Value != id) continue;
                action = pair.Key;
                break;
            }
            if (!action.HasValue) return IntPtr.Zero;
            handled = true;
            switch (action.Value)
            {
                case ShortcutAction.Drawing: ToggleDrawing(); break;
                case ShortcutAction.Wheel: ToggleWheel((int)preferences.Shortcuts[(int)ShortcutAction.Wheel].Key); break;
                case ShortcutAction.Pen: SelectTool(0); break;
                case ShortcutAction.Highlighter: SelectTool(1); break;
                case ShortcutAction.Eraser: SelectTool(2); break;
                case ShortcutAction.Undo: Undo(); break;
                case ShortcutAction.Redo: Redo(); break;
                case ShortcutAction.Clear: Clear(); break;
            }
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
                foreach (int id in activeShortcuts.Values) Native.UnregisterHotKey(messages.Handle, id);
                messages.Dispose();
            }
            preferences.Save();
            base.OnExit(e);
        }
    }
}
