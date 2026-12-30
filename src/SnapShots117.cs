// Hallow Torrents 1.17 - --snap for the new Transfers list: made-up torrents (real-looking release names, nothing real), made-up
// posters drawn on the spot (gradients with the title) in a temp folder that's deleted afterwards, at Compact / Comfortable / Large,
// with the details pane and expanded, shows grouped, filtered and searched - plus a 600-torrent list, timed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace HallowTorrents
{
    public static partial class SnapShots
    {
        static readonly string[] NoPicture = { "show:night sky" };   // one show without a picture: the placeholder tile
        static string MadePictures(Controller c)
        {
            var dir = Path.Combine(Path.GetTempPath(), "HallowTorrentsSnapPics" + Process.GetCurrentProcess().Id);
            c.SnapPics = new Pictures(dir, () => c.S) { Shrink = new WpfShrink() };
            int seed = 7;
            foreach (var v in Made().Concat(Made117()))
            {
                var r = ReleaseName.Of(v.Name); var key = Pictures.KeyOf(r);
                if (key == null || NoPicture.Contains(key) || c.SnapPics.Cache.Find(key) != null) continue;
                seed++;
                c.SnapPics.Store(key, "Jellyfin", PicImages.MadeUp(r.Title, seed, false), seed % 3 == 0 ? null : PicImages.MadeUp(r.Title, seed, true), false);
            }
            return dir;
        }
        static void DropPictures(Controller c, string dir)
        {
            PicImages.Clear();
            if (c.SnapPics != null) c.SnapPics.Dispose(); c.SnapPics = null;
            try { if (dir != null && dir.Contains("HallowTorrentsSnapPics") && Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
        static List<TorrentView> Made117()
        {
            const long MB = 1024 * 1024;
            var l = new List<TorrentView> {
                V("g3", "The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 610 * MB, 48.2, "Downloading", 4100000, 220000, 63, 18, 0.03, "TV", 1),
                V("w1", "Wildwood (2026) [1080p] [WEBRip] [5.1] [YTS.GG - YTS.BZ]", 2050 * MB, 100, "Seeding", 0, 310000, 12, 40, 0.84, "Movies", 2),
                V("g2", "The.Gilded.Age.S04E02.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 590 * MB, 100, "Seeding", 0, 120000, 40, 7, 1.12, "TV", 3),
                V("y1", "Yogi's First Christmas 1980 A Scooby-Doo Christmas 2002 A Flintstones Christmas Carol 1994 DVDRip x264", 2900 * MB, 12.5, "Downloading", 1200000, 0, 4, 2, 0, "Movies", 4),
                V("g1", "The.Gilded.Age.S04E01.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 640 * MB, 100, "Done", 0, 0, 0, 0, 2.0, "TV", 5),
                V("n5", "Night.Sky.S02E05.1080p.WEB-DL.DDP5.1.H.264-NTb", 2800 * MB, 100, "Seeding", 0, 90000, 22, 5, 0.66, "TV", 6),
                V("o1", "2001.A.Space.Odyssey.1968.2160p.UHD.BluRay.x265.HDR.DTS-HD.MA.5.1-SWTYBLZ", 41000 * MB, 3.1, "Downloading", 11200000, 0, 30, 61, 0, "Movies", 7),
                V("n6", "Night.Sky.S02E06.1080p.WEB-DL.DDP5.1.H.264-NTb", 2900 * MB, 71.0, "Downloading", 6200000, 140000, 120, 33, 0.01, "TV", 8),
                V("p1", "Paper.Lanterns.S01.COMPLETE.1080p.WEB.x264-GalaxyTV[TGx]", 9600 * MB, 22.0, "Paused", 0, 0, 0, 0, 0, "TV", 9),
                V("u1", "ubuntu-24.04.1-desktop-amd64.iso", 5832 * MB, 100, "Seeding", 0, 410000, 41, 12, 3.2, "Other", 10),
                V("b1", "Big Buck Bunny (2008) 1080p", 885 * MB, 100, "Seeding", 0, 0, 3, 9, 1.42, "Movies", 11),
                V("f1", "Field Recordings Vol 2 [FLAC]", 393 * MB, 100, "Done (limit reached)", 0, 0, 0, 2, 2.01, "Music", 12),
                V("s1", "Sintel.2010.2160p.WEB.x265.10bit", 4110 * MB, 0, "Queued", 0, 0, 0, 0, 0, "Movies", 13) };
            return l;
        }
        static void Snap117(Controller c, MainWindow w, string dir)
        {
            var was = c.SnapViews; c.SnapViews = Made117();
            c.S.OpenShows.Clear(); c.S.UngroupedShows.Clear(); c.S.GroupShows = true;
            w.SnapOpen(ReleaseName.Of(c.SnapViews[0].Name).GroupKey);   // The Gilded Age open, Night Sky closed
            foreach (var d in new[] { "compact", "comfortable", "large" })
            {
                c.S.ListDensity = d; c.S.ListExpanded = false; PicImages.Clear();
                w.Show("transfers"); w.SnapDetail("g3", "general"); Snap.Save(w, Path.Combine(dir, "list-" + d + ".png"), 1260, 900);
                c.S.ListExpanded = true; w.Show("transfers"); Snap.Save(w, Path.Combine(dir, "list-" + d + "-expanded.png"), 1260, 900);
            }
            c.S.ListDensity = "large"; c.S.ListExpanded = false; w.Show("transfers"); w.SnapDetail("w1", "general"); Snap.Save(w, Path.Combine(dir, "list-large-narrow.png"), 1044, 760);
            c.S.ListDensity = "comfortable";
            w.SnapList("Shows", null); w.Show("transfers"); Snap.Save(w, Path.Combine(dir, "list-shows.png"), 1260, 780);
            w.SnapList("All", "gilded"); w.Show("transfers"); Snap.Save(w, Path.Combine(dir, "list-search.png"), 1260, 780);
            w.SnapList("All", null); c.S.GroupShows = false; w.Show("transfers"); Snap.Save(w, Path.Combine(dir, "list-ungrouped.png"), 1260, 900);
            c.S.GroupShows = true;
            var dlg = w.SnapPictureDialog("w1"); if (dlg != null) Snap.Save(dlg, Path.Combine(dir, "dialog-picture.png"), 460, 0);
            w.Show("settings"); Snap.Save(w, Path.Combine(dir, "settings-1.17-full.png"), 1260, 5400);
            Snap1171(c, w, dir);   // 1.17.1: "Posters need a source." and the tinted tiles (List1171.cs)
            // 600 torrents: the list only builds the rows on screen
            var many = new List<TorrentView>(); var names = Made117().Select(x => x.Name).ToList(); var rnd = new Random(3);
            for (int i = 0; i < 600; i++)
            {
                var n = i % 3 == 0 ? "Show.Number." + (i / 30) + ".S01E" + (i % 30).ToString("00") + ".1080p.WEB.x264" : i % 3 == 1 ? "Some Film " + i + " (" + (1990 + i % 30) + ") 1080p" : names[i % names.Count] + " (" + i + ")";
                many.Add(V("m" + i, n, (100 + rnd.Next(4000)) * 1024L * 1024, rnd.Next(0, 101), i % 4 == 0 ? "Downloading" : "Seeding", i % 4 == 0 ? rnd.Next(1, 4000000) : 0, rnd.Next(0, 200000), rnd.Next(0, 80), rnd.Next(0, 40), rnd.NextDouble() * 2, "Other", i + 1));
            }
            c.SnapViews = many; c.S.OpenShows.Clear();
            var sw = Stopwatch.StartNew(); w.Show("transfers"); Snap.Save(w, Path.Combine(dir, "list-600.png"), 1260, 900); var first = sw.ElapsedMilliseconds;
            sw.Restart(); for (int i = 0; i < 5; i++) w.Refresh(); var refresh = sw.ElapsedMilliseconds / 5.0;
            File.WriteAllText(Path.Combine(dir, "list-600-timing.txt"), "600 torrents: page + first draw " + first + " ms, a refresh " + refresh.ToString("0.0") + " ms\r\n");
            c.SnapViews = was; c.S.ListDensity = "comfortable"; c.S.ListExpanded = false; c.S.OpenShows.Clear();
        }
    }
}
