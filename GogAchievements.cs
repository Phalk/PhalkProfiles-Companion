using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace PhalkProfilesStandalone
{
    static class GogAchievements
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr statement);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_column_bytes(IntPtr statement, int column);
        static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes(value + "\0"); }
        static string Column(IntPtr statement, int column) {
            IntPtr p = sqlite3_column_text(statement, column); if (p == IntPtr.Zero) return null;
            int length = sqlite3_column_bytes(statement, column); var bytes = new byte[length]; Marshal.Copy(p, bytes, 0, length); return Encoding.UTF8.GetString(bytes);
        }
        static string Database { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"GOG.com\Galaxy\storage\galaxy-2.0.db"); } }
        public static string CacheVersion() {
            var result = new StringBuilder(":gog");
            foreach (string path in new[] { Database, Database + "-wal" }) {
                if (!File.Exists(path)) { result.Append(":none"); continue; }
                var f = new FileInfo(path); result.Append(":").Append(f.LastWriteTimeUtc.Ticks).Append(":").Append(f.Length);
            }
            return result.ToString();
        }
        public static void AddToPayload(string id, Dictionary<string, object> payload) {
            ulong product;
            if (!UInt64.TryParse(id, out product) || product == 0 || !File.Exists(Database)) return;
            IntPtr db = IntPtr.Zero, statement = IntPtr.Zero;
            try {
                if (sqlite3_open_v2(Utf8(Database), out db, 1, IntPtr.Zero) != 0) return;
                // A single local Galaxy user avoids attributing another account's achievements.
                string query = "SELECT a.apikey, l.name, l.description, u.isUnlocked, u.unlockTime, a.rarity " +
                    "FROM Achievements a JOIN UserAchievements u ON u.gameReleaseKey=a.gameReleaseKey AND u.apikey=a.apikey " +
                    "JOIN LocalizedAchievements l ON l.gameReleaseKey=a.gameReleaseKey AND l.apikey=a.apikey AND l.languageId=(SELECT la.languageId FROM LocalizedAchievements la LEFT JOIN Languages lang ON lang.id=la.languageId WHERE la.gameReleaseKey=a.gameReleaseKey AND la.apikey=a.apikey ORDER BY CASE WHEN lang.code='pt-BR' THEN 0 WHEN lang.code='en-US' THEN 1 ELSE 2 END, la.languageId LIMIT 1) " +
                    "WHERE a.gameReleaseKey='gog_" + product.ToString(CultureInfo.InvariantCulture) + "' AND (SELECT COUNT(*) FROM Users)=1 AND u.userId=(SELECT id FROM Users LIMIT 1)";
                if (sqlite3_prepare_v2(db, Utf8(query), -1, out statement, IntPtr.Zero) != 0) return;
                var entries = new List<object>(); var seen = new HashSet<string>(StringComparer.Ordinal); int status;
                while ((status = sqlite3_step(statement)) == 100) {
                    string key = Column(statement, 0), name = Column(statement, 1), state = Column(statement, 3);
                    if (String.IsNullOrWhiteSpace(key) || String.IsNullOrWhiteSpace(name) || (state != "0" && state != "1") || !seen.Add(key)) return;
                    bool unlocked = state == "1";
                    var item = new Dictionary<string, object> { { "id", key }, { "name", name }, { "description", Column(statement, 2) ?? "" }, { "unlocked", unlocked } };
                    DateTime when;
                    if (unlocked && DateTime.TryParse(Column(statement, 4), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when)) item["unlockTimeUtc"] = when.ToString("o");
                    double rarity;
                    if (Double.TryParse(Column(statement, 5), NumberStyles.Float, CultureInfo.InvariantCulture, out rarity) && rarity >= 0 && rarity <= 100) item["globalPercentUnlocked"] = rarity;
                    entries.Add(item);
                }
                if (status != 101 || entries.Count == 0) return;
                // Definitions and progress may be only partly cached; send known entries without inferring a total.
                payload["achievements"] = entries;
            } catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is IOException || ex is UnauthorizedAccessException) { }
            finally { if (statement != IntPtr.Zero) sqlite3_finalize(statement); if (db != IntPtr.Zero) sqlite3_close(db); }
        }
    }
}
