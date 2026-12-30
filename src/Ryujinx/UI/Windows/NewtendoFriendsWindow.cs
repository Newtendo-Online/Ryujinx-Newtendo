using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ryujinx.Ava.UI.Helpers;
using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Ryujinx.Ava.UI.Windows
{
    internal sealed class NewtendoFriendsWindow : Window
    {
        private readonly StackPanel _friends = new() { Spacing = 8 };
        private readonly StackPanel _requests = new() { Spacing = 8 };
        private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Opacity = 0.8 };
        private readonly TextBox _code = new() { Watermark = "SW-XXXX-XXXX-XXXX" };
        private readonly Button _add = new() { Content = "Send request" };
        private readonly Button _refresh = new() { Content = "Refresh" };
        private readonly TabItem _friendsTab = new() { Header = "Friends" };
        private readonly TabItem _requestsTab = new() { Header = "Requests" };
        private bool _busy;

        public NewtendoFriendsWindow()
        {
            Title = "Newtendo Friends";
            Width = 580;
            Height = 650;
            MinWidth = 390;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            TextBlock myCode = new() { Text = NewtendoAccountClient.FriendCode ?? "Unavailable", FontWeight = FontWeight.SemiBold };
            Button copy = new() { Content = "Copy code", IsEnabled = !string.IsNullOrEmpty(NewtendoAccountClient.FriendCode) };
            copy.Click += async (_, _) =>
            {
                if (Clipboard != null && !string.IsNullOrEmpty(NewtendoAccountClient.FriendCode))
                {
                    await Clipboard.SetTextAsync(NewtendoAccountClient.FriendCode);
                    _status.Text = "Friend code copied.";
                }
            };
            Grid ownRow = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            ownRow.Children.Add(new StackPanel
            {
                Spacing = 3,
                Children =
                {
                    new TextBlock { Text = NewtendoAccountClient.Username ?? "Newtendo", FontSize = 19, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = "Your friend code", Opacity = 0.7, FontSize = 12 },
                    myCode
                }
            });
            Grid.SetColumn(copy, 1);
            copy.VerticalAlignment = VerticalAlignment.Center;
            ownRow.Children.Add(copy);
            Border ownCard = new()
            {
                Background = Brush.Parse("#30343d"), CornerRadius = new CornerRadius(14),
                Padding = new Thickness(14), Child = ownRow
            };

            _add.Click += async (_, _) => await AddFriend();
            _code.KeyDown += async (_, e) =>
            {
                if (e.Key == Avalonia.Input.Key.Enter) await AddFriend();
            };
            Grid addRow = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            _add.Margin = new Thickness(8, 0, 0, 0);
            addRow.Children.Add(_code);
            Grid.SetColumn(_add, 1);
            addRow.Children.Add(_add);
            StackPanel addSection = new()
            {
                Spacing = 7,
                Children =
                {
                    new TextBlock { Text = "Add a friend", FontSize = 17, FontWeight = FontWeight.SemiBold },
                    addRow
                }
            };
            _friendsTab.Content = new ScrollViewer { Content = _friends, Padding = new Thickness(0, 10, 4, 0) };
            _requestsTab.Content = new ScrollViewer { Content = _requests, Padding = new Thickness(0, 10, 4, 0) };
            TabControl tabs = new() { Items = { _friendsTab, _requestsTab } };
            _refresh.Click += async (_, _) => await Run(LoadFriendsCore);
            Grid header = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            header.Children.Add(new TextBlock { Text = "Friends", FontSize = 26, FontWeight = FontWeight.SemiBold });
            Grid.SetColumn(_refresh, 1);
            header.Children.Add(_refresh);

            Grid layout = new()
            {
                Margin = new Thickness(18), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto")
            };
            header.Margin = ownCard.Margin = addSection.Margin = new Thickness(0, 0, 0, 12);
            _status.Margin = new Thickness(0, 8, 0, 0);
            layout.Children.Add(header);
            Grid.SetRow(ownCard, 1);
            layout.Children.Add(ownCard);
            Grid.SetRow(addSection, 2);
            layout.Children.Add(addSection);
            Grid.SetRow(tabs, 3);
            layout.Children.Add(tabs);
            Grid.SetRow(_status, 4);
            layout.Children.Add(_status);
            Content = layout;
            Opened += async (_, _) => await Run(LoadFriendsCore);
        }

        private async Task Run(Func<Task> action)
        {
            if (_busy) return;
            _busy = true;
            _add.IsEnabled = _refresh.IsEnabled = false;
            _status.Text = "Loading...";
            try { await action(); }
            catch (Exception ex) { _status.Text = ex.Message; }
            finally
            {
                _busy = false;
                _add.IsEnabled = _refresh.IsEnabled = true;
            }
        }

        private void AddCard(StackPanel target, string name, string friendCode, string subtitle, bool? online,
            params (string Title, Func<Task> Action)[] actions)
        {
            Border avatar = NewtendoProfileAvatar.Create(48);
            StackPanel status = new()
            {
                Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center
            };
            if (online.HasValue)
                status.Children.Add(new Avalonia.Controls.Shapes.Ellipse
                {
                    Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center,
                    Fill = Brush.Parse(online.Value ? "#48d878" : "#92969e")
                });
            status.Children.Add(new TextBlock { Text = subtitle, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                Foreground = Brush.Parse(online == true ? "#60d98d" : "#a9afbc") });
            StackPanel info = new()
            {
                Spacing = 2, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = string.IsNullOrEmpty(friendCode) ? "Friend code unavailable" : friendCode,
                        FontSize = 12, Opacity = 0.75 },
                    status
                }
            };
            Grid top = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            info.Margin = new Thickness(10, 0, 0, 0);
            top.Children.Add(avatar);
            Grid.SetColumn(info, 1);
            top.Children.Add(info);
            WrapPanel buttons = new() { HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var action in actions)
            {
                Button button = new() { Content = action.Title, Margin = new Thickness(4, 4, 0, 0), Padding = new Thickness(10, 5) };
                button.Click += async (_, _) => await Run(action.Action);
                buttons.Children.Add(button);
            }
            StackPanel card = new() { Spacing = 5, Children = { top } };
            if (actions.Length > 0) card.Children.Add(buttons);
            target.Children.Add(new Border
            {
                Padding = new Thickness(12), CornerRadius = new CornerRadius(12),
                Background = Brush.Parse("#30343d"), Child = card
            });
        }

        private async Task Change(string route, string id, bool? favorite = null)
        {
            if (favorite.HasValue)
                await NewtendoAccountClient.RequestAsync(HttpMethod.Post, route, new { id, favorite = favorite.Value });
            else
                await NewtendoAccountClient.RequestAsync(HttpMethod.Post, route, new { id });
            await LoadFriendsCore();
            _status.Text = "Friends updated.";
        }

        private Task AddFriend() => Run(async () =>
        {
            string input = (_code.Text ?? "").Trim().ToUpperInvariant();
            if (!Regex.IsMatch(input, @"^(?:SW[- ]?)?\d{4}[- ]?\d{4}[- ]?\d{4}$"))
            {
                _status.Text = "Enter a valid friend code.";
                return;
            }
            string digits = Regex.Replace(input, @"\D", "");
            string code = "SW-" + digits.Substring(0, 4) + "-" + digits.Substring(4, 4) + "-" + digits.Substring(8, 4);
            await NewtendoAccountClient.RequestAsync(HttpMethod.Post, "/api/friends/request", new { friend_code = code });
            _code.Text = "";
            await LoadFriendsCore();
            _requestsTab.IsSelected = true;
            _status.Text = "Friend request sent.";
        });

        private static JsonElement[] Entries(JsonElement data, string key) =>
            data.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.Array
                ? value.EnumerateArray().ToArray() : Array.Empty<JsonElement>();

        private static string Text(JsonElement data, string key) =>
            data.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

        private async Task LoadFriendsCore()
        {
            if (!NewtendoAccountClient.HasSocial)
                throw new InvalidOperationException("Sign out and sign in again to enable friend management.");
            JsonElement data = await NewtendoAccountClient.RequestAsync(HttpMethod.Get, "/api/friends");
            JsonElement[] friends = Entries(data, "friends");
            JsonElement[] incoming = Entries(data, "incoming");
            JsonElement[] outgoing = Entries(data, "outgoing");
            _friends.Children.Clear();
            _requests.Children.Clear();
            _friendsTab.Header = "Friends (" + friends.Length + ")";
            _requestsTab.Header = "Requests (" + incoming.Length + ")";
            foreach (JsonElement player in friends.OrderByDescending(p =>
                p.TryGetProperty("favorite", out JsonElement f) && f.ValueKind == JsonValueKind.True)
                .ThenByDescending(p => !string.IsNullOrEmpty(Text(p, "game")))
                .ThenBy(p => Text(p, "username")))
            {
                string id = Text(player, "id"), name = Text(player, "username"), game = Text(player, "game");
                bool favorite = player.TryGetProperty("favorite", out JsonElement f) && f.ValueKind == JsonValueKind.True;
                bool online = player.TryGetProperty("presence", out JsonElement presence) &&
                    presence.ValueKind == JsonValueKind.Object && presence.TryGetProperty("status", out JsonElement state) &&
                    state.ValueKind == JsonValueKind.Number ? state.GetInt32() > 0 : !string.IsNullOrEmpty(game);
                AddCard(_friends, (favorite ? "★ " : "") + name, Text(player, "friend_code"),
                    online ? (string.IsNullOrEmpty(game) ? "Online" : "Online · Playing " + game) : "Offline", online,
                    (favorite ? "Unfavorite" : "Favorite", () => Change("/api/friends/favorite", id, !favorite)),
                    ("Remove", () => Change("/api/friends/remove", id)));
            }
            if (friends.Length == 0)
                _friends.Children.Add(new TextBlock { Text = "No friends yet. Add someone using their friend code.", Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            if (incoming.Length > 0)
                _requests.Children.Add(new TextBlock { Text = "Incoming", FontWeight = FontWeight.SemiBold });
            foreach (JsonElement player in incoming)
            {
                string id = Text(player, "id");
                AddCard(_requests, Text(player, "username"), Text(player, "friend_code"), "Incoming request", null,
                    ("Accept", () => Change("/api/friends/accept", id)),
                    ("Decline", () => Change("/api/friends/decline", id)));
            }
            if (outgoing.Length > 0)
                _requests.Children.Add(new TextBlock { Text = "Sent", FontWeight = FontWeight.SemiBold });
            foreach (JsonElement player in outgoing)
                AddCard(_requests, Text(player, "username"), Text(player, "friend_code"), "Awaiting response", null);
            if (incoming.Length == 0 && outgoing.Length == 0)
                _requests.Children.Add(new TextBlock { Text = "No pending requests.", Opacity = 0.7 });
            _status.Text = "";
        }
    }
}
