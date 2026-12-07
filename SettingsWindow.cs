using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace SeriPen
{
    internal sealed class SettingsWindow : Window
    {
        private readonly Border swatch;
        private readonly TextBlock shortcutStatus;
        private readonly Preferences preferences;
        private readonly ComboBox mode;
        private readonly Slider size;
        private readonly TextBlock sizeLabel;
        private readonly CheckBox pressure;
        private readonly StackPanel palette;
        private bool syncing;

        internal SettingsWindow(PenApp app, Preferences settings)
        {
            preferences = settings;
            Title = "SeriPen Settings";
            Width = 408;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));
            Foreground = new SolidColorBrush(Color.FromRgb(28, 40, 56));
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;

            var root = new StackPanel { Margin = new Thickness(22, 17, 22, 20) };
            Content = root;
            root.Children.Add(new TextBlock { Text = "Settings", FontSize = 26, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 14) });
            var tabs = new TabControl { MinHeight = 278 };
            root.Children.Add(tabs);
            var panel = new StackPanel { Margin = new Thickness(13, 0, 13, 13) };
            tabs.Items.Add(new TabItem { Header = "Pen", Content = panel });
            panel.Children.Add(Label("Tool"));
            mode = new ComboBox { Height = 30, ItemsSource = Preferences.Tools,
                SelectedIndex = settings.Mode };
            panel.Children.Add(mode);

            panel.Children.Add(Label("Ink color"));
            palette = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(palette);
            swatch = new Border { Width = 23, Height = 24, Margin = new Thickness(0, 0, 8, 0),
                BorderBrush = Brushes.SlateGray, BorderThickness = new Thickness(1) };
            palette.Children.Add(swatch);
            for (int index = 0; index < Preferences.Palette.Length; index++)
            {
                var value = Preferences.Palette[index];
                string name = Preferences.ColorNames[index];
                var preset = new Button { Background = new SolidColorBrush(value), Width = 24, Height = 24,
                    Margin = new Thickness(0, 0, 5, 0), ToolTip = name };
                System.Windows.Automation.AutomationProperties.SetName(preset, "Set ink color to " + name);
                palette.Children.Add(preset);
                preset.Click += delegate { settings.Color = value; app.UpdatePen(); };
            }
            var custom = ButtonFor("Custom…");
            palette.Children.Add(custom);
            custom.Click += delegate
            {
                using (var picker = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(
                    settings.Color.R, settings.Color.G, settings.Color.B) })
                {
                    if (picker.ShowDialog(new DialogOwner(this)) != Forms.DialogResult.OK) return;
                    settings.Color = Color.FromRgb(picker.Color.R, picker.Color.G, picker.Color.B);
                    app.UpdatePen();
                }
            };
            swatch.Background = new SolidColorBrush(settings.Color);

            sizeLabel = Label("Size");
            panel.Children.Add(sizeLabel);
            size = new Slider { Minimum = 1, Maximum = 40, Value = settings.Size, TickFrequency = 1,
                IsSnapToTickEnabled = true, SmallChange = 1, LargeChange = 5, AutoToolTipPlacement =
                    System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft };
            System.Windows.Automation.AutomationProperties.SetName(size, "Pen size");
            panel.Children.Add(size);
            pressure = new CheckBox { Content = "Use tablet pressure", IsChecked = settings.Pressure,
                Margin = new Thickness(0, 8, 0, 0) };
            panel.Children.Add(pressure);
            size.ValueChanged += delegate
            {
                if (syncing) return;
                settings.Size = size.Value;
                app.UpdatePen();
            };
            pressure.Click += delegate { settings.Pressure = pressure.IsChecked == true; app.UpdatePen(); };
            mode.SelectionChanged += delegate { if (!syncing) app.SelectTool(mode.SelectedIndex); };
            SyncPen();

            panel = new StackPanel { Margin = new Thickness(13, 0, 13, 13) };
            tabs.Items.Add(new TabItem { Header = "Shortcuts", Content = panel });
            panel.Children.Add(Label("Drawing shortcut"));
            var shortcut = new ComboBox { ItemsSource = PenApp.Shortcuts, Height = 30,
                SelectedIndex = app.RegisteredShortcut };
            panel.Children.Add(shortcut);
            shortcutStatus = new TextBlock { Foreground = Brushes.DarkSlateGray, FontSize = 12,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 0) };
            panel.Children.Add(shortcutStatus);
            shortcutStatus.Text = shortcut.SelectedIndex >= 0 ? "Press once to draw. Press again to return to your desktop."
                : "The shortcuts are in use. Free one in the other app, then select it here.";
            bool restoring = false;
            shortcut.SelectionChanged += delegate
            {
                if (restoring || shortcut.SelectedIndex < 0) return;
                if (app.RegisterShortcut(shortcut.SelectedIndex))
                {
                    shortcutStatus.Text = "Press once to draw. Press again to return to your desktop.";
                    return;
                }
                shortcutStatus.Text = shortcut.SelectedItem + " is already in use.";
                restoring = true;
                shortcut.SelectedIndex = app.RegisteredShortcut;
                restoring = false;
            };

            panel.Children.Add(Label("Tool and wheel modifiers"));
            var modifiers = new ComboBox { ItemsSource = PenApp.QuickModifiers, Height = 30,
                SelectedIndex = settings.QuickModifier };
            panel.Children.Add(modifiers);
            panel.Children.Add(new TextBlock { Text = "1  Pen     2  Highlighter     3  Eraser     W  Quick wheel",
                TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(0, 6, 0, 0) });
            panel.Children.Add(new TextBlock { Text = "Hold W for wheel gestures. Ctrl + Z undoes ink while drawing.",
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });
            var quickStatus = new TextBlock { Text = app.QuickShortcutStatus(), FontSize = 12,
                Foreground = Brushes.DarkRed, TextWrapping = TextWrapping.Wrap };
            panel.Children.Add(quickStatus);
            modifiers.SelectionChanged += delegate
            {
                if (restoring || modifiers.SelectedIndex < 0) return;
                if (app.RegisterQuickShortcuts(modifiers.SelectedIndex))
                {
                    quickStatus.Text = app.QuickShortcutStatus();
                    return;
                }
                quickStatus.Text = "At least one shortcut with " + modifiers.SelectedItem + " is already in use.";
                restoring = true;
                modifiers.SelectedIndex = settings.QuickModifier;
                restoring = false;
            };

        }

        internal void SyncPen()
        {
            syncing = true;
            mode.SelectedIndex = preferences.Mode;
            size.Value = preferences.Size;
            pressure.IsChecked = preferences.Pressure;
            palette.IsEnabled = size.IsEnabled = preferences.HasInkTool;
            pressure.IsEnabled = preferences.Mode == 0;
            sizeLabel.Text = preferences.HasInkTool ? string.Format("Size · {0:0} px", preferences.Size) : "Stroke eraser";
            swatch.Background = new SolidColorBrush(preferences.Color);
            syncing = false;
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock { Text = text, Margin = new Thickness(0, 14, 0, 4), FontWeight = FontWeights.SemiBold };
        }

        private static Button ButtonFor(string text)
        {
            return new Button { Content = text, Padding = new Thickness(9, 3, 9, 3),
                Margin = new Thickness(0, 0, 6, 0), MinHeight = 26 };
        }

        private sealed class DialogOwner : Forms.IWin32Window
        {
            public IntPtr Handle { get; private set; }

            internal DialogOwner(Window window)
            {
                Handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            }
        }
    }
}
