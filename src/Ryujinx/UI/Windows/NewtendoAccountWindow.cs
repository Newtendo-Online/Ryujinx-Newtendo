using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.Threading;
using Ryujinx.Ava.UI.Helpers;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Ryujinx.Ava.UI.Windows
{
    internal sealed class NewtendoAccountWindow : Window
    {
        private readonly TextBlock _status = new() { Text = "Checking connection..." };
        private readonly Ellipse _dot = new() { Width = 10, Height = 10, Fill = Brush.Parse("#92969e") };
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
        private readonly CancellationTokenSource _closed = new();
        private bool _checking;

        public NewtendoAccountWindow()
        {
            Title = "Newtendo Account";
            Width = 440;
            Height = 275;
            MinWidth = 340;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Border picture = NewtendoProfileAvatar.Create(64);
            StackPanel details = new() { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            details.Children.Add(new TextBlock
            {
                Text = NewtendoAccountClient.Username ?? "Newtendo user",
                FontSize = 21, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap
            });
            details.Children.Add(new TextBlock { Text = NewtendoAccountClient.FriendCode ?? "Friend code unavailable", Opacity = 0.75 });
            details.Children.Add(new TextBlock { Text = "PID: " + (string.IsNullOrEmpty(NewtendoAccountClient.Pid)
                ? "Unavailable" : NewtendoAccountClient.Pid), FontSize = 12, Opacity = 0.75 });
            details.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { new Border { Child = _dot, VerticalAlignment = VerticalAlignment.Center }, _status }
            });
            Grid row = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            row.Children.Add(picture);
            details.Margin = new Thickness(14, 0, 0, 0);
            Grid.SetColumn(details, 1);
            row.Children.Add(details);
            Button signOut = new() { Content = "Sign out", HorizontalAlignment = HorizontalAlignment.Left };
            signOut.Click += async (_, _) =>
            {
                signOut.IsEnabled = false;
                await NewtendoAccountClient.SignOutAsync();
                Close();
            };
            Content = new StackPanel
            {
                Margin = new Thickness(18), Spacing = 14,
                Children =
                {
                    new TextBlock { Text = "Account", FontSize = 25, FontWeight = FontWeight.SemiBold },
                    new Border { Background = Brush.Parse("#30343d"), CornerRadius = new CornerRadius(14),
                        Padding = new Thickness(12), Child = row },
                    signOut
                }
            };
            _timer.Tick += async (_, _) => await UpdateStatus();
            Opened += async (_, _) => { _timer.Start(); await UpdateStatus(); };
            Closed += (_, _) => { _timer.Stop(); _closed.Cancel(); };
        }

        private async Task UpdateStatus()
        {
            if (_checking || _closed.IsCancellationRequested) return;
            _checking = true;
            try
            {
                bool online = await NewtendoAccountClient.IsOnlineAsync(_closed.Token);
                if (_closed.IsCancellationRequested) return;
                _status.Text = online ? "Online" : "Offline";
                _dot.Fill = Brush.Parse(online ? "#48d878" : "#92969e");
            }
            finally { _checking = false; }
        }
    }
}
