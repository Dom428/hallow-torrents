// Hallow Torrents 1.17 - what the Transfers list shows, as a pure function (tested): the kind filter (All / Movies / Shows / Other),
// the state filter, the search box, and episodes of one show grouped under a show row (grouping can be turned off for everything,
// or for one show). The window only draws the rows this returns.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowTorrents
{
    public class LItem
    {
        public string Id;                 // a torrent's id, or "g:" + its group key for a show row
        public bool IsGroup, Child, Open;
        public TorrentView V;             // null for a show row
        public ReleaseInfo R;                 // the parsed name (a show row: its first episode's)
        public string GroupKey;
        public List<TorrentView> Members = new List<TorrentView>();
        public event Action Changed;      // the window redraws the row when its torrent moved on
        public void Touch() { var h = Changed; if (h != null) h(); }

        // a show row: everything added up
        public int Count { get { return Members.Count; } }
        public long Size { get { return Members.Sum(m => m.Size); } }
        public long DownRate { get { return Members.Sum(m => m.DownRate); } }
        public long UpRate { get { return Members.Sum(m => m.UpRate); } }
        public int Seeds { get { return Members.Sum(m => m.Seeds); } }
        public int Leechs { get { return Members.Sum(m => m.Leechs); } }
        public bool Flagged { get { return Members.Any(m => m.Flagged || m.Scan == "threats"); } }
        public double Progress
        {
            get
            {
                if (Members.Count == 0) return 0;
                long size = Members.Sum(m => Math.Max(0, m.Size));
                if (size <= 0) return Members.Average(m => m.Progress);
                return Members.Sum(m => Math.Max(0, m.Size) * m.Progress) / size;
            }
        }
        public string State { get { return ListModel.GroupState(Members); } }
        public bool Complete { get { return Members.Count > 0 && Members.All(m => m.Complete); } }
        public string CountText { get { return ListModel.CountText(Members); } }
    }

    public static class ListModel
    {
        public static readonly string[] Kinds = { "All", "Movies", "Shows", "Other" };

        public static bool KindOk(ReleaseInfo r, string kind)
        {
            if (string.IsNullOrEmpty(kind) || kind == "All") return true;
            var k = r == null ? "other" : r.FilterKind;
            return kind == "Movies" ? k == "movies" : kind == "Shows" ? k == "shows" : kind == "Other" ? k == "other" : true;
        }
        public static bool StateOk(TorrentView v, string state)
        {
            switch (state)
            {
                case "Downloading": return !v.Complete && !v.Paused;
                case "Seeding": return v.State == "Seeding";
                case "Paused": return v.Paused || (v.State ?? "").StartsWith("Paused");
                case "Done": return v.Complete;
                case "Flagged": return v.Flagged || v.Scan == "threats";
            }
            return true;
        }
        // every word of the search in the clean title, the episode name or the raw name (case and dots don't matter)
        public static bool SearchOk(TorrentView v, ReleaseInfo r, string search)
        {
            if (string.IsNullOrWhiteSpace(search)) return true;
            var hay = " " + ReleaseName.Norm((v.Name ?? "") + " " + (r == null ? "" : r.Title + " " + r.EpisodeTitle + " " + string.Join(" ", r.Titles) + " " + r.Code)) + " ";
            foreach (var w in ReleaseName.Norm(search).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (hay.IndexOf(w, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        // the rows, in queue order: a show with two or more torrents showing becomes one show row at its first torrent's place,
        // with its torrents under it when it's open
        public static List<LItem> Arrange(IList<TorrentView> views, Func<string, ReleaseInfo> parse, string kind, string state, string search,
            bool group, ICollection<string> ungrouped, ICollection<string> open)
        {
            parse = parse ?? ReleaseName.Of;
            var shown = new List<KeyValuePair<TorrentView, ReleaseInfo>>();
            foreach (var v in views)
            {
                var r = parse(v.Name ?? "");
                if (!KindOk(r, kind) || !StateOk(v, state) || !SearchOk(v, r, search)) continue;
                shown.Add(new KeyValuePair<TorrentView, ReleaseInfo>(v, r));
            }
            var byShow = new Dictionary<string, List<KeyValuePair<TorrentView, ReleaseInfo>>>();
            if (group)
                foreach (var p in shown)
                {
                    var k = ShowKey(p.Value); if (k == null || (ungrouped != null && ungrouped.Contains(k))) continue;
                    List<KeyValuePair<TorrentView, ReleaseInfo>> l; if (!byShow.TryGetValue(k, out l)) byShow[k] = l = new List<KeyValuePair<TorrentView, ReleaseInfo>>();
                    l.Add(p);
                }
            var res = new List<LItem>(); var done = new HashSet<string>();
            foreach (var p in shown)
            {
                var k = group ? ShowKey(p.Value) : null;
                List<KeyValuePair<TorrentView, ReleaseInfo>> l;
                if (k != null && byShow.TryGetValue(k, out l) && l.Count >= 2)
                {
                    if (!done.Add(k)) continue;
                    bool isOpen = open != null && open.Contains(k);
                    var g = new LItem { Id = "g:" + k, IsGroup = true, GroupKey = k, R = l[0].Value, Open = isOpen };
                    g.Members.AddRange(l.Select(x => x.Key));
                    res.Add(g);
                    if (isOpen)
                        foreach (var c in l.OrderBy(x => x.Value.Season < 0 ? 999 : x.Value.Season).ThenBy(x => x.Value.Episode < 0 ? -1 : x.Value.Episode).ThenBy(x => x.Key.Queue))
                            res.Add(new LItem { Id = c.Key.Id, V = c.Key, R = c.Value, Child = true, GroupKey = k });
                    continue;
                }
                res.Add(new LItem { Id = p.Key.Id, V = p.Key, R = p.Value, GroupKey = k });
            }
            return res;
        }
        public static string ShowKey(ReleaseInfo r) { return r != null && r.IsShow && !string.IsNullOrEmpty(r.Title) ? r.GroupKey : null; }

        public static string GroupState(IList<TorrentView> m)
        {
            if (m.Count == 0) return "";
            if (m.Any(x => x.Error != null)) return "Error";
            if (m.Any(x => !x.Complete && !x.Paused && (x.State ?? "").StartsWith("Downloading"))) return "Downloading";
            if (m.Any(x => x.State == "Waiting for VPN")) return "Waiting for VPN";
            if (m.All(x => x.Complete)) return m.Any(x => x.State == "Seeding") ? "Seeding" : "Done";
            if (m.All(x => x.Paused || (x.State ?? "").StartsWith("Paused"))) return "Paused";
            var notDone = m.FirstOrDefault(x => !x.Complete); return notDone != null ? notDone.State ?? "" : "";
        }
        public static string CountText(IList<TorrentView> m)
        {
            int n = m.Count; var rs = m.Select(x => ReleaseName.Of(x.Name ?? "")).ToList();
            string what = rs.All(r => r.Kind == "episode") ? (n == 1 ? "episode" : "episodes") : rs.All(r => r.Kind == "season") ? (n == 1 ? "season" : "seasons") : (n == 1 ? "torrent" : "torrents");
            var done = m.Count(x => x.Complete);
            return n + " " + what + (done > 0 && done < n ? " · " + done + " done" : "");
        }
    }
}
