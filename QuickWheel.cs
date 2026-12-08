using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace SeriPen
{
    internal sealed class QuickWheel : Window
    {
        private const int Diameter = 248, Center = Diameter / 2;
        private const int OuterRadius = 121, InnerRadius = 72;
        private const int ToolRadius = 18, ToolOrbit = 97;
        private const int ClearTarget = 3;
        private const double Segment = Math.PI / 3;
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(139, 225, 255));
        private static readonly Brush Dark = new SolidColorBrush(Color.FromRgb(13, 23, 36));
        private static readonly Brush Rim = new SolidColorBrush(Color.FromRgb(67, 94, 117));
        private static readonly string[] ToolIcons =
        {
            "M3,18 L4,13 14,3 18,7 8,17 Z M12,5 L16,9 M4,13 L8,17",
            "M4,17 L4,13 13,4 17,8 8,17 Z M10,7 L14,11 M4,13 L8,17 M11,18 L18,18",
            "M3,13 L12,4 Q13,3 14,4 L18,8 Q19,9 18,10 L10,18 H8 Z M8,8 L14,14 M10,18 H19"
        };
        private readonly PenApp app;
        private readonly Preferences preferences;
        private readonly Path[] sectors = new Path[Preferences.Palette.Length];
        private readonly Button[] tools = new Button[Preferences.Tools.Length];
        private readonly Button clearAll;
        private readonly TextBlock size, tool;
        private readonly Button increaseSize, decreaseSize;
        private readonly Ellipse sizePreview;
        private readonly Canvas canvas;
        private readonly DispatcherTimer releaseTimer;
        private readonly IntPtr handle;
        private DateTime opened;
        private int hotkey, hover = -1, hoverTool = -1, lastMode = -1;
        private Point openingPoint;
        private Point? contactAnchor;
        private double startingSize;
        private bool closing, sizeLocked;
        private bool CanSelectColor { get { return preferences.HasInkTool && !sizeLocked; } }

        internal QuickWheel(PenApp app, Preferences settings)
        {
            this.app = app;
            preferences = settings;
            Title = "SeriPen quick wheel";
            Width = Height = Diameter;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI");

            canvas = new Canvas { Width = Diameter, Height = Diameter };
            Content = canvas;
            var disc = new Ellipse { Width = Diameter, Height = Diameter, Fill = Dark,
                Stroke = Rim, StrokeThickness = 1 };
            canvas.Children.Add(disc);

            for (int index = 0; index < sectors.Length; index++)
            {
                int slot = index;
                double middle = (index + 0.5) * Segment - Math.PI / 2;
                var sector = new Path { Data = Wedge(middle), StrokeLineJoin = PenLineJoin.Round };
                sector.MouseLeftButtonUp += delegate
                {
                    if (hotkey == 0 && !closing) PickAndClose(slot);
                };
                sectors[index] = sector;
                canvas.Children.Add(sector);
            }

            var center = new Border { Width = 133, Height = 133, CornerRadius = new CornerRadius(67),
                Background = Dark, BorderBrush = Rim, BorderThickness = new Thickness(1) };
            Canvas.SetLeft(center, Center - center.Width / 2);
            Canvas.SetTop(center, Center - center.Height / 2);
            canvas.Children.Add(center);
            var controls = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            center.Child = controls;
            increaseSize = SizeButton("▲", "Increase size", 1);
            controls.Children.Add(increaseSize);
            var sizeRow = new StackPanel { Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center };
            controls.Children.Add(sizeRow);
            size = new TextBlock { Foreground = Brushes.White, FontSize = 19, FontWeight = FontWeights.SemiBold,
                Width = 55, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            sizeRow.Children.Add(size);
            var previewFrame = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22),
                BorderThickness = new Thickness(1), BorderBrush = Rim };
            sizeRow.Children.Add(previewFrame);
            sizePreview = new Ellipse { HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, Stroke = Rim, IsHitTestVisible = false };
            previewFrame.Child = sizePreview;
            tool = new TextBlock { Foreground = Accent, FontSize = 11, TextAlignment = TextAlignment.Center };
            controls.Children.Add(tool);
            decreaseSize = SizeButton("▼", "Decrease size", -1);
            controls.Children.Add(decreaseSize);

            for (int index = 0; index < tools.Length; index++)
            {
                int mode = index;
                string name = Preferences.Tools[index];
                tools[index] = AddTarget(name, ToolIcons[index], ToolCenter(index), delegate { PickToolAndClose(mode); });
            }
            clearAll = AddTarget("Clear all", "M3,5 H19 M8,5 V3 H14 V5 M5,5 L6,19 H16 L17,5 M9,9 V15 M13,9 V15",
                ClearCenter, app.Clear);

            canvas.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
            {
                if (!BeginContact()) return;
                canvas.CaptureMouse();
                args.Handled = true;
            };
            canvas.PreviewStylusDown += delegate(object sender, StylusDownEventArgs args)
            {
                if (args.StylusDevice.TabletDevice.Type == TabletDeviceType.Stylus && BeginContact())
                {
                    args.StylusDevice.Capture(canvas);
                    args.Handled = true;
                }
            };
            canvas.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs args)
            {
                if (EndContact()) args.Handled = true;
            };
            canvas.PreviewStylusUp += delegate(object sender, StylusEventArgs args)
            {
                if (args.StylusDevice.TabletDevice.Type == TabletDeviceType.Stylus && EndContact())
                    args.Handled = true;
            };
            canvas.MouseMove += delegate(object sender, MouseEventArgs args)
            {
                if (hotkey == 0 && IsOpen) UpdateHover(args.GetPosition(canvas));
            };
            canvas.MouseLeave += delegate { if (hotkey == 0 && IsOpen) SetHover(-1, -1); };
            canvas.LostMouseCapture += delegate { CancelContact(); };
            canvas.LostStylusCapture += delegate { CancelContact(); };

            Stylus.SetIsPressAndHoldEnabled(canvas, false);
            Stylus.SetIsFlicksEnabled(canvas, false);
            handle = new WindowInteropHelper(this).EnsureHandle();
            Native.MakeNonActivating(handle);
            releaseTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
            releaseTimer.Tick += TrackShortcut;
            SyncPen();
        }

        internal bool IsOpen { get { return IsVisible && !closing; } }

        internal void OpenAtCursor(int virtualKey = 0)
        {
            hotkey = virtualKey != 0 && Native.IsKeyDown(virtualKey) ? virtualKey : 0;
            opened = DateTime.UtcNow;
            contactAnchor = null;
            sizeLocked = false;
            closing = false;
            hover = hoverTool = -1;
            SyncPen();
            Native.SetClickThrough(handle, false);

            double scale = preferences.WheelScale / 100.0;
            canvas.LayoutTransform = new ScaleTransform(scale, scale);
            Width = Height = Diameter * scale;
            var cursor = Forms.Cursor.Position;
            var area = Forms.Screen.FromPoint(cursor).WorkingArea;
            uint moveOnly = Native.KeepSize | Native.PositionWithoutActivation;
            Native.SetWindowPos(handle, Native.Topmost, area.Left + area.Width / 2, area.Top + area.Height / 2,
                0, 0, moveOnly);
            int diameter = (int)Math.Ceiling(Width * Native.GetDpiForWindow(handle) / 96.0);
            int left = Math.Max(area.Left, Math.Min(cursor.X - diameter / 2, area.Right - diameter));
            int top = Math.Max(area.Top, Math.Min(cursor.Y - diameter / 2, area.Bottom - diameter));

            BeginAnimation(OpacityProperty, null);
            Opacity = preferences.FadeIn == 0 ? 1 : 0;
            Show();
            UpdateLayout();
            Native.SetWindowPos(handle, Native.Topmost, left, top, 0, 0, moveOnly);
            openingPoint = CursorPosition();
            if (preferences.FadeIn > 0) BeginAnimation(OpacityProperty, Fade(0, 1, preferences.FadeIn));
            if (hotkey != 0) releaseTimer.Start();
        }

        internal void Dismiss()
        {
            if (!IsOpen) return;
            closing = true;
            hotkey = 0;
            releaseTimer.Stop();
            CancelContact();
            ReleaseContactCapture();
            Native.SetClickThrough(handle, true);
            if (preferences.FadeOut == 0)
            {
                Hide();
                return;
            }
            var animation = Fade(Opacity, 0, preferences.FadeOut);
            animation.Completed += delegate { if (closing) Hide(); };
            BeginAnimation(OpacityProperty, animation);
        }

        private bool BeginContact()
        {
            if (!IsOpen || !preferences.HasInkTool || hotkey == 0 || !Native.IsKeyDown(hotkey)) return false;
            Point point = CursorPosition();
            if ((point - new Point(Center, Center)).Length > InnerRadius - 8) return false;
            if (contactAnchor.HasValue) return true;
            contactAnchor = point;
            startingSize = preferences.Size;
            LockSize();
            return true;
        }

        private bool EndContact()
        {
            if (!contactAnchor.HasValue) return false;
            CancelContact();
            ReleaseContactCapture();
            return true;
        }

        private void CancelContact()
        {
            contactAnchor = null;
        }

        private void ReleaseContactCapture()
        {
            if (canvas.IsStylusCaptured) canvas.ReleaseStylusCapture();
            if (canvas.IsMouseCaptured) canvas.ReleaseMouseCapture();
        }

        internal void SyncPen()
        {
            if (lastMode != preferences.Mode)
            {
                lastMode = preferences.Mode;
                CancelContact();
                ReleaseContactCapture();
            }
            for (int index = 0; index < sectors.Length; index++)
            {
                Color color = preferences.WheelPalette[index];
                SetFill(sectors[index], CanSelectColor ? color : Colors.SlateGray);
                string name = color == Preferences.Palette[index] ? Preferences.ColorNames[index] : color.ToString();
                if ((string)sectors[index].ToolTip == name) continue;
                sectors[index].ToolTip = name;
                AutomationProperties.SetName(sectors[index], name);
            }
            clearAll.ToolTip = app.IsShortcutActive(ShortcutAction.Clear)
                ? "Clear all (" + app.ShortcutLabel(ShortcutAction.Clear) + ")" : "Clear all";
            increaseSize.IsEnabled = preferences.HasInkTool && preferences.Size < 40;
            decreaseSize.IsEnabled = preferences.HasInkTool && preferences.Size > 1;
            size.Text = preferences.HasInkTool ? preferences.Size.ToString("0") + " px" : "—";
            sizePreview.Visibility = preferences.HasInkTool ? Visibility.Visible : Visibility.Hidden;
            sizePreview.Width = sizePreview.Height = preferences.Size;
            SetFill(sizePreview, preferences.Color);
            sizePreview.StrokeThickness = preferences.Size >= 4 ? 0.75 : 0;
            tool.Text = sizeLocked ? "COLORS LOCKED" : Preferences.Tools[preferences.Mode].ToUpperInvariant();
            RefreshHighlights();
        }

        private void RefreshHighlights()
        {
            bool canSelect = CanSelectColor;
            for (int index = 0; index < sectors.Length; index++)
            {
                bool hovered = canSelect && index == hover;
                bool selected = canSelect && preferences.WheelPalette[index] == preferences.Color;
                sectors[index].Stroke = hovered ? Brushes.White : selected ? Accent : Rim;
                sectors[index].StrokeThickness = hovered ? 3 : selected ? 2 : 1;
                sectors[index].Opacity = !canSelect ? 0.30 : hover < 0 || hovered ? 1 : 0.62;
            }
            for (int index = 0; index < tools.Length; index++)
            {
                bool highlighted = index == preferences.Mode || index == hoverTool;
                tools[index].Background = highlighted ? Accent : Dark;
                ((Path)tools[index].Content).Stroke = highlighted ? Dark : Accent;
            }
            clearAll.Background = hoverTool == ClearTarget ? Brushes.MistyRose : Dark;
            ((Path)clearAll.Content).Stroke = hoverTool == ClearTarget ? Brushes.Maroon : Brushes.LightPink;
        }

        private static void SetFill(Shape shape, Color color)
        {
            var brush = shape.Fill as SolidColorBrush;
            if (brush == null || brush.Color != color)
            {
                brush = new SolidColorBrush(color);
                brush.Freeze();
                shape.Fill = brush;
            }
        }

        private void TrackShortcut(object sender, EventArgs args)
        {
            Point point = CursorPosition();
            if (contactAnchor.HasValue || (point - openingPoint).Length < 7) SetHover(-1, -1);
            else UpdateHover(point);
            if (!Native.IsKeyDown(hotkey))
            {
                releaseTimer.Stop();
                hotkey = 0;
                if (hoverTool == ClearTarget) app.Clear();
                else if (hoverTool >= 0) PickToolAndClose(hoverTool);
                else if (hover >= 0 || sizeLocked || (DateTime.UtcNow - opened).TotalMilliseconds >= 180)
                    PickAndClose(hover);
                return;
            }

            UpdateContact(point);
        }

        private void UpdateContact(Point point)
        {
            if (!contactAnchor.HasValue) return;
            Vector movement = point - contactAnchor.Value;
            double upward = -movement.Y;
            double distance = Math.Max(0, Math.Abs(upward) - preferences.SizeDeadZone);
            int steps = Math.Sign(upward) * (int)(distance / preferences.SizeStepDistance);
            ChangeSize(startingSize + steps);
        }

        private Point CursorPosition()
        {
            var screen = Forms.Cursor.Position;
            return canvas.PointFromScreen(new Point(screen.X, screen.Y));
        }

        private void PickAndClose(int index)
        {
            if (index >= 0 && CanSelectColor)
            {
                preferences.Color = preferences.WheelPalette[index];
                app.UpdatePen();
            }
            Dismiss();
        }

        private void PickToolAndClose(int index)
        {
            if (!IsOpen) return;
            app.SelectTool(index);
            Dismiss();
        }

        private void UpdateHover(Point point)
        {
            int mode = !sizeLocked && (point - ClearCenter).Length <= ToolRadius ? ClearTarget : ToolAt(point);
            SetHover(mode >= 0 || !CanSelectColor ? -1 : ColorAt(point), mode);
        }

        private void SetHover(int color, int mode)
        {
            if (hover == color && hoverTool == mode) return;
            hover = color;
            hoverTool = mode;
            RefreshHighlights();
        }

        private void ChangeSize(double value)
        {
            double next = Math.Max(1, Math.Min(40, value));
            if (next == preferences.Size) return;
            preferences.Size = next;
            app.UpdatePen();
        }

        private void LockSize()
        {
            if (sizeLocked) return;
            sizeLocked = true;
            hover = -1;
            SyncPen();
        }

        private static DoubleAnimation Fade(double from, double to, int milliseconds)
        {
            var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            return animation;
        }

        private Button SizeButton(string glyph, string name, int step)
        {
            var button = new Button { Content = glyph, ToolTip = name, Foreground = Accent, Background = Dark,
                MinHeight = 27, Width = 64, Focusable = false, Template = MenuButton.Template(8) };
            AutomationProperties.SetName(button, name);
            button.Click += delegate
            {
                if (hotkey != 0 || !preferences.HasInkTool) return;
                LockSize();
                ChangeSize(preferences.Size + step);
            };
            return button;
        }

        private static int ColorAt(Point point)
        {
            double x = point.X - Center, y = point.Y - Center;
            if (x * x + y * y < InnerRadius * InnerRadius) return -1;
            return (int)Math.Floor((Math.Atan2(y, x) + Math.PI / 2 + 2 * Math.PI) / Segment) %
                Preferences.Palette.Length;
        }

        private static int ToolAt(Point point)
        {
            for (int index = 0; index < Preferences.Tools.Length; index++)
                if ((point - ToolCenter(index)).Length <= ToolRadius) return index;
            return -1;
        }

        private static Point ToolCenter(int index)
        {
            return Polar(ToolOrbit, -Math.PI / 2 + index * 2 * Segment);
        }

        private static Point ClearCenter { get { return new Point(Center, Center + ToolOrbit); } }

        private Button AddTarget(string name, string shape, Point position, Action action)
        {
            var icon = new Path { Data = Geometry.Parse(shape), StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Width = 21, Height = 21, Stretch = Stretch.Uniform };
            var button = new Button { Width = ToolRadius * 2, Height = ToolRadius * 2, Padding = new Thickness(5),
                Focusable = false, Content = icon, ToolTip = name, Template = MenuButton.Template(ToolRadius) };
            AutomationProperties.SetName(button, name);
            button.Click += delegate { if (IsOpen) action(); };
            Canvas.SetLeft(button, position.X - ToolRadius);
            Canvas.SetTop(button, position.Y - ToolRadius);
            canvas.Children.Add(button);
            return button;
        }

        private static Geometry Wedge(double middle)
        {
            double start = middle - Segment / 2 + 0.028, end = middle + Segment / 2 - 0.028;
            var figure = new PathFigure { StartPoint = Polar(OuterRadius, start), IsClosed = true };
            figure.Segments.Add(new ArcSegment(Polar(OuterRadius, end),
                new Size(OuterRadius, OuterRadius), 0, false, SweepDirection.Clockwise, true));
            figure.Segments.Add(new LineSegment(Polar(InnerRadius, end), true));
            figure.Segments.Add(new ArcSegment(Polar(InnerRadius, start),
                new Size(InnerRadius, InnerRadius), 0, false, SweepDirection.Counterclockwise, true));
            return new PathGeometry { Figures = new PathFigureCollection { figure } };
        }

        private static Point Polar(double radius, double angle)
        {
            return new Point(Center + radius * Math.Cos(angle), Center + radius * Math.Sin(angle));
        }
    }
}
