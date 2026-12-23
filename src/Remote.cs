// Hallow Torrents 1.4 - what a phone page needs, in one place: the list, pause / resume one torrent, statistics. Used by the family pipe
// (Hallow Remote proxies it to your phone - REMOTE-CONTRACT.md has the exact commands and JSON) and by the web interface (/ui/).
// The pipe only answers this Windows user on this PC; the web interface needs a sign-in. Nothing here relaxes the VPN lock: a torrent
// added or resumed from a phone waits for the VPN like any other.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowTorrents
{
    public partial class Core
    {
        // 1.16: the settings this list uses (add-file checks the category name against them)
        public TorSettings Prefs { get { return S; } }
    }

    public static partial class RemoteApi
    {
        // a short, stable code for a torrent's state (Hallow's own state text stays in "state")
        public static string Code(TorrentView v)
        {
            switch (v.State)
            {
                case "Waiting for VPN": return "waiting-vpn";
                case "Paused": return "paused";
                case "Done (limit reached)": return "done";
                case "Done": return "done";
                case "Paused for game": return "game";
                case "Queued": return "queued";
                case "Downloading": return "downloading";
                case "Seeding": return "seeding";
                case "Getting info": return "metadata";
                case "Checking": return "checking";
                case "Error": return "error";
                default: return "starting";
            }
        }
        static double R(double d, int n) { return Math.Round(d, n); }

        // the list: name, progress, speeds, state and the VPN-locked flag (per torrent and for the whole engine)
        public static Dictionary<string, object> List(Core core, string game, List<TorrentView> views = null)
        {
            var vs = views ?? core.Snapshot(false); bool locked = !core.EngineUp;
            var list = new List<object>();
            foreach (var v in vs.OrderBy(x => x.Complete ? 1 : 0).ThenBy(x => x.Queue))
            {
                var x = core.Get(v.Id);
                list.Add(new Dictionary<string, object> {
                    { "hash", v.Id }, { "name", v.Name ?? "" }, { "progress", v.Complete ? 1.0 : R(Math.Max(0, Math.Min(100, v.Progress)) / 100.0, 4) },
                    { "downBps", v.DownRate }, { "upBps", v.UpRate }, { "state", v.State }, { "status", Code(v) }, { "category", v.Category ?? "" },
                    { "size", v.Size }, { "done", v.Done }, { "eta", !v.Complete && v.Eta.HasValue && v.Eta.Value.TotalSeconds < 8640000 ? (object)(long)v.Eta.Value.TotalSeconds : null },
                    { "seeds", v.Seeds }, { "peers", v.Leechs }, { "ratio", R(v.Ratio, 3) }, { "paused", v.Paused || (x != null && x.UserPaused) }, { "complete", v.Complete },
                    { "flagged", v.Flagged || v.Scan == "threats" }, { "vpnLocked", locked && !(x != null && x.UserPaused) }, { "forced", v.Forced } });   // 1.19: forced (added only)
                AddParsed((Dictionary<string, object>)list[list.Count - 1], v.Name, core.Pictures);   // 1.17: the clean name (fields added only)
            }
            return new Dictionary<string, object> {
                { "vpnLocked", locked }, { "held", core.Hold }, { "game", game }, { "downBps", core.TotalDown }, { "upBps", core.TotalUp },
                { "count", list.Count }, { "torrents", list }, { "slowMode", core.Prefs != null && core.Prefs.SlowMode } };   // 1.19: slowMode (added only)
        }

        public static Dictionary<string, object> Stats(Core core)
        {
            var st = core.Stats; var v = core.Snapshot(false);
            Func<long, long, double, double, long, Dictionary<string, object>> part = (down, up, seed, lockedS, blocked) => new Dictionary<string, object> {
                { "down", down }, { "up", up }, { "ratio", down > 0 ? R(up / (double)down, 3) : 0.0 }, { "seedSecs", (long)seed }, { "lockedSecs", (long)lockedS }, { "blocked", blocked } };
            return new Dictionary<string, object> {
                { "session", st == null ? null : part(st.SessionDown, st.SessionUp, st.SessionSeedSecs, st.SessionLockedSecs, st.SessionBlocked) },
                { "allTime", st == null ? null : part(st.Down, st.Up, st.SeedSecs, st.LockedSecs, st.Blocked) },
                { "since", st == null ? null : st.Since }, { "sessionStart", st == null ? null : Family.Time(st.SessionStart) },
                { "downBps", core.TotalDown }, { "upBps", core.TotalUp }, { "torrents", v.Count }, { "downloading", v.Count(x => !x.Complete) }, { "seeding", v.Count(x => x.State == "Seeding") },
                { "vpnLocked", !core.EngineUp }, { "blocklistRanges", core.BlocklistRanges } };
        }

        // a torrent by its info hash (40 / 64 hex, any case) or a unique start of it (8+ characters)
        public static Entry Find(Core core, string hash, out string error)
        {
            error = null; var h = (hash ?? "").Trim().ToLowerInvariant();
            if (h.Length < 8 || h.Any(ch => !Uri.IsHexDigit(ch))) { error = "give the torrent's info hash (from list)"; return null; }
            var all = core.All(); var exact = all.FirstOrDefault(e => e.Id == h); if (exact != null) return exact;
            var some = all.Where(e => e.Id.StartsWith(h, StringComparison.Ordinal)).ToList();
            if (some.Count == 1) return some[0];
            error = some.Count == 0 ? "no torrent with that hash" : "more than one torrent starts with that - give more of the hash";
            return null;
        }
        public static string PauseResume(Core core, string hash, bool pause)
        {
            string err; var x = Find(core, hash, out err); if (x == null) return "error " + err;
            if (pause) core.Pause(x.Id); else core.Resume(x.Id);
            return "ok " + Family.Json(new Dictionary<string, object> { { "hash", x.Id }, { "paused", pause }, { "vpnLocked", !core.EngineUp } });
        }

        // the pipe commands both the app and the headless host answer the same way (null = not one of these)
        // added (1.16): told about a torrent "add-file" put in the list (the app's "Torrent added" notice, the headless log)
        public static string Pipe(string cmd, string arg, Core core, string game, Action<Entry> added = null)
        {
            switch (cmd)
            {
                case "list": return "ok " + Family.Json(List(core, game));
                case "stats": return "ok " + Family.Json(Stats(core));
                case "pause": return arg.Length == 0 ? "error pause <hash> (or pause-all)" : PauseResume(core, arg, true);
                case "resume": return arg.Length == 0 ? "error resume <hash> (or resume-all)" : PauseResume(core, arg, false);
                case "files-status": return "ok " + Family.Json(FilesStatus(core));   // 1.15: for Hallow Files
                case "details": return arg.Length == 0 ? "error usage: details <hash> (from list)" : Details(core, arg);   // 1.16 (1.10's engine fields kept)
                case "remove": return Remove(core, arg);   // 1.16
                case "add-file": return AddFile(core, arg, added);   // 1.16
                case "poster": return Poster(core, arg);   // 1.17: a small JPEG of its poster for the phone
                case "force": return Force(core, arg);   // 1.19: start now (skip the queue) / back to the queue (Queue119.cs)
            }
            return null;
        }

        // ---------------- 1.16: Torrents on the phone (Hallow Remote 1.27) - one torrent's details, remove one, add a .torrent file's bytes
        static object Eta(TorrentView v) { return !v.Complete && v.Eta.HasValue && v.Eta.Value.TotalSeconds < 8640000 ? (object)(long)v.Eta.Value.TotalSeconds : null; }
        public const int MaxFiles = 200;
        // "details <hash>": what a phone's detail page shows. The save folder's last name only - never a full path.
        public static Dictionary<string, object> DetailsOf(TorrentView v, bool userPaused, bool locked)
        {
            string folder = null;
            try
            {
                var sp = (v.SavePath ?? "").TrimEnd('\\', '/');
                if (sp.Length > 0) { folder = System.IO.Path.GetFileName(sp); if (string.IsNullOrEmpty(folder)) folder = sp.TrimEnd(':'); }   // a drive root: its letter
            }
            catch { folder = null; }
            var files = (v.Files ?? new List<FileView>()).Take(MaxFiles).Select(f => (object)new Dictionary<string, object> {
                { "name", (f.Path ?? "").Replace('\\', '/') }, { "size", f.Length }, { "progress", v.Complete ? 1.0 : R(Math.Max(0, Math.Min(100, f.Progress)) / 100.0, 4) } }).ToList();
            var d = new Dictionary<string, object> {
                { "hash", v.Id }, { "name", v.Name ?? "" }, { "state", v.State }, { "status", Code(v) },
                { "progress", v.Complete ? 1.0 : R(Math.Max(0, Math.Min(100, v.Progress)) / 100.0, 4) }, { "size", v.Size }, { "done", v.Complete && v.Done == 0 ? v.Size : v.Done },
                { "down", v.DownRate }, { "up", v.UpRate }, { "downBps", v.DownRate }, { "upBps", v.UpRate }, { "downloaded", v.Down }, { "uploaded", v.Up },
                { "ratio", R(v.Ratio, 3) }, { "eta", Eta(v) }, { "peers", v.Leechs }, { "seeds", v.Seeds }, { "added", v.AddedAt }, { "completed", v.CompletedAt },
                { "category", v.Category ?? "" }, { "folder", folder }, { "paused", v.Paused || userPaused }, { "complete", v.Complete },
                { "flagged", v.Flagged || v.Scan == "threats" }, { "vpnLocked", locked && !userPaused }, { "files", files }, { "forced", v.Forced } };   // 1.19: forced (added only)
            var n = (v.Files ?? new List<FileView>()).Count; if (n > MaxFiles) d["moreFiles"] = n - MaxFiles;
            AddParsed(d, v.Name, null);   // 1.17: the clean name (fields added only)
            return d;
        }
        public static string Details(Core core, string hash)
        {
            string err; var x = Find(core, hash, out err); if (x == null) return "error " + err;
            var v = core.Snapshot(true).FirstOrDefault(q => q.Id == x.Id); if (v == null) return "error no torrent with that hash";
            var d = DetailsOf(v, x.UserPaused, !core.EngineUp);
            // 1.10's "details" (why a magnet is stuck): its engine fields stay, without clashing with the ones above
            // (MonoTorrent's own state is "engineState" now - "state" is Hallow's text, like list)
            try
            {
                var old = core.Details(x.Id);
                if (old != null) foreach (var kv in old) { var k = kv.Key == "state" ? "engineState" : kv.Key; if (!d.ContainsKey(k)) d[k] = kv.Value; }
            }
            catch { }
            return "ok " + Family.Json(d);
        }
        // "remove <hash> [--files]": with --files the downloaded data goes to the Recycle Bin (Core.Recycle - never a permanent delete)
        public static string Remove(Core core, string arg)
        {
            var files = System.Text.RegularExpressions.Regex.IsMatch(" " + arg + " ", @"\s--files\s", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var hash = System.Text.RegularExpressions.Regex.Replace(" " + arg + " ", @"\s--files(?=\s)", " ", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            if (hash.Length == 0) return "error usage: remove <hash> [--files] (files go to the Recycle Bin)";
            string err; var x = Find(core, hash, out err); if (x == null) return "error " + err;
            var problem = core.Remove(x.Id, files).Result;
            if (core.Get(x.Id) != null) return "error " + (problem ?? "it couldn't be removed");
            var d = new Dictionary<string, object> { { "hash", x.Id }, { "removed", true }, { "files", files } };
            if (problem != null) d["problem"] = problem;   // it left the list, but the files couldn't all go to the Recycle Bin
            return "ok " + Family.Json(d);
        }
        public const int MaxTorrentFile = 4 * 1024 * 1024;
        // is it a .torrent? (bencoded, with an info dictionary MonoTorrent can read) - nothing is written anywhere
        public static bool IsTorrent(byte[] data)
        {
            if (data == null || data.Length < 2 || data.Length > MaxTorrentFile || data[0] != (byte)'d') return false;
            try { using (var ms = new System.IO.MemoryStream(data, false)) return MonoTorrent.Torrent.Load(ms) != null; } catch { return false; }
        }
        // "add-file <base64 of the .torrent bytes> [--category <name>]": straight in (no Add window), the same reply as "add". Like every
        // add, it waits in the list for the VPN.
        public static string AddFile(Core core, string arg, Action<Entry> added)
        {
            arg = (arg ?? "").Trim();
            var i = arg.IndexOf(' '); var b64 = i < 0 ? arg : arg.Substring(0, i); var rest = i < 0 ? "" : arg.Substring(i).Trim();
            if (b64.Length == 0) return "error usage: add-file <base64 of the .torrent file> [--category <name>]";
            string category = null;
            if (rest.Length > 0)
            {
                var m = System.Text.RegularExpressions.Regex.Match(rest, @"^--category(?:\s+(.*))?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline);
                if (!m.Success) return "error usage: add-file <base64 of the .torrent file> [--category <name>]";
                category = m.Groups[1].Success ? m.Groups[1].Value.Trim().Trim('"') : "";
                if (category.Length == 0) return "error --category needs a name";
            }
            if (b64.Length > (MaxTorrentFile / 3 + 1) * 4) return "error that .torrent file is too big (4 MB at most)";
            byte[] data; try { data = Convert.FromBase64String(b64); } catch { return "error that isn't a .torrent file"; }
            if (data.Length > MaxTorrentFile) return "error that .torrent file is too big (4 MB at most)";
            if (!IsTorrent(data)) return "error that isn't a .torrent file";
            var s = core.Prefs;
            if (category != null) { var c = s.Cat(category); if (c == null) return "error no category called " + category + " (" + string.Join(", ", s.Categories.Select(q => q.Name)) + ")"; category = c.Name; }
            string err; var x = core.AddTorrentBytes(data, null, category, true, out err);
            if (x == null) return "error " + err;
            if (added != null) try { added(x); } catch { }
            return "ok " + Family.Json(new Dictionary<string, object> { { "id", x.Id }, { "asking", false }, { "category", x.Category }, { "vpnLocked", !core.EngineUp } });
        }
        // 1.15: "files-status" - for Hallow Files' torrent badges: each torrent's top-level file / folder on disk (savePath + name, so Files
        // can match it in the folder it shows), its state and progress, speeds and eta. Read only. Hallow Files keeps the answer in memory
        // only (never in its status.json or a log).
        public static Dictionary<string, object> FilesStatus(Core core)
        {
            return FilesStatus(core.Snapshot(false), id => core.RootOf(id), id => { var x = core.Get(id); return x != null && x.UserPaused; });
        }
        public static Dictionary<string, object> FilesStatus(List<TorrentView> views, Func<string, string> rootOf, Func<string, bool> userPaused)
        {
            var list = new List<object>();
            foreach (var v in (views ?? new List<TorrentView>()).OrderBy(x => x.Complete ? 1 : 0).ThenBy(x => x.Queue))
            {
                string root = null; try { root = rootOf(v.Id); } catch { }
                if (string.IsNullOrWhiteSpace(root)) continue;
                root = root.TrimEnd('\\', '/');
                string folder, name;
                try { folder = System.IO.Path.GetDirectoryName(root); name = System.IO.Path.GetFileName(root); } catch { continue; }
                if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(name)) continue;
                bool up = false; try { up = userPaused(v.Id); } catch { }
                list.Add(new Dictionary<string, object> {
                    { "hash", v.Id }, { "name", name }, { "savePath", folder }, { "state", v.State }, { "status", Code(v) },
                    { "progress", v.Complete ? 1.0 : R(Math.Max(0, Math.Min(100, v.Progress)) / 100.0, 4) }, { "downBps", v.DownRate }, { "upBps", v.UpRate },
                    { "eta", !v.Complete && v.Eta.HasValue && v.Eta.Value.TotalSeconds < 8640000 ? (object)(long)v.Eta.Value.TotalSeconds : null },
                    { "paused", v.Paused || up }, { "complete", v.Complete } });
            }
            return new Dictionary<string, object> { { "count", list.Count }, { "torrents", list } };
        }
        // 1.8: "categories" - your category names only (never their folders or rules), in Settings order, for a phone's add-magnet picker
        public static string Categories(IEnumerable<Category> cats)
        {
            var names = (cats ?? Enumerable.Empty<Category>()).Where(c => c != null && !string.IsNullOrWhiteSpace(c.Name)).Select(c => c.Name).ToList();
            return "ok " + Family.Json(new Dictionary<string, object> { { "categories", names }, { "count", names.Count } });
        }
        // 1.8: "search ... --client <id>" / "search-add <id> --client <id>": whose search it is (a phone, a Hub...). Takes it out of arg;
        // null when not given (the shared default set, as before). error is set when it's there but not 1-64 of A-Z a-z 0-9 . _ : -
        public static string TakeClient(ref string arg, out string error)
        {
            error = null;
            var m = System.Text.RegularExpressions.Regex.Match(" " + arg + " ", @"\s--client(?:\s+(\S*))?(?=\s)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            var c = m.Groups[1].Success ? m.Groups[1].Value.Trim('"') : "";
            arg = (" " + arg + " ").Remove(m.Index, m.Length).Trim();
            if (!SearchEngine.ValidClient(c)) { error = "--client needs a name: 1-64 letters, digits, . _ : or -"; return null; }
            return c;
        }
        // "add <magnet> [--category <c>] [--direct]": --direct adds straight away (no Add window on the PC - what a phone wants)
        public static bool TakeDirect(ref string arg)
        {
            var m = System.Text.RegularExpressions.Regex.Match(" " + arg + " ", @"\s--direct(?=\s)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            arg = (" " + arg + " ").Remove(m.Index, m.Length).Trim(); return true;
        }
    }
}
