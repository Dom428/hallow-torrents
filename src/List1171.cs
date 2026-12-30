// Hallow Torrents 1.17.1 - the window side of "posters that actually turn up":
//   - a calm strip at the top of the list when pictures are on but nothing can find one: "Posters need a source." with Look up online
//     (the one-time note first), Connect media server (the Media server page) and Not now (remembered);
//   - when a source changes, the misses that came from "nothing could be asked" are dropped and the rows on screen are looked up first;
//   - the placeholder tile: a soft gradient tinted by the title, the film / TV mark and the initials (no more flat grey).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HallowTorrents
{
    public partial class Controller
    {
        // a key / token is saved for the picked media server (in --snap: made up)
        public bool PicKeySaved { get { return SnapMode ? SnapPicKey : Nas != null && Nas.HasKeyFor(S.MediaServer); } }
        public bool SnapPicKey = true;
        // online turned on, a media server address / key saved, the VPN came up: look again now (the list re-asks its visible rows)
        public event Action PicturesRetry;
        public void PicturesSourceChanged()
        {
            if (SnapMode) return;
            var h = PicturesRetry;
            if (h != null) { ui.BeginInvoke(h); return; }
            if (Pics != null) Pics.SourceChanged(null);
        }
    }

    public partial class MainWindow
    {
        Border picStrip; string picStripKey;
        bool retryHooked;

        // the strip: built once per page, shown or hidden as the settings change
        FrameworkElement PicStripMake()
        {
            picStripKey = null;
            var dp = new DockPanel();
            var ic = Icons.Make("image", 15, Ui.R("TextSoft")); ic.VerticalAlignment = VerticalAlignment.Center; ic.Margin = new Thickness(2, 0, 12, 0); DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            var look = Ui.Btn("Look up online", LookUpOnline);
            var connect = Ui.Ghost("Connect media server", () => Show("nas"));
            var later = Ui.Ghost("Not now", () => { c.S.PicturesHintDismissed = true; c.S.Save(); RefreshTransfers(); Say("OK - Settings > Pictures has the same choices."); });
            var acts = Ui.Row(look, connect, later); acts.VerticalAlignment = VerticalAlignment.Center;
            ((FrameworkElement)acts.Children[acts.Children.Count - 1]).Margin = new Thickness(0);
            DockPanel.SetDock(acts, Dock.Right); dp.Children.Add(acts);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            text.Children.Add(Ui.T("Posters need a source.", 13, true));
            var why = Ui.Muted("Turn on online look-ups (titles only, over your VPN) or connect your media server.", 11.5, 0); why.TextWrapping = TextWrapping.Wrap; text.Children.Add(why);
            dp.Children.Add(text);
            picStrip = new Border { Background = Ui.R("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 10, 12, 10), Margin = new Thickness(6, 6, 6, 4), Child = dp, Visibility = Visibility.Collapsed };
            return picStrip;
        }
        void PicStripUpdate()
        {
            if (picStrip == null) return;
            var st = PicSources.Strip(c.S, c.PicKeySaved, Density);
            if (st == picStripKey) return; picStripKey = st;
            picStrip.Visibility = st == "show" ? Visibility.Visible : Visibility.Collapsed;
        }
        public string SnapStripState { get { return picStripKey; } }   // --snap / tests

        // Look up online: the one-time note (what's sent) first, then on
        void LookUpOnline()
        {
            var S = c.S;
            if (!S.PicturesOnlineOk)
            {
                if (c.SnapMode || !Dialogs.Confirm(this, "Look pictures up online?", OnlineNote, "Turn on", false)) return;
                S.PicturesOnlineOk = true;
            }
            S.PicturesOnline = true; S.Save();
            c.PicturesSourceChanged();
            RefreshTransfers();
            Say(c.Locked ? "Online look-ups are on - posters come in once your VPN is connected." : "Online look-ups are on - looking for posters...");
        }

        // a source changed: drop the "couldn't ask" misses, then the rows on screen first, top to bottom
        void HookRetry()
        {
            if (retryHooked) return; retryHooked = true;
            c.PicturesRetry += RetryVisible;
        }
        void RetryVisible()
        {
            var p = c.PicsNow; if (p == null || c.SnapMode) return;
            var wants = new List<Pictures.Want>();
            if (listPanel != null && page == "transfers" && p.On && Density != "compact")
                foreach (var it in items)
                {
                    if (it.Child || it.R == null) continue;
                    var box = listPanel.ItemContainerGenerator.ContainerFromItem(it) as FrameworkElement;
                    if (box == null || !box.IsVisible) continue;
                    var first = it.IsGroup ? it.Members.FirstOrDefault() : it.V; if (first == null) continue;
                    var id = first.Id; wants.Add(new Pictures.Want { R = it.R, Folders = () => c.FoldersOf(id), Complete = first.Complete });
                }
            var n = p.SourceChanged(wants);
            if (n > 0) foreach (var it in items) it.Touch();
            PicStripUpdate();
        }

        // ---- the placeholder tile: a gradient tinted by the title, the film / TV mark and the initials
        static readonly Dictionary<int, Brush> tileBrushes = new Dictionary<int, Brush>();
        public static Brush TileBrush(string title)
        {
            var h = TileTint.Hue(title); Brush b;
            if (tileBrushes.TryGetValue(h, out b)) return b;
            var c = TileTint.Colors(title);
            var g = new LinearGradientBrush(Color.FromRgb(c[0][0], c[0][1], c[0][2]), Color.FromRgb(c[1][0], c[1][1], c[1][2]), new Point(0, 0), new Point(1, 1));
            g.Freeze(); tileBrushes[h] = g; return g;
        }
        public static FrameworkElement TileContent(ReleaseInfo r, bool large)
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var icon = r.IsShow ? "tv" : r.Kind == "other" ? "file-arrow-down" : "film";
            var ic = Icons.Make(icon, large ? 18 : 11, Brushes.White); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.Opacity = 0.7; sp.Children.Add(ic);
            var ini = r.Kind == "other" ? "" : r.Initials;
            if (!string.IsNullOrEmpty(ini))
                sp.Children.Add(new TextBlock { Text = ini, FontSize = large ? 20 : 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Opacity = 0.95, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, large ? 4 : 2, 0, 0) });
            return sp;
        }
    }
}

namespace HallowTorrents
{
    public partial class MainWindow
    {
        // --snap: Settings > Pictures on its own (the reason box shows when nothing can find a poster)
        public Window SnapPicturesSettings()
        {
            var w = Dialogs.Make("Pictures", 760); var sp = Dialogs.Body(w);
            PicturesSection(sp);
            return w;
        }
    }

    public static partial class SnapShots
    {
        // 1.17.1: the "Posters need a source." strip and the tinted tiles - no pictures at all (an empty made-up cache), no media server
        // address, online look-ups off; then online turned on (the strip goes, the tiles stay until pictures arrive)
        static void Snap1171(Controller c, MainWindow w, string dir)
        {
            var keep = c.SnapPics; var emptyDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "HallowTorrentsSnapPics" + System.Diagnostics.Process.GetCurrentProcess().Id + "-none");
            c.SnapPics = new Pictures(emptyDir, () => c.S) { Shrink = new WpfShrink() };
            var url = c.S.JellyfinUrl; var ms = c.S.MediaServer; var on = c.S.PicturesOnline; var ok = c.S.PicturesOnlineOk; var dens = c.S.ListDensity;
            try
            {
                c.S.MediaServer = "jellyfin"; c.S.JellyfinUrl = null; c.S.PicturesOnline = false; c.S.PicturesOnlineOk = false; c.S.PicturesHintDismissed = false; c.S.ListExpanded = false;
                foreach (var d in new[] { "comfortable", "large" })
                {
                    c.S.ListDensity = d; PicImages.Clear();
                    w.Show("transfers"); w.SnapDetail("y1", "general"); Snap.Save(w, System.IO.Path.Combine(dir, "list-1.17.1-strip-" + d + ".png"), 1260, 900);
                }
                c.S.ListDensity = "comfortable"; w.Show("transfers"); Snap.Save(w, System.IO.Path.Combine(dir, "list-1.17.1-strip-narrow.png"), 980, 760);
                Snap.Save(w.SnapPicturesSettings(), System.IO.Path.Combine(dir, "settings-1.17.1-pictures.png"), 760, 0);
                c.S.PicturesOnline = true; c.S.PicturesOnlineOk = true; c.S.ListExpanded = true;   // the list alone: more tiles
                foreach (var d in new[] { "comfortable", "large" })
                {
                    c.S.ListDensity = d; PicImages.Clear();
                    w.Show("transfers"); w.SnapDetail("y1", "general"); Snap.Save(w, System.IO.Path.Combine(dir, "list-1.17.1-tiles-" + d + ".png"), 1260, 900);
                }
            }
            finally
            {
                c.S.JellyfinUrl = url; c.S.MediaServer = ms; c.S.PicturesOnline = on; c.S.PicturesOnlineOk = ok; c.S.ListDensity = dens; c.S.ListExpanded = false;
                c.SnapPics.Dispose(); c.SnapPics = keep; PicImages.Clear();
                try { if (emptyDir.Contains("HallowTorrentsSnapPics") && System.IO.Directory.Exists(emptyDir)) System.IO.Directory.Delete(emptyDir, true); } catch { }
            }
        }
    }
}
