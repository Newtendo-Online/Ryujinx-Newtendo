using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Ryujinx.Ava.UI.Helpers
{
    internal static class NewtendoActivity
    {
        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static readonly Timer Heartbeat = new(state => { _ = PublishAsync(); }, null, Timeout.Infinite, Timeout.Infinite);
        private static string _game;
        private static int _generation;
        private static int _recordedGeneration = -1;
        private static int _started;

        public static void Start()
        {
            if (Interlocked.Exchange(ref _started, 1) != 0) return;
            NewtendoAccountClient.SessionChanged += UpdateHeartbeat;
            UpdateHeartbeat();
        }

        private static void UpdateHeartbeat()
        {
            if (!string.IsNullOrEmpty(NewtendoAccountClient.Username) && NewtendoAccountClient.HasActivity)
                Heartbeat.Change(TimeSpan.Zero, TimeSpan.FromSeconds(30));
            else
                Heartbeat.Change(Timeout.Infinite, Timeout.Infinite);
        }

        public static void SetGame(string game)
        {
            Volatile.Write(ref _game, game);
            Interlocked.Increment(ref _generation);
            _ = PublishAsync();
        }

        private static async Task PublishAsync()
        {
            await Gate.WaitAsync();
            try
            {
                if (!NewtendoAccountClient.HasActivity || string.IsNullOrEmpty(NewtendoAccountClient.Username)) return;
                string game = Volatile.Read(ref _game);
                int generation = Volatile.Read(ref _generation);
                await NewtendoAccountClient.RequestAsync(HttpMethod.Put, "/api/presence", new { game = game ?? "", online = true });
                if (game != null && _recordedGeneration != generation)
                {
                    await NewtendoAccountClient.RequestAsync(HttpMethod.Post, "/api/history", new { game });
                    _recordedGeneration = generation;
                }
            }
            catch (Exception) { /* Network failures must never interrupt a game. */ }
            finally { Gate.Release(); }
        }
    }
}
