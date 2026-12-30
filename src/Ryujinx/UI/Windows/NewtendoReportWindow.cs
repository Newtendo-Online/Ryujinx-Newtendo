using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ryujinx.Ava.UI.Helpers;
using System;
using System.Net.Http;
using System.Threading.Tasks;

namespace Ryujinx.Ava.UI.Windows
{
    internal sealed class NewtendoReportWindow : Window
    {
        private readonly TextBox _summary = new() { Watermark = "A short summary", MaxLength = 80 };
        private readonly TextBox _details = new()
        {
            Watermark = "What happened? Include steps to reproduce the problem.",
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 160, MaxLength = 1750
        };
        private readonly ComboBox _category = new()
        {
            ItemsSource = new[] { "General", "Account", "Friends", "Game", "Other" }, SelectedIndex = 0
        };
        private readonly TextBlock _count = new() { Text = "0 / 1750", FontSize = 12, Opacity = 0.65,
            HorizontalAlignment = HorizontalAlignment.Right };
        private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
        private readonly Button _send = new() { Content = "Send report" };
        private bool _sending;

        public NewtendoReportWindow()
        {
            Title = "Report a problem · Newtendo";
            Width = 540;
            Height = 610;
            MinWidth = 390;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            Border heading = new()
            {
                Background = Brush.Parse("#302951"), CornerRadius = new CornerRadius(14), Padding = new Thickness(16),
                Child = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = "Report a problem", FontSize = 25, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = "Tell us what went wrong in Newtendo.", Opacity = 0.8, TextWrapping = TextWrapping.Wrap }
                    }
                }
            };
            StackPanel form = new()
            {
                Spacing = 9,
                Children =
                {
                    heading,
                    Label("Category"), _category,
                    Label("Summary"), _summary,
                    Label("Description"), _details, _count
                }
            };
            _details.TextChanged += (_, _) => _count.Text = (_details.Text?.Length ?? 0) + " / 1750";
            _send.Click += async (_, _) => await SendReport();
            Button cancel = new() { Content = "Close" };
            cancel.Click += (_, _) => Close();
            StackPanel actions = new()
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8, Children = { cancel, _send }
            };
            StackPanel footer = new() { Spacing = 8, Children = { _status, actions }, Margin = new Thickness(0, 10, 0, 0) };
            Grid layout = new() { Margin = new Thickness(18), RowDefinitions = new RowDefinitions("*,Auto") };
            layout.Children.Add(new ScrollViewer { Content = form });
            Grid.SetRow(footer, 1);
            layout.Children.Add(footer);
            Content = layout;
        }

        private static TextBlock Label(string text) => new()
        {
            Text = text, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 5, 0, 0)
        };

        private async Task SendReport()
        {
            if (_sending) return;
            string summary = (_summary.Text ?? "").Trim(), details = (_details.Text ?? "").Trim();
            if (summary.Length == 0 || details.Length < 10)
            {
                _status.Text = "Add a summary and at least 10 characters of description.";
                _status.Foreground = Brush.Parse("#efb66d");
                return;
            }
            string message = "[" + _category.SelectedItem + "] " + summary + "\n\n" + details;
            if (message.Length > 2000)
            {
                _status.Text = "Your report is too long. Please shorten the description.";
                _status.Foreground = Brush.Parse("#efb66d");
                return;
            }
            _sending = true;
            _send.IsEnabled = false;
            _status.Text = "Sending...";
            _status.Foreground = Brush.Parse("#b9b5cb");
            try
            {
                await NewtendoAccountClient.RequestAsync(HttpMethod.Post, "/api/reports", new { message });
                _summary.Text = "";
                _details.Text = "";
                _category.SelectedIndex = 0;
                _status.Text = "Report sent. Thank you for your feedback.";
                _status.Foreground = Brush.Parse("#60d98d");
            }
            catch (Exception ex)
            {
                _status.Text = "Could not send report. " + ex.Message;
                _status.Foreground = Brush.Parse("#f29494");
            }
            finally { _sending = false; _send.IsEnabled = true; }
        }
    }
}
