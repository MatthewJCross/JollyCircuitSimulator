using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace JollyCircuitSimulator.Controls
{
    public sealed class SchematicViewport : Grid
    {
        private readonly Schematic schematic = new();
        private readonly ScrollBar horizontal = new() { Orientation = Orientation.Horizontal, Minimum = 0 };
        private readonly ScrollBar vertical = new() { Orientation = Orientation.Vertical, Minimum = 0 };
        private bool updating;

        public SchematicViewport()
        {
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition());
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tools = new StackPanel { Orientation = Orientation.Horizontal };
            var fit = new Button { Content = "Fit Circuit", Margin = new Thickness(2) };
            var reset = new Button { Content = "Reset Zoom", Margin = new Thickness(2) };
            tools.Children.Add(fit); tools.Children.Add(reset); Children.Add(tools);
            SetRow(schematic, 1); Children.Add(schematic);
            SetRow(horizontal, 2); Children.Add(horizontal);
            SetRow(vertical, 1); SetColumn(vertical, 1); Children.Add(vertical);
            fit.Click += (_, _) => schematic.FitCircuit();
            reset.Click += (_, _) => schematic.ResetView();
            schematic.ViewChanged += Refresh;
            horizontal.ValueChanged += (_, _) => Scroll();
            vertical.ValueChanged += (_, _) => Scroll();
            Loaded += (_, _) => Refresh();
        }

        private void Refresh()
        {
            updating = true;
            var bounds = schematic.NavigationBounds();
            horizontal.Maximum = bounds.Width; vertical.Maximum = bounds.Height;
            horizontal.ViewportSize = schematic.ActualWidth; vertical.ViewportSize = schematic.ActualHeight;
            horizontal.LargeChange = Math.Max(1, schematic.ActualWidth * .8); vertical.LargeChange = Math.Max(1, schematic.ActualHeight * .8);
            horizontal.SmallChange = vertical.SmallChange = 20;
            horizontal.Value = schematic.ViewOffset.X - bounds.X; vertical.Value = schematic.ViewOffset.Y - bounds.Y;
            updating = false;
        }

        private void Scroll()
        {
            if (updating) return;
            var bounds = schematic.NavigationBounds();
            schematic.SetViewOffset(new Point(bounds.X + horizontal.Value, bounds.Y + vertical.Value));
        }
    }
}
