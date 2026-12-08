using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SeriPen
{
    internal sealed class LauncherWindow : Window
    {
        private readonly Button toggle;
        private readonly TextBlock shortcut;
        private readonly PenApp app;

        internal LauncherWindow(PenApp app)
        {
            this.app = app;
            Title = "SeriPen";
            Width = 336;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = true;
            FontFamily = new FontFamily("Segoe UI");
            FontSize = 14;
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
            Foreground = new SolidColorBrush(Color.FromRgb(21, 33, 47));

            var panel = new StackPanel { Margin = new Thickness(22, 19, 22, 22) };
            Content = panel;
            panel.Children.Add(new TextBlock { Text = "SeriPen", FontSize = 27, FontWeight = FontWeights.SemiBold });
            shortcut = new TextBlock { Margin = new Thickness(0, 3, 0, 16), Foreground = Brushes.DarkSlateGray };
            panel.Children.Add(shortcut);

            toggle = new Button { MinHeight = 42, Foreground = Brushes.White,
                Background = new SolidColorBrush(Color.FromRgb(36, 82, 169)), FontWeight = FontWeights.SemiBold };
            toggle.Template = MenuButton.Template(10);
            toggle.Click += delegate { app.ToggleDrawing(); };
            panel.Children.Add(toggle);

            var options = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            options.ColumnDefinitions.Add(new ColumnDefinition());
            options.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            options.ColumnDefinitions.Add(new ColumnDefinition());
            panel.Children.Add(options);
            var wheel = SecondaryButton("Quick wheel");
            wheel.Click += delegate
            {
                if (app.IsShortcutActive(ShortcutAction.Drawing)) Hide();
                app.ToggleWheel();
            };
            options.Children.Add(wheel);
            var settings = SecondaryButton("Settings");
            settings.Click += delegate { app.OpenSettings(); };
            Grid.SetColumn(settings, 2);
            options.Children.Add(settings);
            UpdateDrawing(false);
            UpdateShortcut();
        }

        internal void UpdateDrawing(bool drawing)
        {
            toggle.Content = drawing ? "Stop drawing" : "Start drawing";
        }

        internal void UpdateShortcut()
        {
            shortcut.Text = app.IsShortcutActive(ShortcutAction.Drawing)
                ? app.ShortcutLabel(ShortcutAction.Drawing) : "Use the button below to toggle drawing";
        }

        private static Button SecondaryButton(string text)
        {
            return new Button { Content = text, MinHeight = 39,
                Background = new SolidColorBrush(Color.FromRgb(228, 234, 243)),
                Template = MenuButton.Template(10) };
        }
    }

    internal static class MenuButton
    {
        internal static ControlTemplate Template(double radius)
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "Surface";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = border };
            AddOpacity(template, UIElement.IsMouseOverProperty, true, 0.84);
            AddOpacity(template, System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, true, 0.66);
            AddOpacity(template, UIElement.IsEnabledProperty, false, 0.45);
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.DodgerBlue, "Surface"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2), "Surface"));
            template.Triggers.Add(focus);
            return template;
        }

        private static void AddOpacity(ControlTemplate template, DependencyProperty property, bool value, double opacity)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(UIElement.OpacityProperty, opacity, "Surface"));
            template.Triggers.Add(trigger);
        }
    }
}
