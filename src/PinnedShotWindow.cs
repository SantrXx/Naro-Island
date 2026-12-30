using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

namespace Naro
{
    internal sealed class PinnedShotWindow : Window
    {
        private readonly double aspect;
        private readonly Button close;
        private double zoomWidth;
        private readonly bool animate;
        private readonly double naturalWidth;

        internal PinnedShotWindow(BitmapSource bitmap, bool animate, Action copy)
        {
            this.animate = animate;
            naturalWidth = bitmap.Width;
            aspect = (double)bitmap.PixelWidth / bitmap.PixelHeight;
            Title = L.T("screenshot.pinned");
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Background = Brushes.Black;
            SetSize(bitmap.Width);

            var image = new Image { Source = bitmap, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var surface = new Grid { Background = Brushes.Black, Children = { image } };
            close = Ui.IconButton("\uE711", L.T("close"), Close);
            close.Width = 32;
            close.Height = 32;
            close.Margin = new Thickness(0);
            close.Background = Ui.Brush("Raised");
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Opacity = 0;
            close.IsHitTestVisible = false;
            AutomationProperties.SetName(image, Title);
            surface.Children.Add(close);
            Content = surface;
            var menu = new ContextMenu();
            var copyItem = new MenuItem { Header = Ui.Text(L.T("copy.screenshot") + "    Ctrl+C") };
            var reset = new MenuItem { Header = Ui.Text(L.T("pinned.reset") + "    Ctrl+0") };
            var dismiss = new MenuItem { Header = Ui.Text(L.T("close") + "    Esc") };
            copyItem.Click += (s,e) => copy();
            reset.Click += (s,e) => ResetView();
            dismiss.Click += (s,e) => Close();
            menu.Items.Add(copyItem);
            menu.Items.Add(reset);
            menu.Items.Add(new MenuItem { Header = Ui.Text(L.T("pinned.opacity"), 12, "Muted"), IsEnabled = false });
            menu.Items.Add(dismiss);
            surface.ContextMenu = menu;
            if (animate) Loaded += (s,e) => surface.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(145)) { FillBehavior = FillBehavior.Stop });

            surface.MouseMove += (s, e) =>
            {
                var point = e.GetPosition(surface);
                double edge = Math.Min(8, Math.Min(ActualWidth, ActualHeight) / 4);
                SetCloseVisible(point.X < edge || point.X > ActualWidth - edge ||
                    point.Y < edge || point.Y > ActualHeight - edge ||
                    (close.IsHitTestVisible && close.IsMouseOver));
            };
            surface.MouseLeave += (s, e) => SetCloseVisible(false);
            close.IsKeyboardFocusWithinChanged += (s, e) => SetCloseVisible(close.IsKeyboardFocusWithin || close.IsMouseOver);
            surface.MouseLeftButtonDown += (s, e) =>
            {
                if (!close.IsMouseOver && e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            PreviewMouseWheel += (s, e) =>
            {
                if (Keyboard.Modifiers == ModifierKeys.Control)
                    Opacity = Math.Min(1, Math.Max(.25, Opacity + e.Delta / 1200.0));
                else Zoom(e.Delta / 120.0);
                e.Handled = true;
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
                { copy(); e.Handled = true; return; }
                if ((e.Key == Key.D0 || e.Key == Key.NumPad0) && Keyboard.Modifiers == ModifierKeys.Control)
                { ResetView(); e.Handled = true; return; }
                switch (e.Key)
                {
                    case Key.Add: case Key.OemPlus: Zoom(1); break;
                    case Key.Subtract: case Key.OemMinus: Zoom(-1); break;
                    case Key.Escape: Close(); break;
                    default: return;
                }
                e.Handled = true;
            };
        }

        private void SetCloseVisible(bool visible)
        {
            visible |= close.IsKeyboardFocusWithin;
            if (visible == close.IsHitTestVisible) return;
            double start = close.Opacity;
            close.BeginAnimation(OpacityProperty, null);
            close.Opacity = visible ? 1 : 0;
            if (animate) close.BeginAnimation(OpacityProperty, new DoubleAnimation(start, close.Opacity,
                TimeSpan.FromMilliseconds(115)) { FillBehavior = FillBehavior.Stop });
            close.IsHitTestVisible = visible;
        }

        internal void ResetView()
        {
            SetSize(naturalWidth);
            Opacity = 1;
        }

        internal void Zoom(double steps)
        {
            SetSize(zoomWidth * Math.Pow(1.15, steps));
        }

        private void SetSize(double width)
        {
            Rect work = SystemParameters.WorkArea;
            double maximum = Math.Min(work.Width * .9, work.Height * .9 * aspect);
            double minimum = Math.Min(96, maximum);
            zoomWidth = Math.Max(minimum, Math.Min(width, maximum));
            Width = zoomWidth;
            Height = zoomWidth / aspect;
        }
    }
}
