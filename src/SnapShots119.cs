// Hallow Torrents 1.19 - --snap pictures of the 1.19 screens (made-up torrents only): slow mode in the status bar, Start now and the
// place in line, the empty states, the F1 sheet and Settings > Downloads.
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HallowTorrents
{
    public static partial class SnapShots
    {
        static void Snap119(Controller c, MainWindow w, string dir)
        {
            var was = c.SnapViews;
            c.SnapViews = Made();
            c.SnapViews.Add(V("8", "Made Up Field Recordings Vol 3 [FLAC]", 1240000000, 0, "Queued", 0, 0, 0, 0, 0, "Other", 8));
            c.SnapViews.Add(V("9", "Elephants.Dream.2006.1080p", 815000000, 0, "Queued", 0, 0, 0, 0, 0, "Movies", 9));
            var forced = c.SnapViews.First(x => x.Id == "3"); forced.Forced = true;
            c.S.SlowMode = true; c.S.ListDensity = "comfortable"; c.S.ListExpanded = false;
            w.SnapList("All", null); w.Show("transfers"); w.SnapDetail("8", "general"); Snap.Save(w, Path.Combine(dir, "v119-transfers.png"), 1260, 840);
            w.SnapDetail("3", "general"); Snap.Save(w, Path.Combine(dir, "v119-forced.png"), 1260, 840);
            Snap.Save(w, Path.Combine(dir, "v119-transfers-narrow.png"), 1044, 700);
            c.S.ListDensity = "compact"; w.Show("transfers"); w.SnapDetail("9", "general"); Snap.Save(w, Path.Combine(dir, "v119-compact.png"), 1260, 840);
            c.S.ListDensity = "comfortable"; c.S.SlowMode = false;
            // the empty states
            c.SnapViews = new List<TorrentView>(); w.Show("transfers"); w.SnapDetail(null, "general"); Snap.Save(w, Path.Combine(dir, "v119-empty.png"), 1260, 780);
            Snap.Save(w, Path.Combine(dir, "v119-empty-narrow.png"), 1044, 600);
            c.SnapViews = Made(); w.SnapList("Shows", "sintel"); w.Show("transfers"); Snap.Save(w, Path.Combine(dir, "v119-empty-filtered.png"), 1260, 780);
            w.SnapList("All", null);
            // F1 and Settings > Downloads
            Snap.Save(w.ShortcutsWindow(), Path.Combine(dir, "v119-dialog-shortcuts.png"), 560, 0);
            c.S.SlowMode = true; w.Show("settings"); Snap.Save(w, Path.Combine(dir, "v119-settings.png"), 1260, 1500);
            Snap.Save(w, Path.Combine(dir, "v119-settings-narrow.png"), 1044, 1500);
            c.S.SlowMode = false; c.SnapViews = was; w.Show("transfers");
        }
    }
}
