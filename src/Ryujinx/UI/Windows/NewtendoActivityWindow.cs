using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Ryujinx.Ava.UI.Helpers;
using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Ryujinx.Ava.UI.Windows
{
    internal sealed class NewtendoActivityWindow : Window
    {
        private readonly StackPanel _content = new() { Spacing = 10, Margin = new Thickness(18) };
        private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };

        public NewtendoActivityWindow(bool report)
        {
            Title = report ? "Newtendo Report" : "Newtendo History";
            Width = 480;
            Height = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            _content.Children.Add(new TextBlock { Text = report ? "Submit a report" : "Play history",
                FontSize = 24, FontWeight = FontWeight.SemiBold });
            if (report)
            {
                TextBox message = new() { AcceptsReturn = true, MinHeight = 120, MaxLength = 2000, Watermark = "Describe the issue" };
                Button submit = new() { Content = "Send report" };
                submit.Click += async (_, _) =>
                {
                    if (string.IsNullOrWhiteSpace(message.Text) || message.Text.Trim().Length < 10)
                    { _status.Text = "Enter at least 10 characters."; return; }
                    submit.IsEnabled = false;
                    try
                    {
                        await NewtendoAccountClient.RequestAsync(HttpMethod.Post, "/api/reports", new { message = message.Text });
                        message.Text = "";
                        _status.Text = "Report sent.";
                    }
                    catch (Exception ex) { _status.Text = ex.Message; }
                    finally { submit.IsEnabled = true; }
                };
                _content.Children.Add(message);
                _content.Children.Add(submit);
            }
            else
            {
                Opened += async (_, _) => await LoadHistory();
            }
            _content.Children.Add(_status);
            Content = new ScrollViewer { Content = _content };
        }

        private async Task LoadHistory()
        {
            try
            {
                JsonElement data = await NewtendoAccountClient.RequestAsync(HttpMethod.Get, "/api/history");
                int count = 0;
                foreach (JsonElement entry in data.GetProperty("history").EnumerateArray())
                {
                    string game = entry.GetProperty("game").GetString();
                    DateTime date = DateTimeOffset.FromUnixTimeMilliseconds(entry.GetProperty("played_at").GetInt64()).LocalDateTime;
                    _content.Children.Insert(_content.Children.Count - 1, new TextBlock { Text = game + " · " + date.ToString("g") });
                    count++;
                }
                _status.Text = count == 0 ? "No games recorded yet." : "";
            }
            catch (Exception ex) { _status.Text = ex.Message; }
        }
    }
}
