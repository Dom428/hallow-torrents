// Hallow Torrents main window: Transfers (the VPN lock banner, the list, details: general / files / safety) and Settings.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace HallowTorrents
{
    public partial class MainWindow : Window
    {
        readonly Controller c;
        string page = "transfers";
        readonly Dictionary<string, ToggleButton> nav = new Dictionary<string, ToggleButton>();
        Border content; TextBlock sayText, meter; Button updateBtn; DispatcherTimer sayTimer;
        public bool Exiting;
        public static readonly string[][] Pages = { new[] { "transfers", "Transfers", "arrows-up-down" }, new[] { "search", "Search", "magnifying-glass" }, new[] { "rss", "RSS", "rss" }, new[] { "stats", "Statistics", "chart-simple" }, new[] { "apps", "Radarr / Sonarr", "share-from-square" }, new[] { "nas", "Media server / NAS", "folder-tree" }, new[] { "proof", "Speed & leaks", "gauge-high" }, new[] { "settings", "Settings", "gear" } };
        public static string PageId(string s)
        {
            var v = (s ?? "").Trim().ToLowerInvariant(); if (v == "list" || v == "torrents") v = "transfers"; if (v == "find" || v == "indexers") v = "search"; if (v == "webapi" || v == "radarr" || v == "sonarr" || v == "prowlarr" || v == "arr") v = "apps";
            if (v == "jellyfin" || v == "emby" || v == "plex" || v == "media" || v == "library") v = "nas";
            if (v == "speed" || v == "speedtest" || v == "leak-drill" || v == "leaks" || v == "watchdog" || v == "performance") v = "proof";
            return Pages.Any(p => p[0] == v) ? v : null;
        }

        public MainWindow(Controller controller)
        {
            c = controller;
            Ui.Dress(this, "Hallow Torrents", 1260);
            SizeToContent = SizeToContent.Manual; Height = 780; MinWidth = 980; MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Rebuild();
            Action ticked = () => Dispatcher.BeginInvoke(new Action(Refresh));
            c.Ticked += ticked;
            Closed += (s, e) => { c.Ticked -= ticked; c.MainClosed(); };
            PreviewKeyDown += OnListKeys;   // 1.17: F11 / Ctrl+E expand the list
            PreviewKeyDown += OnDeleteKey;   // 1.16.1: Delete removes the selected torrent (asks first), Shift+Delete ticks "its files too"
            PreviewKeyDown += OnKeys119;   // 1.19: the list without a mouse, Ctrl+O / U / V / F / L, Esc, Ctrl+1..4, F1 (Keys119.cs)
            AllowDrop = true;
            Drop += (s, e) =>
            {
                if (e.Data.GetDataPresent(DataFormats.FileDrop)) foreach (var f in ((string[])e.Data.GetData(DataFormats.FileDrop)).Where(x => x.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase))) AskAdd(f);
                else if (e.Data.GetDataPresent(DataFormats.Text)) { var t = ((string)e.Data.GetData(DataFormats.Text) ?? "").Trim(); if (t.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)) AskAdd(t); }
            };
        }

        // 1.14 (the calm Hallow look, like Hallow Hub 2.28): a top bar with text tabs for the everyday pages, the rarer ones in the "⋯"
        // menu (an extra tab shows while one of them is open), Settings behind the gear, and the slim status bar at the bottom.
        public static readonly string[] TabPages = { "transfers", "search", "rss", "stats" };
        public static readonly string[] MorePages = { "apps", "nas", "proof" };
        ToggleButton extraTab, gearBtn;
        public void Rebuild()
        {
            Ui.Restyle(this); Ui.TitleBar(this);
            var root = new DockPanel();
            // ---- the top bar: logo, tabs, then Update / More / Settings on the right
            var top = new Grid { Height = 56 };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var logo = Ui.Header("TORRENTS", 15); logo.Margin = new Thickness(20, 0, 20, 0); logo.VerticalAlignment = VerticalAlignment.Center;
            logo.ToolTip = "Hallow Torrents - only over your VPN"; top.Children.Add(logo);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Bottom }; Grid.SetColumn(tabs, 1);
            nav.Clear();
            foreach (var id0 in TabPages)
            {
                var id = id0; var p = Pages.First(x => x[0] == id);
                var b = new SwitchToggle { Style = Ui.S("Tab"), Content = p[1].ToUpperInvariant() };
                b.Click += (s, e) => Show(id);
                tabs.Children.Add(b); nav[id] = b;
            }
            extraTab = new SwitchToggle { Style = Ui.S("Tab"), Visibility = Visibility.Collapsed, IsChecked = true };
            extraTab.Click += (s, e) => Show(page); tabs.Children.Add(extraTab);
            top.Children.Add(tabs);
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 14, 0) }; Grid.SetColumn(right, 2);
            updateBtn = Ui.Btn("Update", () => c.InstallUpdate(), true); updateBtn.Visibility = c.PendingUpdate == null ? Visibility.Collapsed : Visibility.Visible; updateBtn.Margin = new Thickness(0, 0, 8, 0);
            if (c.PendingUpdate != null) updateBtn.Content = "Update to v" + Updater.Ver(c.PendingUpdate.Version);
            right.Children.Add(updateBtn);
            var more = Ui.Ghost("More", null, "More: Radarr / Sonarr, Media server / NAS, Speed & leaks"); more.Tag = "icon"; more.Padding = new Thickness(10, 9, 10, 9); more.Margin = new Thickness(0, 0, 2, 0);
            more.Click += (s, e) => { var m = MoreMenu(); m.PlacementTarget = more; m.Placement = PlacementMode.Bottom; m.IsOpen = true; };
            right.Children.Add(more);
            gearBtn = new SwitchToggle { Content = "Settings", Style = Ui.S("Ghost"), Tag = "icon", ToolTip = "Settings", Padding = new Thickness(10, 9, 10, 9) };
            gearBtn.Click += (s, e) => Show(page == "settings" ? "transfers" : "settings");
            right.Children.Add(gearBtn);
            top.Children.Add(right);
            var topWrap = new Border { Child = top, Background = Ui.R("Bg"), BorderBrush = Ui.R("LineDim"), BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(topWrap, Dock.Top); root.Children.Add(topWrap);
            // ---- the slim status bar: what just happened on the left, the VPN and the speeds on the right
            var bar = new DockPanel { Background = Ui.R("Side"), Height = 28 };
            meter = new TextBlock { FontSize = 11.5, Foreground = Ui.R("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) };
            DockPanel.SetDock(meter, Dock.Right); bar.Children.Add(meter);
            var slow = SlowButton(); DockPanel.SetDock(slow, Dock.Right); bar.Children.Add(slow);   // 1.19: slow mode
            sayText = new TextBlock { FontSize = 11.5, Foreground = Ui.R("TextSoft"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            bar.Children.Add(sayText);
            var barWrap = new Border { BorderBrush = Ui.R("LineDim"), BorderThickness = new Thickness(0, 1, 0, 0), Child = bar };
            DockPanel.SetDock(barWrap, Dock.Bottom); root.Children.Add(barWrap);
            content = new Border(); root.Children.Add(content);
            Content = root;
            Show(page);
        }
        ContextMenu MoreMenu()
        {
            var m = new ContextMenu();
            Func<string, string, Action, MenuItem> mi = (text, icon, act) => { var x = new MenuItem { Header = text, Icon = icon == null ? null : Icons.Make(icon, 13, Ui.R("TextSoft")) }; if (act != null) x.Click += (s, e) => act(); return x; };
            foreach (var id0 in MorePages) { var id = id0; var p = Pages.First(x => x[0] == id); m.Items.Add(mi(p[1], p[2], () => Show(id))); }
            m.Items.Add(new Separator());
            m.Items.Add(mi("Settings", "gear", () => Show("settings")));
            var ks = mi("Keyboard shortcuts", null, ShowShortcuts); ks.InputGestureText = "F1"; m.Items.Add(ks);   // 1.19
            m.Items.Add(new Separator());
            m.Items.Add(new MenuItem { Header = "Hallow Torrents v" + Program.Version, IsEnabled = false, Foreground = Ui.R("Muted") });
            return m;
        }        public void ShowUpdate(string label) { if (updateBtn == null) return; updateBtn.Content = label; updateBtn.Visibility = Visibility.Visible; }
        public void Say(string text)
        {
            if (sayText == null) return; sayText.Text = text ?? "";
            if (sayTimer != null) sayTimer.Stop();
            sayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) }; sayTimer.Tick += (s, e) => { sayTimer.Stop(); sayText.Text = ""; }; sayTimer.Start();
        }
        public void Show(string id)
        {
            page = PageId(id) ?? "transfers";
            foreach (var kv in nav) kv.Value.IsChecked = kv.Key == page;
            if (extraTab != null)
            {
                bool extra = MorePages.Contains(page); extraTab.Visibility = extra ? Visibility.Visible : Visibility.Collapsed;
                if (extra) { extraTab.Content = Pages.First(x => x[0] == page)[1].ToUpperInvariant(); extraTab.IsChecked = true; }
            }
            if (gearBtn != null) gearBtn.IsChecked = page == "settings";
            listPanel = null; statsBox = null; rssBox = null; searchBox = null; proofBox = null; nasBox = null;
            content.Child = page == "settings" ? SettingsPage() : page == "apps" ? ApiPage() : page == "rss" ? RssPage() : page == "search" ? SearchPage() : page == "stats" ? StatsPage() : page == "proof" ? ProofPage() : page == "nas" ? NasPage() : TransfersPage();
            Refresh();
        }
        public void Refresh()
        {
            UpdateSlow();   // 1.19
            if (meter != null) meter.Text = (c.Locked ? "VPN LOCK · stopped" : "VPN · " + (c.SnapMode ? "10.5.0.2" : c.Vpn.Ip + "")) + "   ↓ " + Fmt.Rate(c.DownRate) + "   ↑ " + Fmt.Rate(c.UpRate);
            if (page == "transfers" && listPanel != null) RefreshTransfers();
            else if (page == "stats" && statsBox != null) RefreshStats();
            else if (page == "rss" && rssBox != null) RefreshRss();
            else if (page == "search" && searchBox != null) RefreshSearchLock();
            else if (page == "proof" && proofBox != null) RefreshProof();
            else if (page == "nas" && nasBox != null) RefreshNas();
        }

        // ---------------- adding
        public void AskAdd(string item, string category = null)
        {
            var w = Dialogs.AddWindow(c, item, category, x => { if (x != null) { selected = x.Id; Say("Added " + x.Name + (c.Locked ? " - it starts once your VPN is connected." : ".")); Refresh(); } });
            Dialogs.Own(w, this); w.Show();
        }
        public void AskMagnet() { var w = Dialogs.MagnetWindow(m => { if (m != null) AskAdd(m); }); Dialogs.Own(w, this); w.Show(); }
        void AskFile() { var f = Dialogs.PickFile("Torrent files (*.torrent)|*.torrent"); if (f != null) AskAdd(f); }

        // ---------------- Transfers
        StackPanel bannerPanel; Border details; string selected, filter = "All", detailTab = "general"; string bannerKey;   // 1.17: the list itself is in List117.cs
        void Banners()
        {
            var vpnOk = !c.Locked; var game = c.SnapMode ? c.Game : c.Game;
            var key = vpnOk + "|" + (c.SnapMode ? "" : c.Vpn.Key + c.Vpn.Server) + "|" + game + "|" + c.S.GameMode + "|" + c.S.LegalSeen + "|" + c.S.HandlerAsked + "|" + c.S.VpnSource + "|" + TrippedText + "|" + AutoLine + "|" + NotP2p;
            if (key == bannerKey) return; bannerKey = key;
            bannerPanel.Children.Clear();
            var wd = WatchdogBanner(); if (wd != null) bannerPanel.Children.Add(wd);   // v1.5: the socket watchdog stopped everything
            if (!vpnOk && wd == null && NotP2p)
            {
                // 1.9: "P2P servers only" holds torrents on a server that isn't for P2P
                var b = Ui.Row(Ui.Btn("Switch to a P2P server", () => { var e = c.SwitchP2p(); Say(e ?? "Asked Hallow VPN to connect to a P2P server..."); }, true), Ui.Btn("VPN settings", () => Show("settings")));
                b.VerticalAlignment = VerticalAlignment.Center;
                var msg = c.SnapMode ? "Hallow VPN is connected to United States #5838, which isn't a P2P server." : c.Vpn.Message;
                bannerPanel.Children.Add(Dialogs.Banner("lock", "Amber", "AmberBg", msg + " Everything is stopped - nothing goes out until you're on a P2P server.", b));
            }
            else if (!vpnOk && wd == null)
            {
                var b = Ui.Row(Ui.Btn("Connect Hallow VPN", () => { var e = c.ConnectVpn(); Say(e ?? (VpnAuto.P2pOnly(c.S) ? "Asked Hallow VPN to connect to a P2P server..." : "Asked Hallow VPN to connect to the fastest server...")); }, true), Ui.Btn("VPN settings", () => Show("settings")));
                b.VerticalAlignment = VerticalAlignment.Center;
                var msg = c.SnapMode ? "Hallow VPN isn't connected." : c.Vpn.Message;
                var auto = AutoLine;   // 1.9: what auto-connect is doing
                bannerPanel.Children.Add(Dialogs.Banner("lock", "Red", "RedBg", "Connect your VPN to torrent. Everything is stopped - nothing goes out over your normal connection. " + msg + (auto != null ? "\n" + auto : ""), b));
            }
            else if (wd == null)
            {
                var v = c.Vpn; var where = c.SnapMode ? "Hallow VPN (10.5.0.2) · Netherlands #123" : v.Shown + " (" + v.Ip + ")" + (v.Server != null ? " · " + (v.Country ?? "") + " " + v.Server : "");
                bannerPanel.Children.Add(Dialogs.Banner("lock", "Green", "GreenBg", "Locked to your VPN: " + where + ". Every connection is bound to it; if it drops, torrents stop within a second.", null));
            }
            if (game != null && c.S.GameMode != "off")
                bannerPanel.Children.Add(Dialogs.Banner("gamepad", "Lilac", "LilacBg", c.S.GameMode == "pause" ? game + " is running - torrents are paused until you stop playing." : game + " is running - torrents are limited to " + c.S.GameKBps + " KB/s until you stop playing.", null));
            if (!c.S.LegalSeen)
            {
                var got = Ui.Btn("Got it", () => { c.S.LegalSeen = true; c.S.Save(); bannerKey = null; Banners(); }); got.VerticalAlignment = VerticalAlignment.Center;
                bannerPanel.Children.Add(Dialogs.Banner("circle-info", "Lilac", "LilacBg", Legal, got));
            }
            else if (!c.S.HandlerAsked)
            {
                var b = Ui.Row(Ui.Btn("Yes, use Hallow Torrents", () => { c.SetHandler(true); bannerKey = null; Banners(); Say("Done. If Windows still opens another app, pick Hallow Torrents in Settings > Apps > Default apps."); }, true), Ui.Btn("Not now", () => { c.S.HandlerAsked = true; c.S.Save(); bannerKey = null; Banners(); }));
                b.VerticalAlignment = VerticalAlignment.Center;
                bannerPanel.Children.Add(Dialogs.Banner("magnet", "Lilac", "LilacBg", "Open .torrent files and magnet links with Hallow Torrents? (Only for you - you can change it in Settings.)", b));
            }
        }
        // 1.9: VPN on demand - the auto-connect line under the lock banner, and the P2P hold
        string AutoLine { get { return c.SnapMode ? c.SnapAuto : c.Auto.Text; } }
        bool NotP2p { get { return c.SnapMode ? c.SnapNotP2p : c.Vpn.NotP2p; } }
        public const string Legal = "Torrenting itself is legal. Downloading or sharing copyrighted material without permission isn't. The VPN lock is for privacy - it doesn't change what the law allows.";

        // ---------------- details
        TextBlock live;
        void BuildDetails()
        {
            if (details == null) return; live = null;
            var all = c.Views(true); var v = all.FirstOrDefault(x => x.Id == selected);
            if (v == null) { details.Child = new TextBlock { Text = selected != null && selected.StartsWith("g:") ? "A show - Enter or a click opens it; pick an episode to see its details." : "Click a torrent - or use ↑ ↓ - to see its details, files and safety check. F1 lists every shortcut.", Foreground = Ui.R("Muted"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; return; }
            var dp = new DockPanel();
            var top = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, -10, 0) }; DockPanel.SetDock(tabs, Dock.Right);   // 1.14: text tabs, the open one underlined
            foreach (var t in new[] { new[] { "general", "General" }, new[] { "files", "Files" }, new[] { "trackers", "Trackers" }, new[] { "safety", "Safety & library" } })
            {
                var id = t[0]; var tb = new SwitchToggle { Content = t[1], Style = Ui.S("Tab"), IsChecked = detailTab == id, Height = 40, FontSize = 12, Padding = new Thickness(10, 0, 10, 0) };
                tb.Click += (s, e) => { detailTab = id; BuildDetails(); }; tabs.Children.Add(tb);
            }
            top.Children.Add(tabs);
            top.Children.Add(DetailsTitle(v));   // 1.17: the clean title, the raw name under it (copyable)
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            FrameworkElement body = detailTab == "files" ? FilesTab(v) : detailTab == "trackers" ? TrackersTab(v) : detailTab == "safety" ? SafetyTab(v) : GeneralTab(v);
            dp.Children.Add(body);
            details.Child = dp;
        }
        void UpdateLive()
        {
            if (live == null || selected == null) return;
            var v = c.Views(false).FirstOrDefault(x => x.Id == selected); if (v == null) return;
            live.Text = LiveText(v);
        }
        static string LiveText(TorrentView v)
        {
            return v.State + " · " + v.Progress.ToString("0.0") + "% · ↓ " + Fmt.Rate(v.DownRate) + " ↑ " + Fmt.Rate(v.UpRate) + " · downloaded " + Fmt.Bytes(v.Down) + ", uploaded " + Fmt.Bytes(v.Up) + " · ratio " + v.Ratio.ToString("0.00") +
                (v.SeedSecs > 0 ? " · seeded " + Fmt.Span(v.SeedSecs) : "") + (v.Error != null ? " · error: " + v.Error : "");
        }
        Task Do(Func<Task> f) { if (c.SnapMode) return Task.FromResult(0); return f().ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { RefreshTransfers(); BuildDetails(); }))); }
        FrameworkElement GeneralTab(TorrentView v)
        {
            var sp = new StackPanel();
            live = Ui.T(LiveText(v), 12.5, false, Ui.R("TextSoft"), 8); sp.Children.Add(live);
            var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition()); grid.ColumnDefinitions.Add(new ColumnDefinition());
            var l = new StackPanel(); var r = new StackPanel(); Grid.SetColumn(r, 1); grid.Children.Add(l); grid.Children.Add(r);
            Action<StackPanel, string, string> kv = (p, k, val) => { var d = new DockPanel { Margin = new Thickness(0, 1, 16, 1) }; var kt = Ui.Muted(k, 12); kt.Width = 100; d.Children.Add(kt); var vt = Ui.T(val ?? "-", 12); vt.TextWrapping = TextWrapping.NoWrap; vt.TextTrimming = TextTrimming.CharacterEllipsis; d.Children.Add(vt); p.Children.Add(d); };
            kv(l, "Save to", v.SavePath); kv(l, "Size", v.Size > 0 ? Fmt.Bytes(v.Size) : "not known yet"); kv(l, "Added", Nice(v.AddedAt)); kv(l, "Finished", Nice(v.CompletedAt));
            kv(r, "Info hash", v.Hash); kv(r, "Queue", QueueLine.Detail(v, waiting, c.S.MaxActive));   // 1.19: its place in line
            kv(r, "Own limits", v.DownKBps == 0 && v.UpKBps == 0 ? "none" : "↓ " + (v.DownKBps > 0 ? v.DownKBps + " KB/s" : "-") + "  ↑ " + (v.UpKBps > 0 ? v.UpKBps + " KB/s" : "-"));
            var catRow = new WrapPanel(); catRow.Children.Add(new TextBlock { Text = "Category", Width = 100, Foreground = Ui.R("Muted"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
            foreach (var cc in c.S.Categories) { var n = cc.Name; var t = new SwitchToggle { Content = n, Style = Ui.S("Chip"), IsChecked = n == v.Category, Margin = new Thickness(0, 0, 4, 2), Padding = new Thickness(8, 1, 8, 2), FontSize = 11 }; t.Click += (s, e) => { if (!c.SnapMode) c.Core.SetCategory(v.Id, n); BuildDetails(); }; catRow.Children.Add(t); }
            r.Children.Add(catRow);
            sp.Children.Add(grid);
            var sw = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            sw.Children.Add(Ui.Switch("Sequential (preview videos while they download)", v.Sequential, on => Do(() => c.Core.SetFlags(v.Id, on, v.SuperSeed))));
            var ss = Ui.Switch("Super-seeding", v.SuperSeed, on => Do(() => c.Core.SetFlags(v.Id, v.Sequential, on))); ss.Margin = new Thickness(24, 6, 0, 6); sw.Children.Add(ss);
            sp.Children.Add(sw);
            var acts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };   // 1.14: Pause / Resume framed, the rest quiet
            acts.Children.Add(v.Paused ? Ui.Btn("Resume", () => { if (!c.SnapMode) c.Core.Resume(v.Id); Refresh(); BuildDetails(); }) : Ui.Btn("Pause", () => { if (!c.SnapMode) c.Core.Pause(v.Id); Refresh(); BuildDetails(); }));
            if (!v.Complete) acts.Children.Add(Ui.Ghost(v.Forced ? "Back to the queue" : "Start now", () => SetForced(v, !v.Forced), v.Forced ? "Wait for its turn again (Ctrl+Enter)" : "Download it now without waiting for its turn in the queue (Ctrl+Enter)"));   // 1.19
            acts.Children.Add(Ui.Ghost("Move up", () => { if (!c.SnapMode) c.Core.Move(v.Id, -1); Refresh(); }));
            acts.Children.Add(Ui.Ghost("Move down", () => { if (!c.SnapMode) c.Core.Move(v.Id, 1); Refresh(); }));
            acts.Children.Add(Ui.Ghost("Speed limits...", () => { var w = Dialogs.LimitsWindow(v.Name, v.DownKBps, v.UpKBps, a => { if (a != null) Do(() => c.Core.SetLimits(v.Id, a[0], a[1])); }); Dialogs.Own(w, this); w.ShowDialog(); }));
            acts.Children.Add(Ui.Ghost("Force recheck", () => { if (c.SnapMode) return; c.Core.Recheck(v.Id).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => Say(t.Result ?? "Checking its files...")))); }));
            acts.Children.Add(Ui.Ghost("Move storage...", () => AskMoveStorage(v)));
            acts.Children.Add(Ui.Ghost("Open folder", () => c.OpenFolder(c.SnapMode ? null : c.Core.RootOf(v.Id) ?? v.SavePath)));
            acts.Children.Add(Ui.Danger("Remove", () => AskRemove(v, false)));   // 1.16.1: the same dialog the Delete key opens
            sp.Children.Add(acts);
            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        static string Nice(string iso) { DateTime d; return DateTime.TryParse(iso, out d) ? d.ToString("d MMM yyyy, HH:mm") : null; }
        FrameworkElement FilesTab(TorrentView v)
        {
            var sp = new StackPanel();
            if (v.Files.Count == 0) { sp.Children.Add(Ui.Muted(c.Locked ? "The file list arrives once it starts - it needs your VPN connected." : "Getting its file list from peers...", 12.5)); return sp; }
            var names = new[] { "Skip", "Low", "Normal", "High" };
            // v1.1: rename a folder; one priority for every file
            var head = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (v.Files.Any(f => (f.Rel ?? f.Path).Contains("\\"))) head.Children.Add(Small("Rename folder...", () => AskRenameFolder(v)));
            var allLabel = Ui.Muted("All files:", 11.5); allLabel.VerticalAlignment = VerticalAlignment.Center; allLabel.Margin = new Thickness(4, 0, 4, 0); head.Children.Add(allLabel);
            for (int p = 0; p < 4; p++) { var pp = p; head.Children.Add(Small(names[p], () => Do(async () => { foreach (var f in v.Files) await c.Core.SetFilePrio(v.Id, f.Index, pp); }))); }
            sp.Children.Add(head);
            foreach (var f in v.Files)
            {
                var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                var pr = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(pr, Dock.Right);
                var ff = f; var ren = Small("Rename", () => AskRenameFile(v, ff)); ren.Margin = new Thickness(6, 0, 0, 0);
                for (int p = 0; p < 4; p++)
                {
                    var pp = p; var fi = f.Index; var t = new SwitchToggle { Content = names[p], Style = Ui.S("Chip"), IsChecked = f.Prio == p, Margin = new Thickness(3, 0, 0, 0), Padding = new Thickness(7, 1, 7, 1), FontSize = 11 };
                    t.Click += (s, e) => Do(() => c.Core.SetFilePrio(v.Id, fi, pp)); pr.Children.Add(t);
                }
                pr.Children.Add(ren);
                row.Children.Add(pr);
                var pct = Ui.Num(f.Progress.ToString("0") + "%", 11.5, Ui.R("Muted")); pct.Width = 46; DockPanel.SetDock(pct, Dock.Right); row.Children.Add(pct);
                var sz = Ui.Num(Fmt.Bytes(f.Length), 11.5, Ui.R("Muted")); sz.Width = 74; DockPanel.SetDock(sz, Dock.Right); row.Children.Add(sz);
                var flagged = v.Flags.Any(x => x.StartsWith(f.Path + "|"));
                var nm = new TextBlock { Text = f.Rel ?? f.Path, ToolTip = f.Rel != null && f.Rel != f.Path ? "In the torrent: " + f.Path : null, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Foreground = f.Prio == 0 ? Ui.R("Faint") : flagged ? Ui.R("Amber") : Ui.R("Text") };
                row.Children.Add(nm); sp.Children.Add(row);
            }
            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
        FrameworkElement SafetyTab(TorrentView v)
        {
            var sp = new StackPanel();
            if (v.Flags.Count > 0)
            {
                sp.Children.Add(Dialogs.Banner("triangle-exclamation", "Amber", "AmberBg", "Check before opening. Hallow Torrents never opens downloads by itself.", null));
                foreach (var f in v.Flags.Take(8)) { var p = f.Split('|'); sp.Children.Add(Ui.T("• " + p[0] + " - " + (p.Length > 1 ? p[1] : ""), 12, false, Ui.R("Text"))); }
            }
            else sp.Children.Add(Ui.T("No suspicious files (programs, scripts or shortcuts in a video / music download, or disguised names).", 12.5, false, Ui.R("TextSoft"), 4));
            var scan = string.IsNullOrEmpty(v.Scan) ? (v.Complete ? "Not scanned." : "Scanned for viruses when it finishes.") : DefenderScan.Shown(v.ScanText) ?? "";
            var sc = Ui.T(scan, 12.5, false, v.Scan == "threats" ? Ui.R("Red") : v.Scan == "clean" ? Ui.R("Green") : Ui.R("TextSoft")); sc.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(sc);
            var cat = c.S.Cat(v.Category);
            var lib = cat != null && cat.Handoff && !string.IsNullOrWhiteSpace(cat.LibraryFolder) ? "Library: " + (v.Handoff ?? (v.Complete ? "not handed off yet." : (cat.Move ? "moved" : "copied") + " to " + cat.LibraryFolder + " when it finishes.")) : "Library: no hand-off for " + (v.Category ?? "this category") + " (set one up in Settings > Categories).";
            sp.Children.Add(Ui.T(lib, 12.5, false, Ui.R("TextSoft"), 6));
            var acts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            if (v.Complete) { acts.Children.Add(Ui.Btn("Scan again", () => c.ScanAgain(v.Id))); acts.Children.Add(Ui.Btn("Send to library", () => c.SendToLibrary(v.Id))); }
            sp.Children.Add(acts);
            return new ScrollViewer { Content = sp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        }
    }
}
