using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Ryujinx.Common.Configuration;

namespace Ryujinx.Ava.UI.Helpers
{
    // Windows DPAPI binds the saved session to the current Windows user.
    internal static class NewtendoSessionStore
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Blob { public int Length; public IntPtr Data; }

        [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CryptProtectData(ref Blob input, string description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [DllImport("crypt32.dll", SetLastError = true)]
        private static extern bool CryptUnprotectData(ref Blob input, IntPtr description, IntPtr entropy,
            IntPtr reserved, IntPtr prompt, int flags, out Blob output);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static string FilePath => Path.Combine(AppDataManager.BaseDirPath, "newtendo", "session.bin");

        private static byte[] Transform(byte[] data, bool protect)
        {
            IntPtr memory = Marshal.AllocHGlobal(data.Length);
            Blob output = default;
            try
            {
                Marshal.Copy(data, 0, memory, data.Length);
                Blob input = new() { Length = data.Length, Data = memory };
                bool ok = protect
                    ? CryptProtectData(ref input, "Newtendo session", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output)
                    : CryptUnprotectData(ref input, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out output);
                if (!ok) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                byte[] result = new byte[output.Length];
                Marshal.Copy(output.Data, result, 0, result.Length);
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(memory);
                if (output.Data != IntPtr.Zero) LocalFree(output.Data);
            }
        }

        public static void Save(string origin, string token)
        {
            if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(token)) return;
            try
            {
                byte[] encrypted = Transform(Encoding.UTF8.GetBytes(origin + "\n" + token), true);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllBytes(FilePath + ".tmp", encrypted);
                File.Move(FilePath + ".tmp", FilePath, true);
            }
            catch (Exception) { /* Sign-in still works if storage is unavailable. */ }
        }

        public static string Load(string origin)
        {
            if (!OperatingSystem.IsWindows()) return null;
            try
            {
                if (!File.Exists(FilePath)) return null;
                string[] parts = Encoding.UTF8.GetString(Transform(File.ReadAllBytes(FilePath), false)).Split('\n', 2);
                return parts.Length == 2 && parts[0] == origin ? parts[1] : null;
            }
            catch (Exception) { return null; }
        }

        public static void SaveIdentity(string origin, string username, string friendCode, string pid)
        {
            if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(username) ||
                username.Contains('\n') || (friendCode?.Contains('\n') ?? false) || (pid?.Contains('\n') ?? false)) return;
            try
            {
                byte[] encrypted = Transform(Encoding.UTF8.GetBytes(origin + "\n" + username + "\n" + (friendCode ?? "") + "\n" + (pid ?? "")), true);
                File.WriteAllBytes(FilePath + ".identity", encrypted);
            }
            catch (Exception) { }
        }

        public static (string Username, string FriendCode, string Pid) LoadIdentity(string origin)
        {
            if (!OperatingSystem.IsWindows()) return (null, null, null);
            try
            {
                string[] parts = Encoding.UTF8.GetString(Transform(File.ReadAllBytes(FilePath + ".identity"), false)).Split('\n');
                return (parts.Length == 3 || parts.Length == 4) && parts[0] == origin
                    ? (parts[1], parts[2], parts.Length == 4 ? parts[3] : null) : (null, null, null);
            }
            catch (Exception) { return (null, null, null); }
        }

        public static void SaveNex(string origin, string token, DateTime refreshAt)
        {
            if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(token)) return;
            try
            {
                string data = origin + "\n" + token + "\n" + refreshAt.ToUniversalTime().Ticks;
                File.WriteAllBytes(FilePath + ".nex", Transform(Encoding.UTF8.GetBytes(data), true));
            }
            catch (Exception) { }
        }

        public static (string Token, DateTime RefreshAt) LoadNex(string origin)
        {
            if (!OperatingSystem.IsWindows()) return (null, DateTime.MinValue);
            try
            {
                string[] parts = Encoding.UTF8.GetString(Transform(File.ReadAllBytes(FilePath + ".nex"), false)).Split('\n');
                if (parts.Length == 3 && parts[0] == origin && parts[1].StartsWith("ntn2.", StringComparison.Ordinal) &&
                    long.TryParse(parts[2], out long ticks))
                    return (parts[1], new DateTime(ticks, DateTimeKind.Utc));
            }
            catch (Exception) { }
            return (null, DateTime.MinValue);
        }

        public static void Delete()
        {
            if (!OperatingSystem.IsWindows()) return;
            try { File.Delete(FilePath); File.Delete(FilePath + ".identity"); File.Delete(FilePath + ".nex"); } catch (Exception) { }
        }
    }
}
