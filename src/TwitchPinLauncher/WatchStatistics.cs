using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

namespace TwitchPinLauncher
{
    internal sealed class WatchRecord
    {
        public string ProfileId { get; set; }
        public string Channel { get; set; }
        public string Account { get; set; }
        public double Seconds { get; set; }
    }

    internal sealed class WatchStatistics
    {
        private readonly string path;
        private readonly Dictionary<string, WatchRecord> records = new Dictionary<string, WatchRecord>();
        private readonly Dictionary<string, double> sessions = new Dictionary<string, double>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        public string Error { get; private set; }
        private bool dirty;
        private bool loadFailed;

        public WatchStatistics(string path)
        {
            this.path = path;
            try
            {
                if (!File.Exists(path)) return;
                foreach (var record in json.Deserialize<List<WatchRecord>>(File.ReadAllText(path)))
                {
                    if (record == null || String.IsNullOrEmpty(record.ProfileId) || String.IsNullOrEmpty(record.Channel)
                        || Double.IsNaN(record.Seconds) || Double.IsInfinity(record.Seconds) || record.Seconds < 0) continue;
                    records[Key(record.ProfileId, record.Channel, record.Account)] = record;
                }
            }
            catch
            {
                Error = "統計檔讀取失敗，原檔保留，暫停寫入。";
                loadFailed = true;
            }
        }

        private static string Key(string profile, string channel, string account)
        {
            return profile + "|" + channel + "|" + (account ?? "");
        }

        public WatchRecord Get(string profile, string channel, string account)
        {
            var key = Key(profile, channel, account);
            WatchRecord record;
            if (!records.TryGetValue(key, out record))
            {
                record = new WatchRecord { ProfileId = profile, Channel = channel, Account = account ?? "" };
                records[key] = record;
            }
            return record;
        }

        public double Session(WatchRecord record)
        {
            double value;
            return sessions.TryGetValue(Key(record.ProfileId, record.Channel, record.Account), out value) ? value : 0;
        }

        public void Add(WatchRecord record, double seconds)
        {
            if (seconds > 0 && seconds <= 10)
            {
                var key = Key(record.ProfileId, record.Channel, record.Account);
                sessions[key] = Session(record) + seconds;
                record.Seconds += seconds;
                dirty = true;
            }
        }

        public string Snapshot()
        {
            var rows = new List<object>();
            foreach (var record in records.Values)
                rows.Add(new { profileId = record.ProfileId, channel = record.Channel, account = record.Account,
                    sessionSeconds = Session(record), totalSeconds = record.Seconds });
            return json.Serialize(new { type = "watch-statistics", rows = rows, error = Error });
        }

        public void Save()
        {
            if (!dirty || loadFailed) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temporary = path + ".tmp";
                File.WriteAllText(temporary, json.Serialize(new List<WatchRecord>(records.Values)));
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
                dirty = false;
                Error = null;
            }
            catch { Error = "統計尚未寫入磁碟，將自動重試。"; }
        }

        public static string Duration(double seconds)
        {
            return ((long)seconds / 3600).ToString("00", CultureInfo.InvariantCulture) + ":"
                + ((long)seconds / 60 % 60).ToString("00", CultureInfo.InvariantCulture) + ":"
                + ((long)seconds % 60).ToString("00", CultureInfo.InvariantCulture);
        }
    }
}
