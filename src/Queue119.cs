// Hallow Torrents 1.19 - queue and limits, the parts without a window (the app and the headless copy use them the same way):
//   * Slow mode: one switch that puts two limits (Settings > Downloads, 1000 / 100 KB/s at first) on top of everything else - the
//     lowest of your overall limits, the schedule, the game limit and slow mode applies. Ctrl+L or the status bar in the window,
//     pipe "slow [on|off|toggle|status]", status.json "slowMode".
//   * Start now (force start): a download that runs straight away, on top of "downloads at once" (Plan.Running); Pause ends it.
//     Pipe "force <hash> [on|off]", the Web API's torrents/setForceStart, "forced" in list / details.
//   * Where a queued download is in line ("2nd in line"), and the words for an empty list.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowTorrents
{
    public static class SlowModes
    {
        public const int DefaultDown = 1000, DefaultUp = 100, Max = 1000000;
        // older settings files have no limits (0): the defaults. Slow mode with "no limit" would do nothing, so 1 KB/s is the least.
        public static void Fix(TorSettings s)
        {
            if (s.SlowDownKBps <= 0 && s.SlowUpKBps <= 0) { s.SlowDownKBps = DefaultDown; s.SlowUpKBps = DefaultUp; }
            if (s.SlowDownKBps < 1) s.SlowDownKBps = 1; if (s.SlowDownKBps > Max) s.SlowDownKBps = Max;
            if (s.SlowUpKBps < 1) s.SlowUpKBps = 1; if (s.SlowUpKBps > Max) s.SlowUpKBps = Max;
        }
        // what slow mode adds to the limits right now (0 = nothing; Scheduler.Min takes the lowest that isn't 0)
        public static int Down(TorSettings s) { return s != null && s.SlowMode ? Math.Max(1, s.SlowDownKBps) : 0; }
        public static int Up(TorSettings s) { return s != null && s.SlowMode ? Math.Max(1, s.SlowUpKBps) : 0; }
        public static string Kb(int kbps) { return kbps >= 1000 && kbps % 100 == 0 ? (kbps / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " MB/s" : kbps + " KB/s"; }
        public static string Text(TorSettings s) { return "Slow mode " + (s.SlowMode ? "on" : "off") + " - ↓ " + Kb(s.SlowDownKBps) + "  ↑ " + Kb(s.SlowUpKBps); }
        public static Dictionary<string, object> Json(TorSettings s)
        {
            return new Dictionary<string, object> { { "slow", s.SlowMode }, { "downKBps", s.SlowDownKBps }, { "upKBps", s.SlowUpKBps } };
        }
        // "slow" (toggle), "slow on" / "off" / "toggle", "slow status" (no change). change runs the edit where settings are changed
        // (the app's UI thread, the headless host's lock) and saves.
        public static string Pipe(string cmd, string arg, TorSettings s, Action<Action> change)
        {
            if (cmd != "slow") return null;
            var a = (arg ?? "").Trim().ToLowerInvariant();
            bool? want = a.Length == 0 || a == "toggle" ? !s.SlowMode : a == "on" ? true : a == "off" ? false : (bool?)null;
            if (a == "status") return "ok " + Family.Json(Json(s));
            if (want == null) return "error usage: slow [on|off|toggle|status] (no argument = toggle)";
            var w = want.Value; change(() => s.SlowMode = w);
            return "ok " + Family.Json(Json(s));
        }
    }

    public static class QueueLine
    {
        // each queued download's place in line (1 = next to start), in queue order
        public static Dictionary<string, int> Waiting(IEnumerable<TorrentView> views)
        {
            var r = new Dictionary<string, int>(); int n = 0;
            foreach (var v in (views ?? new TorrentView[0]).Where(x => x.State == "Queued" && !x.Complete).OrderBy(x => x.Queue)) r[v.Id] = ++n;
            return r;
        }
        public static string Nth(int n)
        {
            var t = n % 100; var suf = t >= 11 && t <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th";
            return n + suf;
        }
        // the state cell: "Queued · 2nd" for a queued download, the state as it is otherwise
        public static string State(TorrentView v, Dictionary<string, int> waiting)
        {
            int n; if (v != null && v.State == "Queued" && waiting != null && waiting.TryGetValue(v.Id, out n)) return "Queued · " + Nth(n);
            return v == null ? "" : v.State ?? "";
        }
        // the details pane's Queue line
        public static string Detail(TorrentView v, Dictionary<string, int> waiting, int maxActive)
        {
            if (v.Complete) return "#" + v.Queue + " · finished";
            if (v.Forced) return "#" + v.Queue + " · started now - skips the queue";
            int n; if (v.State == "Queued" && waiting != null && waiting.TryGetValue(v.Id, out n)) return "#" + v.Queue + " · " + Nth(n) + " in line (" + maxActive + " at once)";
            return "#" + v.Queue;
        }
    }

    // the words for an empty Transfers list (the window draws them, with Add buttons or "Clear filters")
    public class EmptyWords { public string Title, Line; public bool Clear, Add; }
    public static class EmptyList
    {
        public static EmptyWords For(int total, string kind, string state, string search)
        {
            if (total == 0) return new EmptyWords { Title = "No torrents yet", Line = "Add a .torrent file or a magnet link - or drop one on this window. Everything waits for your VPN.", Add = true };
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(kind) && kind != "All") parts.Add(kind);
            if (!string.IsNullOrEmpty(state) && state != "All") parts.Add(state);
            var q = (search ?? "").Trim();
            var where = parts.Count == 0 ? "" : " in " + string.Join(" · ", parts);
            var title = q.Length > 0 ? "Nothing" + where + " matches \u201C" + (q.Length > 40 ? q.Substring(0, 40) + "..." : q) + "\u201D" : "Nothing" + where + " right now";
            return new EmptyWords { Title = title, Line = total + (total == 1 ? " torrent is" : " torrents are") + " hidden by the filters. Clear them (Esc) to see everything.", Clear = true };
        }
    }

    public static partial class RemoteApi
    {
        // "force <hash> [on|off]": start it now without waiting for its turn (on, the default), or back to the queue (off)
        public static string Force(Core core, string arg)
        {
            var p = (arg ?? "").Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0 || p.Length > 2) return "error usage: force <hash> [on|off]";
            var mode = p.Length == 2 ? p[1].ToLowerInvariant() : "on";
            if (mode != "on" && mode != "off") return "error usage: force <hash> [on|off]";
            string err; var x = Find(core, p[0], out err); if (x == null) return "error " + err;
            if (mode == "on" && x.CompletedAt != null) return "error it has finished downloading (resume it to seed)";
            core.ForceStart(x.Id, mode == "on");
            return "ok " + Family.Json(new Dictionary<string, object> { { "hash", x.Id }, { "forced", mode == "on" }, { "paused", x.UserPaused }, { "vpnLocked", !core.EngineUp } });
        }
    }
}
