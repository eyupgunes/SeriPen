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
        private readonly PenApp app;
        private readonly TextBlock[] shortcutRows = new TextBlock[ShortcutBinding.ActionNames.Length];
        private readonly Preferences preferences;
        private readonly ComboBox mode;
        private readonly Slider size;
        private readonly TextBlock sizeLabel;
        private readonly CheckBox pressure;
        private readonly StackPanel palette;
        private bool syncing;

        internal SettingsWindow(PenApp app, Preferences settings)
        {
            this.app = app;
            preferences = settings;
            Title = "SeriPen Settings";
            Width = 480;
            Height = 510;
            MinWidth = 360;
            MinHeight = 340;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            Background = new SolidColorBrush(Color.FromRgb(245, 247, 250));
            Foreground = new SolidColorBrush(Color.FromRgb(28, 40, 56));
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;

            var root = new DockPanel { Margin = new Thickness(22, 17, 22, 20) };
            Content = root;
            var heading = new TextBlock { Text = "Settings", FontSize = 26, FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 14) };
            DockPanel.SetDock(heading, Dock.Top);
            root.Children.Add(heading);
            var tabs = new TabControl();
            root.Children.Add(tabs);
            var panel = AddTab(tabs, "Tools");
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
                Color color;
                if (!PickColor(settings.Color, out color)) return;
                settings.Color = color;
                app.UpdatePen();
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

            BuildShortcutsTab(tabs);
            BuildWheelTab(tabs);
        }

        private void BuildShortcutsTab(TabControl tabs)
        {
            var panel = AddTab(tabs, "Shortcuts");
            var actions = new ListBox { Margin = new Thickness(0, 12, 0, 0) };
            System.Windows.Automation.AutomationProperties.SetName(actions, "Shortcut action");
            panel.Children.Add(actions);
            foreach (string name in ShortcutBinding.ActionNames)
            {
                var row = new TextBlock { Padding = new Thickness(3) };
                shortcutRows[actions.Items.Count] = row;
                actions.Items.Add(row);
            }
            SyncShortcuts();

            panel.Children.Add(Label("Modifiers and key"));
            var bindingRow = new Grid();
            bindingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            bindingRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            panel.Children.Add(bindingRow);
            var modifiers = new ComboBox { Height = 30, Margin = new Thickness(0, 0, 6, 0),
                ItemsSource = Array.ConvertAll(ShortcutBinding.ModifierChoices, ShortcutBinding.ModifierLabel) };
            var keys = new ComboBox { Height = 30, ItemsSource = Array.ConvertAll(ShortcutBinding.KeyChoices, ShortcutBinding.KeyLabel) };
            System.Windows.Automation.AutomationProperties.SetName(modifiers, "Shortcut modifiers");
            System.Windows.Automation.AutomationProperties.SetName(keys, "Shortcut key");
            modifiers.SelectionChanged += delegate { keys.IsEnabled = modifiers.SelectedIndex > 0; };
            bindingRow.Children.Add(modifiers);
            bindingRow.Children.Add(keys);
            Grid.SetColumn(keys, 1);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var apply = ButtonFor("Apply shortcut");
            var reset = ButtonFor("Use default");
            buttons.Children.Add(apply);
            buttons.Children.Add(reset);
            panel.Children.Add(buttons);
            var status = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 0) };
            panel.Children.Add(status);
            panel.Children.Add(new TextBlock { Text = "Hold the wheel shortcut for gestures. Undo and redo work while drawing.",
                Foreground = Brushes.DarkSlateGray, TextWrapping = TextWrapping.Wrap, FontSize = 12,
                Margin = new Thickness(0, 7, 0, 0) });

            Action<ShortcutBinding> showBinding = delegate(ShortcutBinding binding)
            {
                modifiers.SelectedIndex = Array.IndexOf(ShortcutBinding.ModifierChoices, binding.Modifiers);
                keys.SelectedIndex = Math.Max(0, Array.IndexOf(ShortcutBinding.KeyChoices, binding.Key));
            };
            Action<ShortcutBinding> saveBinding = delegate(ShortcutBinding binding)
            {
                var action = (ShortcutAction)actions.SelectedIndex;
                string error = app.SetShortcut(action, binding);
                status.Foreground = error == null ? Brushes.DarkGreen : Brushes.DarkRed;
                status.Text = error ?? "Shortcut saved.";
                if (error != null) return;
                showBinding(binding);
                SyncShortcuts();
            };

            actions.SelectionChanged += delegate
            {
                if (actions.SelectedIndex < 0) return;
                showBinding(preferences.Shortcuts[actions.SelectedIndex]);
                status.Text = string.Empty;
            };
            apply.Click += delegate
            {
                if (actions.SelectedIndex < 0 || modifiers.SelectedIndex < 0 || keys.SelectedIndex < 0) return;
                saveBinding(new ShortcutBinding(ShortcutBinding.ModifierChoices[modifiers.SelectedIndex],
                    ShortcutBinding.KeyChoices[keys.SelectedIndex]));
            };
            reset.Click += delegate
            {
                if (actions.SelectedIndex >= 0) saveBinding(ShortcutBinding.Default((ShortcutAction)actions.SelectedIndex));
            };
            actions.SelectedIndex = 0;
        }

        internal void SyncShortcuts()
        {
            for (int index = 0; index < shortcutRows.Length; index++)
                shortcutRows[index].Text = ShortcutBinding.ActionNames[index] + "   ·   " + app.ShortcutLabel((ShortcutAction)index);
        }

        private void BuildWheelTab(TabControl tabs)
        {
            var panel = AddTab(tabs, "Wheel");
            panel.Children.Add(Label("Wheel palette"));
            var swatches = new WrapPanel();
            panel.Children.Add(swatches);
            var buttons = new Button[preferences.WheelPalette.Length];
            for (int index = 0; index < buttons.Length; index++)
            {
                int slot = index;
                string name = "Wheel color " + (slot + 1);
                var button = new Button { Width = 31, Height = 31, Margin = new Thickness(0, 0, 6, 5),
                    Background = new SolidColorBrush(preferences.WheelPalette[slot]), ToolTip = name };
                System.Windows.Automation.AutomationProperties.SetName(button, name);
                button.Click += delegate
                {
                    Color color;
                    if (!PickColor(preferences.WheelPalette[slot], out color)) return;
                    preferences.WheelPalette[slot] = color;
                    button.Background = new SolidColorBrush(color);
                    app.UpdateWheelSettings();
                };
                buttons[slot] = button;
                swatches.Children.Add(button);
            }
            var resetPalette = ButtonFor("Reset palette");
            resetPalette.HorizontalAlignment = HorizontalAlignment.Left;
            resetPalette.Click += delegate
            {
                Array.Copy(Preferences.Palette, preferences.WheelPalette, buttons.Length);
                for (int index = 0; index < buttons.Length; index++)
                    buttons[index].Background = new SolidColorBrush(preferences.WheelPalette[index]);
                app.UpdateWheelSettings();
            };
            panel.Children.Add(resetPalette);
            AddWheelSlider(panel, "Wheel size", "%", 75, 140, preferences.WheelScale,
                value => preferences.WheelScale = value);
            AddWheelSlider(panel, "Fade in", " ms", 0, 300, preferences.FadeIn,
                value => preferences.FadeIn = value);
            AddWheelSlider(panel, "Fade out", " ms", 0, 300, preferences.FadeOut,
                value => preferences.FadeOut = value);
            AddWheelSlider(panel, "Resize dead zone", " px", 0, 25, preferences.SizeDeadZone,
                value => preferences.SizeDeadZone = value);
            AddWheelSlider(panel, "Drag distance per size step", " px", 3, 18, preferences.SizeStepDistance,
                value => preferences.SizeStepDistance = value);
        }

        private void AddWheelSlider(StackPanel panel, string name, string unit, int minimum, int maximum,
            int initial, Action<int> change)
        {
            var label = Label(name + " · " + initial + unit);
            panel.Children.Add(label);
            var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = initial,
                TickFrequency = 1, IsSnapToTickEnabled = true };
            System.Windows.Automation.AutomationProperties.SetName(slider, name);
            slider.ValueChanged += delegate
            {
                int value = (int)slider.Value;
                label.Text = name + " · " + value + unit;
                change(value);
                app.UpdateWheelSettings();
            };
            panel.Children.Add(slider);
        }

        private bool PickColor(Color current, out Color selected)
        {
            selected = current;
            using (var picker = new Forms.ColorDialog { FullOpen = true,
                Color = System.Drawing.Color.FromArgb(current.R, current.G, current.B) })
            {
                if (picker.ShowDialog(new DialogOwner(this)) != Forms.DialogResult.OK) return false;
                selected = Color.FromRgb(picker.Color.R, picker.Color.G, picker.Color.B);
                return true;
            }
        }

        private static StackPanel AddTab(TabControl tabs, string title)
        {
            var panel = new StackPanel { Margin = new Thickness(13, 0, 13, 13) };
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel };
            tabs.Items.Add(new TabItem { Header = title, Content = scroll });
            return panel;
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
