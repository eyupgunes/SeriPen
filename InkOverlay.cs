using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Screen = System.Windows.Forms.Screen;

namespace SeriPen
{
    internal sealed class InkOverlay : Window
    {
        private readonly IntPtr handle;
        private System.Drawing.Rectangle bounds;
        private InkCanvasEditingMode editingMode = InkCanvasEditingMode.Ink;
        internal readonly InkCanvas Canvas;

        internal InkOverlay(Screen screen)
        {
            Title = "SeriPen ink";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Width = Height = 1;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Canvas = new InkCanvas
            {
                // A nonzero alpha lets the layered window receive input over blank areas.
                Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                ClipToBounds = true,
                Focusable = false,
                IsManipulationEnabled = false,
                EditingMode = InkCanvasEditingMode.None,
                EditingModeInverted = InkCanvasEditingMode.None
            };
            Stylus.SetIsPressAndHoldEnabled(Canvas, false);
            Stylus.SetIsFlicksEnabled(Canvas, false);
            Stylus.SetIsTapFeedbackEnabled(Canvas, false);
            Stylus.SetIsTouchFeedbackEnabled(Canvas, false);
            Canvas.PreviewStylusDown += delegate(object sender, StylusDownEventArgs args)
            {
                if (args.StylusDevice.TabletDevice.Type == TabletDeviceType.Touch)
                    args.Handled = true;
            };
            Canvas.PreviewTouchDown += delegate(object sender, TouchEventArgs args) { args.Handled = true; };
            Content = Canvas;
            var helper = new WindowInteropHelper(this);
            handle = helper.EnsureHandle();
            Native.MakeNonActivating(handle);
            Position(screen);
        }

        internal void Position(Screen screen)
        {
            bounds = screen.Bounds;
            if (IsVisible) PositionWindow();
        }

        private void PositionWindow()
        {
            Native.SetWindowPos(handle, Native.Topmost, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                Native.PositionWithoutActivation);
        }

        internal void SetDrawing(bool enabled)
        {
            if (!enabled)
            {
                StopEditing();
                Hide();
                return;
            }

            if (!IsVisible) Show();
            PositionWindow();
            EnableEditing();
        }

        private void StopEditing()
        {
            // Let InkCanvas finish its current stroke before deactivating its input handlers.
            if (Canvas.IsStylusCaptured) Canvas.ReleaseStylusCapture();
            if (Canvas.IsMouseCaptured) Canvas.ReleaseMouseCapture();
            Canvas.EditingMode = InkCanvasEditingMode.None;
            Canvas.EditingModeInverted = InkCanvasEditingMode.None;
        }

        private void EnableEditing()
        {
            Canvas.EditingMode = editingMode;
            Canvas.EditingModeInverted = InkCanvasEditingMode.EraseByStroke;
        }

        internal void Apply(Preferences settings, bool reselectTool = false)
        {
            if (reselectTool) StopEditing();
            editingMode = settings.Mode == 2 ? InkCanvasEditingMode.EraseByStroke : InkCanvasEditingMode.Ink;
            Canvas.DefaultDrawingAttributes = new DrawingAttributes
            {
                Color = settings.Color,
                Width = settings.Size,
                Height = settings.Mode == 1 ? settings.Size * 0.55 : settings.Size,
                IsHighlighter = settings.Mode == 1,
                IgnorePressure = !settings.Pressure || settings.Mode == 1,
                StylusTip = settings.Mode == 1 ? StylusTip.Rectangle : StylusTip.Ellipse
            };
            if (IsVisible) EnableEditing();
        }

    }

    internal static class Native
    {
        private const int ExtendedStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80;
        private const int MouseActivate = 0x21, PointerActivate = 0x024B, DoNotActivate = 3;
        internal const int Hotkey = 0x0312;
        internal const uint PositionWithoutActivation = 0x10, KeepPosition = 2, KeepSize = 1;
        internal static readonly IntPtr Topmost = new IntPtr(-1);

        internal static void MakeNonActivating(IntPtr handle)
        {
            int style = GetWindowLong(handle, ExtendedStyle);
            SetWindowLong(handle, ExtendedStyle, style | NoActivate | ToolWindow);
            HwndSource.FromHwnd(handle).AddHook(PreventActivation);
        }

        internal static void SetClickThrough(IntPtr handle, bool enabled)
        {
            const int transparent = 0x20;
            int style = GetWindowLong(handle, ExtendedStyle);
            SetWindowLong(handle, ExtendedStyle, enabled ? style | transparent : style & ~transparent);
        }

        internal static bool IsKeyDown(int virtualKey)
        {
            return (GetAsyncKeyState(virtualKey) & 0x8000) != 0;
        }

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int virtualKey);

        private static IntPtr PreventActivation(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != MouseActivate && message != PointerActivate) return IntPtr.Zero;
            handled = true;
            return new IntPtr(DoNotActivate);
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr window, int index, int value);

        [DllImport("user32.dll")]
        internal static extern uint GetDpiForWindow(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")]
        internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        internal static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
