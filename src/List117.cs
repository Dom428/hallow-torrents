// Hallow Torrents 1.17 - the Transfers list, new look: a poster (or a wide banner in Large rows) on the left, the clean title
// ("The Gilded Age · S4 E3 · Aint That Good News", "Wildwood (2026)") with kind and quality chips under it, the raw name in the
// tooltip and the details; episodes of one show grouped under a show row; a filter bar (All / Movies / Shows / Other, the states,
// a search box); three densities (Compact - no pictures, Comfortable, Large) and an expanded list without the details pane
// (F11 or Ctrl+E). The list is virtualized: only the rows on screen are built, so 500+ torrents stay quick.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HallowTorrents
{
    public partial class MainWindow
    {
        ListBox listPanel;
        readonly ObservableCollection<LItem> items = new ObservableCollection<LItem>();
        readonly Dictionary<string, LItem> itemById = new Dictionary<string, LItem>();
        string kindFilter = "All", search = "";
        TextBlock countText; FrameworkElement headRow; Dictionary<string, int> waiting;   // 1.19: the empty state is in Keys119.cs; waiting = each queued download's place in line
        bool picsHooked;
        // copying a name: the real clipboard only in the app itself (tests and --snap swap it)
        public static Action<string> CopyText = s => { if (!Snap.On) try { Clipboard.SetText(s); } catch { } };

        string Density { get { return c.S.ListDensity ?? "comfortable"; } }
        public static double RowHeight(string density) { return density == "compact" ? 38 : density == "large" ? 104 : 62; }
        public static double ChildHeight(string density) { return density == "compact" ? 38 : density == "large" ? 74 : 54; }   // an episode under its show: no picture, so lower
        // compact keeps 1.16's ten columns; comfortable and large put down/up and peers/ratio on two lines to make room for pictures
        public static double[] ColsFor(string density)
        {
            if (density == "compact") return new double[] { 34, -1, 80, 168, 128, 84, 84, 76, 70, 56 };
            return new double[] { density == "large" ? 172 : 52, -1, 74, 132, 114, 98, 64, 78 };
        }
        static string[] ColNamesFor(string density)
        {
            if (density == "compact") return new[] { "#", "Name", "Size", "Progress", "Status", "Down", "Up", "ETA", "Peers", "Ratio" };
            return new[] { "", "Name", "Size", "Progress", "Status", "Speed", "ETA", "Peers" };
        }
        static Grid ColGrid(string density)
        {
            var g = new Grid();
            foreach (var w in ColsFor(density)) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return g;
        }
        // F11 / Ctrl+E on the Transfers page: the list fills the window (the details pane hides); again to bring it back
        public static bool ExpandKey(Key key, ModifierKeys mods, string page)
        {
            if (page != "transfers") return false;
            if (key == Key.F11 && (mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)) == 0) return true;
            return key == Key.E && (mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift)) == ModifierKeys.Control;
        }
        void OnListKeys(object sender, KeyEventArgs e)
        {
            if (!ExpandKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, page)) return;
            e.Handled = true; SetExpanded(!c.S.ListExpanded);
        }
        public void SetExpanded(bool on) { c.S.ListExpanded = on; c.S.Save(); if (page == "transfers") Show("transfers"); }
        public void SetDensity(string d) { c.S.ListDensity = d; c.S.Save(); PicImages.Clear(); if (page == "transfers") Show("transfers"); }
        public void SetGrouping(bool on) { c.S.GroupShows = on; c.S.Save(); if (page == "transfers") Show("transfers"); }
        public void SnapList(string kind, string text) { kindFilter = kind ?? "All"; search = text ?? ""; }   // --snap
        public void SnapOpen(string groupKey) { if (!c.S.OpenShows.Contains(groupKey)) c.S.OpenShows.Add(groupKey); }

        FrameworkElement TransfersPage()
        {
            bannerKey = null; items.Clear(); itemById.Clear(); RowHost.Owner = this;
            if (!picsHooked) { picsHooked = true; c.PictureChanged += key => { foreach (var it in items) if (it.R != null && Pictures.KeyOf(it.R) == key) it.Touch(); }; }
            HookRetry();   // 1.17.1: a picture source changed - look again (List1171.cs)
            var dp = new DockPanel { Margin = new Thickness(24, 16, 24, 14) };
            // 1.14: one main action (Add torrent file, in the accent), the rest quiet; Pause / Resume / Remove all on the right
            var top = new DockPanel();
            var all = Ui.Row(Ui.Ghost("Pause all", () => { if (!c.SnapMode) c.Core.PauseAll(); Refresh(); }), Ui.Ghost("Resume all", () => { if (!c.SnapMode) c.Core.ResumeAll(); Refresh(); }), Ui.Ghost("Remove all", AskRemoveAll));   // 1.12: Remove all
            ((FrameworkElement)all.Children[all.Children.Count - 1]).Margin = new Thickness(0);
            DockPanel.SetDock(all, Dock.Right); top.Children.Add(all);
            var acts = Ui.Row(Ui.Btn("Add torrent file", AskFile, true), Ui.Ghost("Add magnet link", AskMagnet), Ui.Ghost("Create torrent", AskCreate));
            top.Children.Add(acts);
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            bannerPanel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) }; DockPanel.SetDock(bannerPanel, Dock.Top); dp.Children.Add(bannerPanel);
            var bar = FilterBar(); DockPanel.SetDock(bar, Dock.Top); dp.Children.Add(bar);
            details = new Border { Height = 250, Background = Ui.R("Panel"), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(18, 4, 18, 12) };
            if (c.S.ListExpanded) details.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(details, Dock.Bottom); dp.Children.Add(details);
            var dens = Density;
            var head = ColGrid(dens); head.Margin = new Thickness(4, 6, 4, 2);
            var names = ColNamesFor(dens); int rightFrom = dens == "compact" ? 5 : 5;
            for (int i = 0; i < names.Length; i++) { var t = new TextBlock { Text = names[i].ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.R("Muted"), Margin = new Thickness(8, 4, 8, 4), HorizontalAlignment = i >= rightFrom ? HorizontalAlignment.Right : HorizontalAlignment.Left }; Grid.SetColumn(t, i); head.Children.Add(t); }
            var listBox = new DockPanel();
            var strip = PicStripMake(); DockPanel.SetDock(strip, Dock.Top); listBox.Children.Add(strip);   // 1.17.1: "Posters need a source."
            DockPanel.SetDock(head, Dock.Top); listBox.Children.Add(head); headRow = head;
            listPanel = new ListBox { ItemsSource = items, Background = Brushes.Transparent, Foreground = Ui.R("Text"), BorderThickness = new Thickness(0), Padding = new Thickness(0, 0, 0, 4), Focusable = false };
            ScrollViewer.SetHorizontalScrollBarVisibility(listPanel, ScrollBarVisibility.Disabled);
            ScrollViewer.SetCanContentScroll(listPanel, true);
            VirtualizingPanel.SetIsVirtualizing(listPanel, true);
            VirtualizingPanel.SetVirtualizationMode(listPanel, VirtualizationMode.Recycling);
            var cs = new Style(typeof(ListBoxItem));
            var tpl = new ControlTemplate(typeof(ListBoxItem)); tpl.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
            cs.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            cs.Setters.Add(new Setter(UIElement.FocusableProperty, false));
            cs.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            listPanel.ItemContainerStyle = cs;
            listPanel.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(RowHost)) };
            // 1.19: the list and its empty state ("No torrents yet" with the Add buttons, or "Nothing ... matches" with Clear filters) share the space
            var area = new Grid(); area.Children.Add(listPanel); area.Children.Add(EmptyBoxMake());
            listBox.Children.Add(area);
            dp.Children.Add(new Border { Child = listBox, Background = Ui.R("Panel"), CornerRadius = new CornerRadius(10) });
            BuildDetails();
            return dp;
        }

        FrameworkElement FilterBar()
        {
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            // right: search, the count, View, expand
            var right = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(right, Dock.Right);
            countText = Ui.Muted("", 11.5); countText.VerticalAlignment = VerticalAlignment.Center; countText.Margin = new Thickness(0, 0, 8, 0); right.Children.Add(countText);
            var sg = new Grid { Width = 160, VerticalAlignment = VerticalAlignment.Center };
            var sf = Ui.Field(search); sf.ToolTip = "Search titles and names (Ctrl+F; Esc clears it)"; listSearch = sf;
            var ph = Ui.Muted("Search", 12); ph.IsHitTestVisible = false; ph.Margin = new Thickness(12, 0, 0, 0); ph.VerticalAlignment = VerticalAlignment.Center; ph.Visibility = string.IsNullOrEmpty(search) ? Visibility.Visible : Visibility.Collapsed;
            sf.TextChanged += (s, e) => { search = sf.Text; ph.Visibility = string.IsNullOrEmpty(sf.Text) ? Visibility.Visible : Visibility.Collapsed; RefreshTransfers(); };
            sg.Children.Add(sf); sg.Children.Add(ph); right.Children.Add(sg);
            var view = new Button { Style = Ui.S("Ghost"), Margin = new Thickness(6, 0, 0, 0), ToolTip = "How the list looks", Content = Icons.WithText("chevron-down", "View", 10, Ui.R("TextSoft")) };
            view.Click += (s, e) => { var m = ViewMenu(); m.PlacementTarget = view; m.Placement = PlacementMode.Bottom; m.IsOpen = true; };
            right.Children.Add(view);
            var exp = new Button { Style = Ui.S("Ghost"), Margin = new Thickness(2, 0, 0, 0), Padding = new Thickness(9, 6, 9, 6), ToolTip = c.S.ListExpanded ? "Show the details again (F11 or Ctrl+E)" : "Expand the list (F11 or Ctrl+E)",
                Content = Icons.Make(c.S.ListExpanded ? "compress" : "expand", 13, Ui.R("TextSoft")) };
            exp.Click += (s, e) => SetExpanded(!c.S.ListExpanded);
            right.Children.Add(exp);
            row.Children.Add(right);
            // left: the kind, then the state (a state pill clicked again shows every state)
            var left = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            var kinds = new List<ToggleButton>(); var states = new List<ToggleButton>();
            foreach (var k in ListModel.Kinds)
            {
                var kk = k; var t = new ToggleButton { Content = k, Style = Ui.S("Pill"), IsChecked = k == kindFilter, Margin = new Thickness(0, 0, 4, 0) };
                t.Click += (s, e) => { kindFilter = kk; foreach (var o in kinds) o.IsChecked = (string)o.Content == kk; RefreshTransfers(); };
                kinds.Add(t); left.Children.Add(t);
            }
            left.Children.Add(new Border { Width = 1, Height = 18, Background = Ui.R("Line"), Margin = new Thickness(8, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center });
            foreach (var f in new[] { "Downloading", "Seeding", "Paused", "Done", "Flagged" })
            {
                var ff = f; var t = new ToggleButton { Content = f, Style = Ui.S("Pill"), IsChecked = f == filter, Margin = new Thickness(0, 0, 4, 0) };
                t.Click += (s, e) => { filter = filter == ff ? "All" : ff; foreach (var o in states) o.IsChecked = (string)o.Content == filter; RefreshTransfers(); };
                states.Add(t); left.Children.Add(t);
            }
            row.Children.Add(left);
            return row;
        }
        ContextMenu ViewMenu()
        {
            var m = new ContextMenu();
            foreach (var d in new[] { new[] { "compact", "Compact - no pictures" }, new[] { "comfortable", "Comfortable - small posters" }, new[] { "large", "Large - big posters and banners" } })
            {
                var id = d[0]; var x = new MenuItem { Header = d[1], IsCheckable = true, IsChecked = Density == id }; x.Click += (s, e) => SetDensity(id); m.Items.Add(x);
            }
            m.Items.Add(new Separator());
            var g = new MenuItem { Header = "Group episodes by show", IsCheckable = true, IsChecked = c.S.GroupShows }; g.Click += (s, e) => SetGrouping(!c.S.GroupShows); m.Items.Add(g);
            if (c.S.UngroupedShows.Count > 0) { var u = new MenuItem { Header = "Group every show again" }; u.Click += (s, e) => { c.S.UngroupedShows.Clear(); c.S.Save(); RefreshTransfers(); }; m.Items.Add(u); }
            m.Items.Add(new Separator());
            var ex = new MenuItem { Header = c.S.ListExpanded ? "Show the details pane" : "Expand the list", InputGestureText = "F11" }; ex.Click += (s, e) => SetExpanded(!c.S.ListExpanded); m.Items.Add(ex);
            return m;
        }

        void RefreshTransfers()
        {
            Banners(); PicStripUpdate();
            var everything = c.Views(false);
            waiting = QueueLine.Waiting(everything);   // 1.19: "Queued · 2nd"
            var want = ListModel.Arrange(everything, null, kindFilter, filter, search, c.S.GroupShows, c.S.UngroupedShows, c.S.OpenShows);
            Sync(want);
            int torrents = want.Sum(x => x.IsGroup ? (x.Open ? 0 : x.Count) : 1);
            bool filtered = kindFilter != "All" || filter != "All" || !string.IsNullOrWhiteSpace(search);
            if (countText != null) { var n = everything.Count; countText.Text = !filtered ? n + (n == 1 ? " torrent" : " torrents") : torrents + " of " + n; }
            UpdateEmpty(everything.Count, want.Count == 0);   // 1.19 (Keys119.cs)
            if (headRow != null) headRow.Visibility = everything.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            if (details != null) details.Visibility = c.S.ListExpanded || everything.Count == 0 ? Visibility.Collapsed : Visibility.Visible;   // nothing to show details of
            UpdateLive();
        }
        // the shown list follows the new one (1.19: Keys119.cs SyncList - quick with thousands of rows)
        void Sync(List<LItem> want) { SyncList(items, itemById, want); }
        public void Select(string id)
        {
            var old = selected; selected = id; LItem a;
            if (old != null && itemById.TryGetValue(old, out a)) a.Touch();
            if (id != null && itemById.TryGetValue(id, out a)) a.Touch();
            BuildDetails();
        }
        public void SnapDetail(string id, string tab) { detailTab = tab; Select(id); }
        void ToggleShow(string key)
        {
            if (!c.S.OpenShows.Remove(key)) c.S.OpenShows.Add(key);
            c.S.Save(); RefreshTransfers();
        }
        void Ungroup(string key, bool off)
        {
            if (off) { if (!c.S.UngroupedShows.Contains(key)) c.S.UngroupedShows.Add(key); } else c.S.UngroupedShows.Remove(key);
            c.S.Save(); RefreshTransfers();
        }

        // the details pane: the clean title, and the raw name (muted, with a copy button) under it
        FrameworkElement DetailsTitle(TorrentView v)
        {
            var r = ReleaseName.Of(v.Name ?? "");
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
            var title = Ui.T(r.Kind == "other" ? v.Name : ListText.Line(r), 15, true); title.TextWrapping = TextWrapping.NoWrap; title.TextTrimming = TextTrimming.CharacterEllipsis; title.ToolTip = ListText.Tip(r, v.Name); sp.Children.Add(title);
            if (r.Kind != "other")
            {
                var line = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
                var copy = new Button { Style = Ui.S("Ghost"), Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Copy the name", Content = Icons.Make("copy", 11, Ui.R("Muted")), VerticalAlignment = VerticalAlignment.Center };
                var name = v.Name; copy.Click += (s, e) => { CopyText(name); Say("Copied the name."); };
                DockPanel.SetDock(copy, Dock.Right); line.Children.Add(copy);
                var rt = new TextBox { Text = v.Name, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Ui.R("Muted"), FontSize = 11.5, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.NoWrap };
                line.Children.Add(rt); sp.Children.Add(line);
            }
            return sp;
        }

        // ---- the right-click menu and "Change picture..."
        ContextMenu RowMenu(LItem it)
        {
            var m = new ContextMenu();
            Func<string, string, Action, MenuItem> mi = (text, icon, act) => { var x = new MenuItem { Header = text, Icon = icon == null ? null : Icons.Make(icon, 13, Ui.R("TextSoft")) }; if (act != null) x.Click += (s, e) => act(); return x; };
            var r = it.R; var key = Pictures.KeyOf(r);
            if (key != null) m.Items.Add(mi("Change picture...", "image", () => AskPicture(it)));
            if (!it.IsGroup && it.V != null) { var name = it.V.Name; m.Items.Add(mi("Copy name", "copy", () => { CopyText(name); Say("Copied the name."); })); }
            var show = ListModel.ShowKey(r);
            if (show != null && c.S.GroupShows)
            {
                m.Items.Add(new Separator());
                if (it.IsGroup) { m.Items.Add(mi(it.Open ? "Close this show" : "Open this show", it.Open ? "chevron-down" : "chevron-right", () => ToggleShow(show))); m.Items.Add(mi("Don't group this show", "layer-group", () => Ungroup(show, true))); }
                else if (c.S.UngroupedShows.Contains(show)) m.Items.Add(mi("Group this show again", "layer-group", () => Ungroup(show, false)));
                else if (it.Child) m.Items.Add(mi("Don't group this show", "layer-group", () => Ungroup(show, true)));
            }
            if (!it.IsGroup && it.V != null)
            {
                // 1.19: pause / resume, start now, the queue's ends - then Remove
                var v = it.V; m.Items.Add(new Separator());
                var pr = mi(v.Paused ? "Resume" : "Pause", v.Paused ? "play" : "pause", () => { if (!c.SnapMode) { if (v.Paused) c.Core.Resume(v.Id); else c.Core.Pause(v.Id); } Refresh(); BuildDetails(); }); pr.InputGestureText = "Space"; m.Items.Add(pr);
                if (!v.Complete) { var fs = mi(v.Forced ? "Back to the queue" : "Start now (skip the queue)", "play", () => SetForced(v, !v.Forced)); fs.InputGestureText = "Ctrl+Enter"; m.Items.Add(fs); }
                var top = mi("Move to the top of the queue", "arrow-up", () => MoveIt(v, int.MinValue)); top.InputGestureText = "Ctrl+Home"; m.Items.Add(top);
                var bot = mi("Move to the bottom", "arrow-down", () => MoveIt(v, int.MaxValue)); bot.InputGestureText = "Ctrl+End"; m.Items.Add(bot);
                m.Items.Add(new Separator()); var rm = mi("Remove...", "trash-can", () => AskRemove(v, false)); rm.InputGestureText = "Delete"; m.Items.Add(rm);
            }
            return m;
        }
        void AskPicture(LItem it)
        {
            var p = c.PicsNow; var r = it.R;
            if (p == null || !p.On) { Say("Pictures are off - turn them on in Settings > Pictures."); return; }
            var title = r.Title;
            var w = Dialogs.Make("Change picture", 460); var sp = Dialogs.Body(w);
            sp.Children.Add(Ui.T("Change the picture for " + title, 15, true, null, 8));
            sp.Children.Add(Ui.Muted("Pick a picture of your own (it's kept even when the look-ups find another), or look it up again in the places turned on in Settings > Pictures.", 12.5, 4));
            var e0 = p.Cache.Find(Pictures.KeyOf(r));
            if (e0 != null && !e0.Miss) sp.Children.Add(Ui.Muted("Now from: " + e0.Source, 12, 0));
            var row = Dialogs.Buttons(sp);
            var first = it.IsGroup ? it.Members.FirstOrDefault() : it.V;
            var id = first == null ? null : first.Id; var complete = first != null && first.Complete;
            var pick = Ui.Btn("Choose a file...", () =>
            {
                var f = Dialogs.PickFile("Pictures (*.jpg;*.jpeg;*.png;*.bmp;*.gif)|*.jpg;*.jpeg;*.png;*.bmp;*.gif"); if (f == null) return;
                var err = p.SetOwn(r, f); w.Close(); Say(err ?? "Picture changed.");
            }, true);
            var again = Ui.Btn("Search again", () => { p.SearchAgain(r, () => c.FoldersOf(id), complete); w.Close(); Say("Looking for a picture of " + title + "..."); });
            var cancel = Ui.Btn("Cancel", () => w.Close()); cancel.IsCancel = true;
            foreach (var b in new[] { pick, again, cancel }) { b.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(b); }
            Dialogs.Own(w, this); w.ShowDialog();
        }
        public Window SnapPictureDialog(string id)   // --snap: the dialog without showing it
        {
            LItem it; if (!itemById.TryGetValue(id, out it)) return null;
            var r = it.R; var w = Dialogs.Make("Change picture", 460); var sp = Dialogs.Body(w);
            sp.Children.Add(Ui.T("Change the picture for " + r.Title, 15, true, null, 8));
            sp.Children.Add(Ui.Muted("Pick a picture of your own (it's kept even when the look-ups find another), or look it up again in the places turned on in Settings > Pictures.", 12.5, 4));
            sp.Children.Add(Ui.Muted("Now from: Jellyfin", 12, 0));
            var row = Dialogs.Buttons(sp);
            foreach (var b in new[] { Ui.Btn("Choose a file...", null, true), Ui.Btn("Search again", null), Ui.Btn("Cancel", null) }) { b.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(b); }
            return w;
        }

        // ---- one row, drawn for whatever item the list hands it (rows are recycled while scrolling)
        public class RowHost : Border
        {
            public static MainWindow Owner;
            readonly MainWindow o; readonly string dens; LItem it;
            readonly Grid g; readonly TextBlock num, title, sub, raw, size, pct, state, down, up, eta, peers, ratio;
            readonly Border fill, pic; readonly StackPanel chips; readonly ContentControl chev;
            public RowHost()
            {
                o = Owner; dens = o.Density;
                Height = RowHeight(dens); CornerRadius = new CornerRadius(6); Margin = new Thickness(4, 0, 4, 2); Background = Brushes.Transparent; Cursor = Cursors.Hand;
                g = ColGrid(dens); Child = g;
                Func<int, bool, TextBlock> cell = (col, rightAlign) => { var t = new TextBlock { FontSize = 12, Margin = new Thickness(8, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = rightAlign ? HorizontalAlignment.Right : HorizontalAlignment.Left }; Grid.SetColumn(t, col); g.Children.Add(t); return t; };
                bool compact = dens == "compact";
                if (compact) { num = cell(0, false); num.Foreground = Ui.R("Muted"); num.FontSize = 11.5; }
                else
                {
                    pic = new Border { CornerRadius = new CornerRadius(dens == "large" ? 6 : 4), ClipToBounds = true, Margin = new Thickness(8, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(pic, 0); g.Children.Add(pic);
                }
                // the name cell: [chevron] title, then chips (and the raw name in Large)
                var nameCell = new DockPanel { Margin = new Thickness(compact ? 8 : 10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(nameCell, 1);
                chev = new ContentControl { Width = 16, Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed }; DockPanel.SetDock(chev, Dock.Left); nameCell.Children.Add(chev);
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                title = new TextBlock { FontSize = compact ? 12.5 : 13, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = compact ? FontWeights.Normal : FontWeights.SemiBold };
                chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, compact ? 0 : 4, 0, 0), ClipToBounds = true };
                sub = new TextBlock { FontSize = 11, Foreground = Ui.R("Muted"), Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                raw = new TextBlock { FontSize = 11, Foreground = Ui.R("Faint"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 5, 0, 0) };
                if (compact)
                {
                    var one = new DockPanel(); DockPanel.SetDock(chips, Dock.Right); chips.Margin = new Thickness(8, 0, 0, 0); one.Children.Add(chips); one.Children.Add(title); lines.Children.Add(one);
                }
                else { lines.Children.Add(title); var cr = new StackPanel { Orientation = Orientation.Horizontal }; cr.Children.Add(chips); cr.Children.Add(sub); lines.Children.Add(cr); if (dens == "large") lines.Children.Add(raw); }
                nameCell.Children.Add(lines); g.Children.Add(nameCell);
                size = cell(2, false); size.Foreground = Ui.R("TextSoft");
                var pg = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(pg, 3);
                double bw = compact ? 96 : 64;
                var barG = new Grid { Width = bw, Height = 6, VerticalAlignment = VerticalAlignment.Center };
                barG.Children.Add(new Border { Background = Ui.R("LineDim"), CornerRadius = new CornerRadius(3) });
                fill = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(3), Width = 0 }; barG.Children.Add(fill);
                pg.Children.Add(barG); pct = new TextBlock { FontSize = 11.5, Margin = new Thickness(10, 0, 0, 0), Foreground = Ui.R("TextSoft"), VerticalAlignment = VerticalAlignment.Center }; pg.Children.Add(pct); g.Children.Add(pg);
                state = cell(4, false);
                if (compact) { down = cell(5, true); up = cell(6, true); eta = cell(7, true); peers = cell(8, true); ratio = cell(9, true); }
                else
                {
                    Func<int, TextBlock[]> two = col =>
                    {
                        var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 0, 8, 0) }; Grid.SetColumn(sp, col);
                        var a = new TextBlock { FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right }; var b = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right, Foreground = Ui.R("Muted"), Margin = new Thickness(0, 2, 0, 0) };
                        sp.Children.Add(a); sp.Children.Add(b); g.Children.Add(sp); return new[] { a, b };
                    };
                    var sp1 = two(5); down = sp1[0]; up = sp1[1]; eta = cell(6, true); var sp2 = two(7); peers = sp2[0]; ratio = sp2[1];
                }
                foreach (var t in compact ? new[] { down, up, eta, peers, ratio } : new[] { down, eta, peers }) t.Foreground = Ui.R("TextSoft");
                DataContextChanged += (s, e) =>
                {
                    var old = e.OldValue as LItem; if (old != null) old.Changed -= Draw;
                    it = e.NewValue as LItem; if (it != null) it.Changed += Draw;
                    Draw();
                };
                MouseEnter += (s, e) => Paint(true);
                MouseLeave += (s, e) => Paint(false);
                MouseLeftButtonUp += (s, e) => { if (it == null) return; if (it.IsGroup) { o.selected = it.Id; o.ToggleShow(it.GroupKey); } else o.Select(it.Id); };
                MouseRightButtonUp += (s, e) => { if (it == null) return; if (!it.IsGroup) o.Select(it.Id); var m = o.RowMenu(it); m.PlacementTarget = this; m.IsOpen = true; e.Handled = true; };
            }
            void Paint(bool hover)
            {
                if (it == null) return;
                Background = it.Id == o.selected ? Ui.R("RowSel") : hover ? Ui.R("RowHover") : it.Child ? Ui.R("RowChild") : Brushes.Transparent;
            }
            static Border Chip(string text, string fg, string bg)
            {
                return new Border { Background = Ui.R(bg), CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 1, 6, 2), Margin = new Thickness(0, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = text, FontSize = 10.5, Foreground = Ui.R(fg), FontWeight = FontWeights.SemiBold } };
            }
            public static string[] KindColors(string label)
            {
                switch (label)
                {
                    case "Movie": return new[] { "Lilac", "LilacBg" };
                    case "Show": return new[] { "Green", "GreenBg" };
                    case "Pack": return new[] { "Amber", "AmberBg" };
                    case "Collection": return new[] { "Lilac", "LilacBg" };
                }
                return new[] { "Muted", "PanelHi" };
            }
            void Draw()
            {
                if (it == null) return;
                var r = it.R ?? ReleaseName.Of(it.V != null ? it.V.Name : "");
                bool compact = dens == "compact", g0 = it.IsGroup;
                // the name
                var label = g0 ? r.Title : ListText.Line(r);   // 1.17.1: a collection shows two titles, then "+N more"
                if (it.Child && r.IsShow) label = ChildLine(r);
                title.Text = label;
                var rawName = g0 ? string.Join("\n", it.Members.Take(12).Select(m => m.Name)) + (it.Count > 12 ? "\n..." : "") : it.V.Name;
                ToolTip = g0 ? rawName : ListText.Tip(r, rawName);
                raw.Text = g0 ? "" : it.V.Name; raw.Visibility = g0 ? Visibility.Collapsed : Visibility.Visible;
                Height = it.Child ? ChildHeight(dens) : RowHeight(dens);
                chev.Visibility = g0 || it.Child ? Visibility.Visible : Visibility.Collapsed;
                chev.Content = g0 ? Icons.Make(it.Open ? "chevron-down" : "chevron-right", 10, Ui.R("TextSoft")) : null;
                chips.Children.Clear();
                var kc = KindColors(g0 ? "Show" : r.KindLabel);
                if (!(compact && r.Kind == "other")) chips.Children.Add(Chip(g0 ? "Show" : r.KindLabel, kc[0], kc[1]));
                if (!g0) foreach (var ch in r.Chips.Take(compact ? 2 : 4)) chips.Children.Add(Chip(ch, "TextSoft", "PanelHi"));
                bool warn = g0 ? it.Flagged : it.V.Flagged || it.V.Scan == "threats";
                if (warn) chips.Children.Add(Chip("Check before opening", "Amber", "AmberBg"));
                if (!g0 && it.V.Forced && !compact) chips.Children.Add(Chip("Skips the queue", "TextSoft", "PanelHi"));   // 1.19: started now
                sub.Text = g0 ? it.CountText : "";
                sub.Visibility = g0 && !compact ? Visibility.Visible : Visibility.Collapsed;
                if (g0 && compact) chips.Children.Add(new TextBlock { Text = it.CountText, FontSize = 11, Foreground = Ui.R("Muted"), VerticalAlignment = VerticalAlignment.Center });
                // the numbers
                long sz = g0 ? it.Size : it.V.Size; double prog = g0 ? it.Progress : it.V.Progress; string st = g0 ? it.State : it.V.Error != null ? "Error" : it.V.State ?? "";
                bool complete = g0 ? it.Complete : it.V.Complete, paused = !g0 && it.V.Paused;
                if (num != null) num.Text = g0 ? "" : it.V.Queue.ToString();
                size.Text = sz > 0 ? Fmt.Bytes(sz) : "?";
                pct.Text = prog.ToString("0.0") + "%"; fill.Width = Math.Max(0, Math.Min(1, prog / 100)) * (compact ? 96 : 64);
                fill.Background = complete ? Ui.R("Green") : paused || st.StartsWith("Waiting") || st.StartsWith("Paused") ? Ui.R("Faint") : Ui.R("AccentBrush");
                fill.Visibility = prog > 0 ? Visibility.Visible : Visibility.Collapsed;
                state.Text = g0 || it.V.Error != null ? st : QueueLine.State(it.V, o.waiting);   // 1.19: "Queued · 2nd"
                state.Foreground = st == "Waiting for VPN" || st == "Error" ? Ui.R("Red") : st == "Seeding" || st.StartsWith("Done") ? Ui.R("Green") : st.StartsWith("Paused") ? Ui.R("Muted") : Ui.R("Text");
                long dr = g0 ? it.DownRate : it.V.DownRate, ur = g0 ? it.UpRate : it.V.UpRate;
                if (compact) { down.Text = Fmt.Rate(dr); up.Text = Fmt.Rate(ur); }
                else { down.Text = "↓ " + Fmt.Rate(dr); up.Text = "↑ " + Fmt.Rate(ur); }
                eta.Text = g0 || it.V.Complete ? "" : it.V.Eta.HasValue ? Plan.Eta((long)it.V.Eta.Value.TotalSeconds, 1) : it.V.DownRate > 0 ? "" : "∞";
                peers.Text = (g0 ? it.Seeds : it.V.Seeds) + " / " + (g0 ? it.Leechs : it.V.Leechs);
                ratio.Text = g0 ? "" : compact ? it.V.Ratio.ToString("0.00") : "ratio " + it.V.Ratio.ToString("0.00");
                if (pic != null) DrawPicture(r, g0 ? it.Members.FirstOrDefault() : it.V);
                Paint(IsMouseOver);
            }
            // a show's episode under its show row: no need to repeat the show's name
            static string ChildLine(ReleaseInfo r)
            {
                var code = r.Code; return string.IsNullOrEmpty(r.EpisodeTitle) ? code : code + " · " + r.EpisodeTitle;
            }
            void DrawPicture(ReleaseInfo r, TorrentView first)
            {
                bool large = dens == "large";
                bool child = it.Child;
                double ph = large ? 90 : 54, pw = ph * 2 / 3;
                var p = o.c.PicsNow; var key = Pictures.KeyOf(r);
                ImageSource img = null; bool wide = false;
                if (p != null && p.On && key != null && !child)
                {
                    var e = p.Cache.Find(key);
                    if (e != null && !e.Miss)
                    {
                        if (large && e.HasWide) { img = PicImages.For(p, key, true, 90); wide = img != null; }
                        if (img == null && e.HasPoster) img = PicImages.For(p, key, false, (int)ph);
                        if (img == null && !large && e.HasWide) { img = PicImages.For(p, key, true, (int)ph); wide = img != null; }
                    }
                    else if (!o.c.SnapMode && first != null) { var id = first.Id; var done = first.Complete; p.Ask(r, () => o.c.FoldersOf(id), done); }
                }
                if (child)
                {
                    // under a show row: a small dot instead of another copy of the show's poster
                    pic.Width = large ? 160 : pw; pic.Height = 1; pic.Background = Brushes.Transparent; pic.Child = null; return;
                }
                if (img != null)
                {
                    pic.Width = wide && large ? 160 : wide ? ph * 16 / 9 : pw; pic.Height = ph; pic.Background = Ui.R("TileBg");
                    if (!large && wide) pic.Width = pw;   // comfortable: always the poster's slot (a wide one is cropped to it)
                    pic.Child = new Image { Source = img, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    return;
                }
                // no picture (yet): 1.17.1 - a soft gradient tinted by the title, the film / tv mark and the initials (List1171.cs)
                pic.Width = large ? 160 : pw; pic.Height = ph; pic.Background = TileBrush(r.Kind == "other" ? r.Raw : r.Title);
                pic.Child = TileContent(r, large);
            }
        }
    }
}
