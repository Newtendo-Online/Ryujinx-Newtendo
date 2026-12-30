using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;

namespace Ryujinx.Ava.UI.Windows
{
    internal static class NewtendoProfileAvatar
    {
        public static Border Create(double size)
        {
            double scale = size / 64;
            Grid avatar = new() { Width = size, Height = size, ClipToBounds = true };
            avatar.Children.Add(new Ellipse
            {
                Width = 22 * scale, Height = 22 * scale, Fill = Brush.Parse("#b9bec7"),
                VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10 * scale, 0, 0)
            });
            avatar.Children.Add(new Ellipse
            {
                Width = 44 * scale, Height = 34 * scale, Fill = Brush.Parse("#b9bec7"),
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -7 * scale)
            });
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(10 * scale),
                ClipToBounds = true, Background = Brush.Parse("#525761"), Child = avatar };
        }
    }
}
