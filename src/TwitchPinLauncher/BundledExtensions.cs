using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace TwitchPinLauncher
{
    internal static class BundledExtensions
    {
        internal static void EnsureInstalled(string extensionsRoot)
        {
            extensionsRoot = Path.GetFullPath(extensionsRoot);
            var installRoot = Path.GetDirectoryName(extensionsRoot);
            var target = Path.Combine(extensionsRoot, "7TV");
            RejectLink(extensionsRoot);
            RejectLink(target);
            if (Directory.Exists(target))
            {
                var path = Path.Combine(target, "manifest.json");
                if (File.Exists(path))
                {
                    var manifest = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
                    if (!manifest.ContainsKey("name") || (string)manifest["name"] != "7TV")
                        throw new IOException("Extensions\\7TV 不是 7TV，為避免覆蓋已取消更新。");
                    Version existing;
                    if (manifest.ContainsKey("version") && Version.TryParse((string)manifest["version"], out existing)
                        && existing > new Version("1.10.2")) return;
                }
                else if (Directory.GetFileSystemEntries(target).Length > 0)
                    throw new IOException("Extensions\\7TV 有無法辨識的內容，為避免覆蓋已取消更新。");
            }
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("bundled.7tv.zip"))
            {
                if (stream == null) throw new InvalidDataException("程式缺少內建 7TV 套件。");
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    Validate(archive);
                    bool matches = Directory.Exists(target);
                    if (matches)
                    {
                        foreach (var entry in archive.Entries)
                        {
                            if (entry.FullName.EndsWith("/")) continue;
                            var file = Path.Combine(target, entry.FullName);
                            if (!File.Exists(file) || !Equal(entry, file)) { matches = false; break; }
                        }
                    }
                    if (matches) return;
                    var stage = Path.Combine(installRoot, ".7tv-stage-" + Guid.NewGuid().ToString("N"));
                    var backup = Path.Combine(installRoot, "ExtensionBackups", "7TV-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(stage);
                    foreach (var entry in archive.Entries)
                    {
                        var destination = Path.GetFullPath(Path.Combine(stage, entry.FullName));
                        if (!destination.StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("7TV 套件路徑不正確。");
                        if (entry.FullName.EndsWith("/")) { Directory.CreateDirectory(destination); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        entry.ExtractToFile(destination);
                        if (!Equal(entry, destination)) throw new IOException("7TV 檔案驗證失敗。");
                    }
                    Directory.CreateDirectory(extensionsRoot);
                    Activate(stage, target, backup);
                }
            }
        }

        private static void RejectLink(string path)
        {
            if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("7TV 更新目的地是連結，為避免修改其他位置已取消更新。");
        }

        private static void Validate(ZipArchive archive)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith("/") || name.Contains(":") || name.Contains("../") || !names.Add(name))
                    throw new InvalidDataException("7TV 套件含有不支援的路徑。");
                total += entry.Length;
                if (entry.Length > 20 * 1024 * 1024 || total > 50 * 1024 * 1024)
                    throw new InvalidDataException("7TV 套件過大。");
            }
            foreach (var required in new[] { "manifest.json", "background.js", "site.js", "popup.html", "twitchpin-locale/dictionary.js", "twitchpin-locale/translate.js" })
                if (!names.Contains(required)) throw new InvalidDataException("7TV 套件缺少必要檔案。");
        }

        private static bool Equal(ZipArchiveEntry entry, string file)
        {
            using (var sha = SHA256.Create())
            using (var input = entry.Open())
            using (var installed = File.OpenRead(file))
                return BitConverter.ToString(sha.ComputeHash(input)) == BitConverter.ToString(sha.ComputeHash(installed));
        }

        internal static void Activate(string stage, string target, string backup)
        {
            var previous = Directory.Exists(target);
            if (previous)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                Directory.Move(target, backup);
            }
            try { Directory.Move(stage, target); }
            catch
            {
                if (previous) Directory.Move(backup, target);
                throw;
            }
        }
    }
}
