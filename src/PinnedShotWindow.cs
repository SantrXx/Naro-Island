using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Naro
{
    internal sealed class PinnedShotWindow : Window
    {
        private readonly double aspect;
        private readonly Button close;
        private double zoomWidth;

        internal PinnedShotWindow(BitmapSource bitmap)
        {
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
                Zoom(e.Delta / 120.0);
                e.Handled = true;
            };
            PreviewKeyDown += (s, e) =>
            {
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
            close.Opacity = visible ? 1 : 0;
            close.IsHitTestVisible = visible;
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
