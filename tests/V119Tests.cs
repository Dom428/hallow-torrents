// Hallow Torrents 1.19 - slow mode, Start now (force start), the place in line, the keyboard, the empty states and large lists.
// Made-up torrents only; the core has no engine (no VPN, nothing is contacted), settings live in memory or the test folder.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows.Input;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        static void V119Unit()
        {
            // ---- slow mode
            var s = new TorSettings(); s.Fix();
            Ok(!s.SlowMode && s.SlowDownKBps == 1000 && s.SlowUpKBps == 100, "1.19 slow mode: off at first, 1000 / 100 KB/s");
            Ok(SlowModes.Down(s) == 0 && SlowModes.Up(s) == 0, "...off adds no limit");
            s.SlowMode = true;
            Ok(SlowModes.Down(s) == 1000 && SlowModes.Up(s) == 100, "...on adds its two limits");
            Ok(Scheduler.Min(0, 0, 0, SlowModes.Down(s)) == 1000 && Scheduler.Min(400, 0, 0, SlowModes.Down(s)) == 400 && Scheduler.Min(5000, 2000, 0, SlowModes.Down(s)) == 1000, "...the lowest of overall / schedule / game / slow mode applies");
            Ok(SlowModes.Kb(1000) == "1 MB/s" && SlowModes.Kb(2500) == "2.5 MB/s" && SlowModes.Kb(100) == "100 KB/s" && SlowModes.Kb(1234) == "1234 KB/s", "...limits read as KB/s or MB/s");
            // an older settings file (no slow-mode fields) gets the defaults
            var old = (TorSettings)new DataContractJsonSerializer(typeof(TorSettings)).ReadObject(new MemoryStream(Encoding.UTF8.GetBytes("{\"MaxActive\":4,\"DownKBps\":0}")));
            old.Fix();
            Ok(!old.SlowMode && old.SlowDownKBps == 1000 && old.SlowUpKBps == 100 && old.MaxActive == 4, "...a 1.18 settings file loads: slow mode off with the default limits");
            var z = new TorSettings { SlowDownKBps = 0, SlowUpKBps = 0 }; z.Fix();
            Ok(z.SlowDownKBps == 1000 && z.SlowUpKBps == 100, "...no limits at all = the defaults");
            z = new TorSettings { SlowDownKBps = 300, SlowUpKBps = 0 }; z.Fix();
            Ok(z.SlowDownKBps == 300 && z.SlowUpKBps == 1, "...one limit 0 = 1 KB/s (slow mode always limits)");
            // the pipe
            var p = new TorSettings(); p.Fix(); int changes = 0; Action<Action> ch = a => { a(); changes++; };
            Ok(SlowModes.Pipe("list", "", p, ch) == null, "pipe: other commands aren't slow mode's");
            var r = SlowModes.Pipe("slow", "", p, ch);
            Ok(r == "ok {\"slow\":true,\"downKBps\":1000,\"upKBps\":100}" && p.SlowMode && changes == 1, "pipe slow (no argument) toggles it on: " + r);
            r = SlowModes.Pipe("slow", "toggle", p, ch); Ok(!p.SlowMode && r.Contains("\"slow\":false"), "pipe slow toggle: off again");
            r = SlowModes.Pipe("slow", "ON", p, ch); Ok(p.SlowMode && r.StartsWith("ok "), "pipe slow on (any case)");
            r = SlowModes.Pipe("slow", "on", p, ch); Ok(p.SlowMode, "...on twice stays on");
            r = SlowModes.Pipe("slow", "off", p, ch); Ok(!p.SlowMode, "pipe slow off");
            int before = changes; r = SlowModes.Pipe("slow", "status", p, ch);
            Ok(r == "ok {\"slow\":false,\"downKBps\":1000,\"upKBps\":100}" && changes == before, "pipe slow status: answers without changing anything");
            Ok(SlowModes.Pipe("slow", "fast", p, ch).StartsWith("error usage: slow"), "pipe slow fast: usage");

            // ---- Start now: the queue's rule
            var items = new List<Plan.Item> {
                new Plan.Item { Id = "a", Queue = 0 }, new Plan.Item { Id = "b", Queue = 1 }, new Plan.Item { Id = "c", Queue = 2 }, new Plan.Item { Id = "d", Queue = 3, Forced = true },
                new Plan.Item { Id = "e", Queue = 4, Forced = true, UserPaused = true } };
            var run = Plan.Running(items, 2, null, 0);
            Ok(run.SetEquals(new[] { "a", "b", "d" }), "1.19 start now: a forced download runs on top of 'downloads at once' (2): " + string.Join(",", run.OrderBy(x => x)));
            Ok(!run.Contains("c"), "...it doesn't take a queued one's place, and the next one still waits");
            Ok(!run.Contains("e"), "...a paused one doesn't run, forced or not");
            Ok(Plan.Running(items, 2, "vpn", 0).Count == 0 && Plan.Running(items, 2, "game", 0).Count == 0, "...nothing runs without the VPN or while a game pauses torrents - forced ones neither");
            items[0].Forced = true; items[1].Forced = true;
            run = Plan.Running(items, 2, null, 0);
            Ok(run.SetEquals(new[] { "a", "b", "c", "d" }), "...forced ones don't count against the limit: the next two queued start too");

            // ---- the place in line
            var views = new List<TorrentView> {
                new TorrentView { Id = "1", State = "Downloading", Queue = 1 }, new TorrentView { Id = "2", State = "Queued", Queue = 4 }, new TorrentView { Id = "3", State = "Queued", Queue = 2 },
                new TorrentView { Id = "4", State = "Seeding", Queue = 3, Complete = true }, new TorrentView { Id = "5", State = "Queued", Queue = 9 } };
            var w = QueueLine.Waiting(views);
            Ok(w.Count == 3 && w["3"] == 1 && w["2"] == 2 && w["5"] == 3, "1.19 place in line: queued ones in queue order (1st, 2nd, 3rd)");
            Ok(QueueLine.State(views[2], w) == "Queued · 1st" && QueueLine.State(views[1], w) == "Queued · 2nd" && QueueLine.State(views[0], w) == "Downloading", "...the state cell: 'Queued · 2nd', other states as they are");
            Ok(QueueLine.Nth(1) == "1st" && QueueLine.Nth(2) == "2nd" && QueueLine.Nth(3) == "3rd" && QueueLine.Nth(4) == "4th" && QueueLine.Nth(11) == "11th" && QueueLine.Nth(12) == "12th" && QueueLine.Nth(13) == "13th" && QueueLine.Nth(21) == "21st" && QueueLine.Nth(112) == "112th", "...1st 2nd 3rd 4th 11th 12th 13th 21st 112th");
            Ok(QueueLine.Detail(views[1], w, 3) == "#4 · 2nd in line (3 at once)" && QueueLine.Detail(views[3], w, 3) == "#3 · finished" && QueueLine.Detail(new TorrentView { Id = "x", Queue = 7, Forced = true, State = "Downloading" }, w, 3) == "#7 · started now - skips the queue" && QueueLine.Detail(views[0], null, 3) == "#1", "...the details pane's Queue line");

            // ---- empty states
            var e = EmptyList.For(0, "All", "All", "");
            Ok(e.Add && !e.Clear && e.Title == "No torrents yet", "1.19 empty: no torrents - 'No torrents yet' with the Add buttons");
            e = EmptyList.For(12, "Shows", "Seeding", " gilded ");
            Ok(!e.Add && e.Clear && e.Title == "Nothing in Shows · Seeding matches \u201Cgilded\u201D" && e.Line.StartsWith("12 torrents are hidden"), "...filters hide everything: says which, offers Clear filters: " + e.Title);
            e = EmptyList.For(1, "All", "Paused", "");
            Ok(e.Title == "Nothing in Paused right now" && e.Line.StartsWith("1 torrent is hidden"), "...a state filter alone: " + e.Title);
            e = EmptyList.For(3, "All", "All", new string('x', 60));
            Ok(e.Title.Length < 70 && e.Title.Contains("..."), "...a long search is cut short");

            // ---- the keyboard rule
            Func<Key, ModifierKeys, string> K = (k, m) => MainWindow.KeyAction(k, m, "transfers", false, false);
            Ok(K(Key.Down, ModifierKeys.None) == "next" && K(Key.Up, ModifierKeys.None) == "prev" && K(Key.Home, ModifierKeys.None) == "first" && K(Key.End, ModifierKeys.None) == "last" && K(Key.PageDown, ModifierKeys.None) == "pagedown", "1.19 keys: arrows / Home / End / Page keys move in the list");
            Ok(K(Key.Space, ModifierKeys.None) == "toggle" && K(Key.Enter, ModifierKeys.None) == "open" && K(Key.Enter, ModifierKeys.Control) == "force", "...Space pauses / resumes, Enter opens a show, Ctrl+Enter starts it now");
            Ok(K(Key.Up, ModifierKeys.Control) == "move-up" && K(Key.Down, ModifierKeys.Control) == "move-down" && K(Key.Home, ModifierKeys.Control) == "move-top" && K(Key.End, ModifierKeys.Control) == "move-bottom", "...Ctrl+arrows / Home / End move it in the queue");
            Ok(K(Key.O, ModifierKeys.Control) == "add-file" && K(Key.U, ModifierKeys.Control) == "add-magnet" && K(Key.V, ModifierKeys.Control) == "paste" && K(Key.F, ModifierKeys.Control) == "search" && K(Key.L, ModifierKeys.Control) == "slow", "...Ctrl+O / U / V / F / L");
            Ok(K(Key.D1, ModifierKeys.Control) == "tab:transfers" && K(Key.D4, ModifierKeys.Control) == "tab:stats" && K(Key.OemComma, ModifierKeys.Control) == "tab:settings" && K(Key.F1, ModifierKeys.None) == "shortcuts" && K(Key.OemQuestion, ModifierKeys.Shift) == "shortcuts", "...Ctrl+1..4, Ctrl+, F1 and ?");
            Ok(K(Key.Escape, ModifierKeys.None) == "clear", "...Esc clears the filters");
            // never while typing - except Esc in the search box and the Ctrl keys boxes don't use
            Func<Key, ModifierKeys, string> T = (k, m) => MainWindow.KeyAction(k, m, "transfers", true, false);
            Ok(T(Key.Down, ModifierKeys.None) == null && T(Key.Space, ModifierKeys.None) == null && T(Key.Enter, ModifierKeys.None) == null && T(Key.Home, ModifierKeys.Control) == null && T(Key.V, ModifierKeys.Control) == null && T(Key.OemQuestion, ModifierKeys.Shift) == null, "...while typing, the list keys, Ctrl+V and ? stay the box's");
            Ok(T(Key.Escape, ModifierKeys.None) == null && MainWindow.KeyAction(Key.Escape, ModifierKeys.None, "transfers", true, true) == "clear", "...Esc in another box is the box's, in the search box it clears");
            Ok(T(Key.O, ModifierKeys.Control) == "add-file" && T(Key.L, ModifierKeys.Control) == "slow" && T(Key.F, ModifierKeys.Control) == "search", "...Ctrl+O / L / F still work from a box");
            // other pages: only the window-wide keys
            Func<Key, ModifierKeys, string> P = (k, m) => MainWindow.KeyAction(k, m, "settings", false, false);
            Ok(P(Key.Down, ModifierKeys.None) == null && P(Key.Space, ModifierKeys.None) == null && P(Key.Escape, ModifierKeys.None) == null && P(Key.V, ModifierKeys.Control) == null && P(Key.Up, ModifierKeys.Control) == null, "...on other pages the list keys do nothing (Settings scrolls with the arrows)");
            Ok(P(Key.O, ModifierKeys.Control) == "add-file" && P(Key.D1, ModifierKeys.Control) == "tab:transfers" && P(Key.F1, ModifierKeys.None) == "shortcuts", "...Ctrl+O, Ctrl+1 and F1 work everywhere");
            Ok(K(Key.Delete, ModifierKeys.None) == null && K(Key.F11, ModifierKeys.None) == null && K(Key.E, ModifierKeys.Control) == null, "...Delete, F11 and Ctrl+E are still the older handlers'");
            Ok(K(Key.Down, ModifierKeys.Alt) == null && K(Key.O, ModifierKeys.Control | ModifierKeys.Shift) == null && K(Key.A, ModifierKeys.None) == null, "...Alt+arrow, Ctrl+Shift+O and plain letters do nothing");
            var bad = MainWindow.Shortcuts.Where(x => x.Action != null && MainWindow.KeyAction(x.Key, x.Mods, "transfers", false, false) != x.Action).Select(x => x.Keys).ToList();
            Ok(bad.Count == 0 && MainWindow.Shortcuts.Length >= 18, "...every line of the F1 sheet does what it says: " + string.Join(", ", bad));
            // where the selection goes
            Ok(MainWindow.NavIndex(0, -1, "next", 10) == -1, "1.19 nav: an empty list - nothing");
            Ok(MainWindow.NavIndex(5, -1, "next", 10) == 0 && MainWindow.NavIndex(5, -1, "prev", 10) == 4 && MainWindow.NavIndex(5, -1, "last", 10) == 4 && MainWindow.NavIndex(5, -1, "first", 10) == 0, "...nothing picked: Down starts at the top, Up at the bottom");
            Ok(MainWindow.NavIndex(5, 2, "next", 10) == 3 && MainWindow.NavIndex(5, 2, "prev", 10) == 1 && MainWindow.NavIndex(5, 4, "next", 10) == 4 && MainWindow.NavIndex(5, 0, "prev", 10) == 0, "...one step, stopping at the ends");
            Ok(MainWindow.NavIndex(100, 50, "pagedown", 12) == 62 && MainWindow.NavIndex(100, 5, "pageup", 12) == 0 && MainWindow.NavIndex(100, 95, "pagedown", 12) == 99 && MainWindow.NavIndex(100, 10, "pagedown", 0) == 11, "...a page at a time, at least one row");

            // ---- large lists: the shown list follows a new order with the same row objects, quickly
            var shown = new ObservableCollection<LItem>(); var byId = new Dictionary<string, LItem>();
            Func<IEnumerable<int>, List<LItem>> mk = ids => ids.Select(i => new LItem { Id = "t" + i, V = new TorrentView { Id = "t" + i, Name = "Made Up " + i } }).ToList();
            MainWindow.SyncList(shown, byId, mk(Enumerable.Range(0, 5000)));
            var firstObj = shown[10];
            Ok(shown.Count == 5000 && shown[4999].Id == "t4999", "1.19 large list: 5,000 rows shown");
            var order = Enumerable.Range(0, 5000).Where(i => i % 7 != 0).ToList(); order.Reverse(); order.InsertRange(100, new[] { 5001, 5002 }); var mv = order[300]; order.RemoveAt(300); order.Insert(0, mv);
            var sw = Stopwatch.StartNew(); MainWindow.SyncList(shown, byId, mk(order)); var msMoved = sw.ElapsedMilliseconds;
            Ok(shown.Select(x => x.Id).SequenceEqual(order.Select(i => "t" + i)) && byId.Count == order.Count, "...after removing every 7th, reversing, adding two and moving one: exactly the new order");
            Ok(ReferenceEquals(byId["t10"], firstObj) && shown.Contains(firstObj), "...rows that stay keep their object (their drawn row is reused)");
            var same = mk(order);
            sw.Restart(); for (int i = 0; i < 10; i++) MainWindow.SyncList(shown, byId, same); var msSame = sw.ElapsedMilliseconds / 10.0;
            Ok(msSame < 60, "...a refresh with nothing moved is quick with 4,288 rows: " + msSame.ToString("0.0") + " ms (reorder " + msMoved + " ms)");
            var many = Enumerable.Range(0, 5000).Select(i => new TorrentView { Id = "m" + i, Name = i % 3 == 0 ? "Made.Up.Show." + (i / 40) + ".S01E" + (i % 40).ToString("00") + ".1080p.WEB" : "Made Up Film " + i + " (" + (1990 + i % 30) + ")", State = i % 4 == 0 ? "Queued" : "Seeding", Queue = i + 1 }).ToList();
            ListModel.Arrange(many, null, "All", "All", "", true, new List<string>(), new List<string>());
            sw.Restart(); var arranged = ListModel.Arrange(many, null, "All", "All", "film 4", true, new List<string>(), new List<string>()); var wq = QueueLine.Waiting(many); var msArr = sw.ElapsedMilliseconds;
            Ok(arranged.Count > 0 && wq.Count == 1250 && msArr < 1500, "...5,000 made-up torrents: filtered, grouped and the place in line in " + msArr + " ms");
        }

        // Start now through the pipe, on a core with made-up entries (no engine: nothing starts, nothing is contacted)
        static void Force119()
        {
            var root = Path.Combine(Dir, "force119"); Directory.CreateDirectory(root);
            var s = TestSettings(FreePort(), Path.Combine(root, "dl"));
            var core = new Core(Path.Combine(root, "core"), () => s);
            try
            {
                var a = new Entry { Id = "aaaaaaaa11111111111111111111111111111111", Name = "Made Up A", Queue = 0, SavePath = root, AddedAt = "2026-12-01T10:00:00" };
                var b = new Entry { Id = "bbbbbbbb22222222222222222222222222222222", Name = "Made Up B", Queue = 1, SavePath = root, UserPaused = true, AddedAt = "2026-12-01T10:00:00" };
                var d = new Entry { Id = "dddddddd44444444444444444444444444444444", Name = "Made Up Done", Queue = 2, SavePath = root, CompletedAt = "2026-12-01T11:00:00", AddedAt = "2026-12-01T10:00:00" };
                core.Entries.Add(a); core.Entries.Add(b); core.Entries.Add(d);
                var r = RemoteApi.Pipe("force", "bbbbbbbb", core, null); var j = J(r);
                Ok(r.StartsWith("ok ") && (string)j["hash"] == b.Id && (bool)j["forced"] && !(bool)j["paused"] && (bool)j["vpnLocked"], "1.19 pipe force <hash>: started now (and resumed), still waits for the VPN: " + r);
                Ok(core.Get(b.Id).Forced && !core.Get(b.Id).UserPaused, "...the entry is forced and not paused");
                var list = J(RemoteApi.Pipe("list", "", core, null));
                var rows = ((System.Collections.ArrayList)list["torrents"]).Cast<Dictionary<string, object>>().ToList();
                Ok(rows.First(x => (string)x["hash"] == b.Id)["forced"].Equals(true) && rows.First(x => (string)x["hash"] == a.Id)["forced"].Equals(false) && list.ContainsKey("slowMode") && list["slowMode"].Equals(false), "...list: forced per torrent, slowMode at the top (fields added only)");
                var det = J(RemoteApi.Pipe("details", b.Id, core, null));
                Ok(det["forced"].Equals(true) && det.ContainsKey("folder") && det.ContainsKey("files"), "...details: forced, and the 1.16 fields still there");
                Ok(RemoteApi.Pipe("force", "dddddddd", core, null) == "error it has finished downloading (resume it to seed)" && !core.Get(d.Id).Forced, "force on a finished one: says so, nothing changes");
                Ok(RemoteApi.Pipe("force", "", core, null) == "error usage: force <hash> [on|off]" && RemoteApi.Pipe("force", "bbbbbbbb maybe", core, null) == "error usage: force <hash> [on|off]" && RemoteApi.Pipe("force", "0123456789", core, null) == "error no torrent with that hash", "force: usage, a bad mode, an unknown hash");
                r = RemoteApi.Pipe("force", "bbbbbbbb off", core, null);
                Ok(r.StartsWith("ok ") && !(bool)J(r)["forced"] && !core.Get(b.Id).Forced && !core.Get(b.Id).UserPaused, "force <hash> off: back in the queue (not paused)");
                core.ForceStart(a.Id, true); core.Pause(a.Id);
                Ok(!core.Get(a.Id).Forced && core.Get(a.Id).UserPaused, "Pause ends Start now");
                core.ForceStart(a.Id, true); core.PauseAll();
                Ok(core.Entries.All(x => !x.Forced && x.UserPaused), "Pause all ends every Start now");
                core.ForceStart(a.Id, true); core.Save();
                var again = new Core(Path.Combine(root, "core"), () => s);
                Ok(again.Get(a.Id) != null && again.Get(a.Id).Forced, "...Start now is kept in the saved list");
                again.Dispose();
                var view = core.Snapshot(false).First(x => x.Id == a.Id);
                Ok(view.Forced && core.Snapshot(false).First(x => x.Id == d.Id).Forced == false, "...the window's view shows it (never on a finished one)");
            }
            finally { core.Dispose(); }
        }
    }
}
