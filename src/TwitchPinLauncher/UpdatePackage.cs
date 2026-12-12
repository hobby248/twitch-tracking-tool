using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace TwitchPinLauncher
{
    internal sealed class UpdateJob
    {
        public int ParentId { get; set; }
        public long ParentStarted { get; set; }
        public string Target { get; set; }
        public string Zip { get; set; }
        public string Hash { get; set; }
        public string Version { get; set; }
        public string LaunchName { get; set; }
    }

    internal static class UpdatePackage
    {
        internal static readonly string[] Required = { "Twitch 追台工具.exe", "Microsoft.Web.WebView2.Core.dll",
            "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll", "TwitchUpdater.exe" };
        private static readonly HashSet<string> Allowed = new HashSet<string>(Required, StringComparer.OrdinalIgnoreCase)
        { "TwitchPin.exe", "README.md", "CHANGELOG.md", "VERIFICATION.md", "UPDATES.md" };

        internal static Version ParseVersion(string text)
        {
            if (!Regex.IsMatch(text ?? "", @"^v?\d+\.\d+\.\d+$")) throw new InvalidDataException("版本格式不正確。");
            return new Version(text.TrimStart('v'));
        }

        internal static string HashFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var file = File.OpenRead(path)) return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }

        internal static void Extract(string zip, string destination, string hash, string version)
        {
            if (!Regex.IsMatch(hash ?? "", "^[a-fA-F0-9]{64}$") || !String.Equals(HashFile(zip), hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("更新檔 SHA-256 驗證失敗。");
            Directory.CreateDirectory(destination);
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            using (var archive = ZipFile.OpenRead(zip))
            {
                foreach (var entry in archive.Entries)
                {
                    if (!Allowed.Contains(entry.FullName) || !found.Add(entry.FullName))
                        throw new InvalidDataException("更新包包含不支援或重複的檔案：" + entry.FullName);
                    total += entry.Length;
                    if (entry.Length > 100 * 1024 * 1024 || total > 200 * 1024 * 1024)
                        throw new InvalidDataException("更新包超過大小上限。");
                    entry.ExtractToFile(Path.Combine(destination, entry.FullName));
                }
            }
            foreach (var name in Required)
                if (!found.Contains(name)) throw new InvalidDataException("更新包缺少 " + name);
            var expected = ParseVersion(version);
            var actual = new Version(FileVersionInfo.GetVersionInfo(Path.Combine(destination, Required[0])).FileVersion);
            if (actual.Major != expected.Major || actual.Minor != expected.Minor || actual.Build != expected.Build)
                throw new InvalidDataException("程式檔版本與 Release 不符。");
        }

        internal static void Install(string staged, string target, string backup)
        {
            Directory.CreateDirectory(backup);
            var names = new List<string>();
            foreach (var file in Directory.GetFiles(staged))
            {
                var name = Path.GetFileName(file);
                if (!Allowed.Contains(name)) throw new InvalidDataException("不允許替換 " + name);
                names.Add(name);
            }
            // Keep the legacy executable synchronized without changing the launch path.
            if (File.Exists(Path.Combine(target, "TwitchPin.exe")) && !names.Contains("TwitchPin.exe"))
            {
                File.Copy(Path.Combine(staged, Required[0]), Path.Combine(staged, "TwitchPin.exe"));
                names.Add("TwitchPin.exe");
            }
            var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in names)
                if (File.Exists(Path.Combine(target, name)))
                {
                    File.Copy(Path.Combine(target, name), Path.Combine(backup, name), false);
                    existing.Add(name);
                }
            var changed = new List<string>();
            try
            {
                foreach (var name in names)
                {
                    changed.Add(name);
                    File.Copy(Path.Combine(staged, name), Path.Combine(target, name), true);
                }
            }
            catch (Exception failure)
            {
                var errors = new List<Exception> { failure };
                foreach (var name in changed)
                {
                    try
                    {
                        if (existing.Contains(name)) File.Copy(Path.Combine(backup, name), Path.Combine(target, name), true);
                        else if (File.Exists(Path.Combine(target, name))) File.Delete(Path.Combine(target, name));
                    }
                    catch (Exception rollback) { errors.Add(rollback); }
                }
                throw new AggregateException("更新失敗，已嘗試還原。備份位置：" + backup, errors);
            }
        }
    }
}
