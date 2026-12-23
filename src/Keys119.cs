// Hallow Torrents 1.19 - the window side of 1.19:
//   * Keyboard: the Transfers list works without a mouse (arrows / Home / End / Page keys pick a torrent, Space pauses or resumes it,
//     Enter opens a show, Ctrl+arrows move it in the queue, Ctrl+Enter starts it now), Ctrl+O / Ctrl+U / Ctrl+V add, Ctrl+F searches,
//     Esc clears the filters, Ctrl+L slow mode, Ctrl+1..4 the tabs, Ctrl+, Settings, F1 every shortcut. Never while typing in a box
//     (except Esc in the search box, Ctrl+F and the Ctrl shortcuts that boxes don't use). The 1.16.1 Delete keys and 1.17's F11 /
//     Ctrl+E stay where they were. KeyAction is the pure rule (tested); the sheet lists the same table.
//   * Empty states: "No torrents yet" with the Add buttons, or "Nothing in Shows matches ..." with Clear filters.
//   * Slow mode in the status bar, Start now / Back to the queue, the place in line, Move to the top / bottom.
//   * Large lists: the list follows the new order without searching the whole list for each row (SyncList).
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
    public class Shortcut
    {
        public string Group, Keys, What, Action; public Key Key; public ModifierKeys Mods;
        public Shortcut(string group, string keys, string what, string action, Key key, ModifierKeys mods) { Group = group; Keys = keys; What = what; Action = action; Key = key; Mods = mods; }
    }

    public partial class MainWindow
    {
        // ---------------- the rule: which action a key is (null = not ours, let it through)
        public static string KeyAction(Key key, ModifierKeys mods, string page, bool typing, bool inSearch)
        {
            var m = mods & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows);
            bool ctrl = m == ModifierKeys.Control, none = m == ModifierKeys.None, list = page == "transfers";
            // anywhere, also while typing (boxes don't use these)
            if (ctrl)
            {
                switch (key)
                {
                    case Key.O: return "add-file";
                    case Key.U: return "add-magnet";
                    case Key.L: return "slow";
                    case Key.F: return "search";
                    case Key.D1: case Key.NumPad1: return "tab:transfers";
                    case Key.D2: case Key.NumPad2: return "tab:search";
                    case Key.D3: case Key.NumPad3: return "tab:rss";
                    case Key.D4: case Key.NumPad4: return "tab:stats";
                    case Key.OemComma: return "tab:settings";
                }
            }
            if (none && key == Key.F1) return "shortcuts";
            if (list && none && key == Key.Escape && (inSearch || !typing)) return "clear";
            if (typing) return null;
            if (m == ModifierKeys.Shift && key == Key.OemQuestion) return "shortcuts";   // ?
            if (!list) return null;
            if (none)
            {
                switch (key)
                {
                    case Key.Up: return "prev";
                    case Key.Down: return "next";
                    case Key.Home: return "first";
                    case Key.End: return "last";
                    case Key.PageUp: return "pageup";
                    case Key.PageDown: return "pagedown";
                    case Key.Space: return "toggle";
                    case Key.Enter: return "open";
                }
            }
            if (ctrl)
            {
                switch (key)
                {
                    case Key.V: return "paste";
                    case Key.Up: return "move-up";
                    case Key.Down: return "move-down";
                    case Key.Home: return "move-top";
                    case Key.End: return "move-bottom";
                    case Key.Enter: return "force";
                }
            }
            return null;
        }
        // where the selection goes: -1 = nothing to pick. From nothing selected, Down / Home / Page Down start at the top and Up / End /
        // Page Up at the bottom. Stops at the ends (no wrapping).
        public static int NavIndex(int count, int current, string action, int pageRows)
        {
            if (count <= 0) return -1;
            int step = Math.Max(1, pageRows);
            if (current < 0 || current >= count) return action == "prev" || action == "last" || action == "pageup" ? count - 1 : 0;
            switch (action)
            {
                case "prev": return Math.Max(0, current - 1);
                case "next": return Math.Min(count - 1, current + 1);
                case "first": return 0;
                case "last": return count - 1;
                case "pageup": return Math.Max(0, current - step);
                case "pagedown": return Math.Min(count - 1, current + step);
            }
            return current;
        }
        // the sheet (F1) - the same table KeyAction answers, plus the older keys
        public static readonly Shortcut[] Shortcuts = {
            new Shortcut("The list", "↑  ↓", "Pick the torrent above / below", "next", Key.Down, ModifierKeys.None),
            new Shortcut("The list", "Home  End", "The first / last torrent", "first", Key.Home, ModifierKeys.None),
            new Shortcut("The list", "Page Up  Page Down", "A page up / down", "pagedown", Key.PageDown, ModifierKeys.None),
            new Shortcut("The list", "Space", "Pause or resume it", "toggle", Key.Space, ModifierKeys.None),
            new Shortcut("The list", "Enter", "Open or close a show", "open", Key.Enter, ModifierKeys.None),
            new Shortcut("The list", "Ctrl+Enter", "Start it now (skip the queue) - again to put it back", "force", Key.Enter, ModifierKeys.Control),
            new Shortcut("The list", "Ctrl+↑  Ctrl+↓", "Move it up / down the queue", "move-up", Key.Up, ModifierKeys.Control),
            new Shortcut("The list", "Ctrl+Home  Ctrl+End", "Move it to the top / bottom of the queue", "move-top", Key.Home, ModifierKeys.Control),
            new Shortcut("The list", "Delete", "Remove it (asks first)", null, Key.Delete, ModifierKeys.None),
            new Shortcut("The list", "Shift+Delete", "Remove it and its files (to the Recycle Bin, asks first)", null, Key.Delete, ModifierKeys.Shift),
            new Shortcut("Add", "Ctrl+O", "Add a .torrent file", "add-file", Key.O, ModifierKeys.Control),
            new Shortcut("Add", "Ctrl+U", "Add a magnet link", "add-magnet", Key.U, ModifierKeys.Control),
            new Shortcut("Add", "Ctrl+V", "Add the magnet link you copied", "paste", Key.V, ModifierKeys.Control),
            new Shortcut("Find and view", "Ctrl+F", "Search the list", "search", Key.F, ModifierKeys.Control),
            new Shortcut("Find and view", "Esc", "Clear the search and the filters", "clear", Key.Escape, ModifierKeys.None),
            new Shortcut("Find and view", "F11  Ctrl+E", "Expand the list (hide the details) / bring them back", null, Key.F11, ModifierKeys.None),
            new Shortcut("Find and view", "Ctrl+1 ... Ctrl+4", "Transfers, Search, RSS, Statistics", "tab:transfers", Key.D1, ModifierKeys.Control),
            new Shortcut("Find and view", "Ctrl+,", "Settings", "tab:settings", Key.OemComma, ModifierKeys.Control),
            new Shortcut("Speed", "Ctrl+L", "Slow mode on / off (its limits are in Settings > Downloads)", "slow", Key.L, ModifierKeys.Control),
            new Shortcut("Help", "F1  ?", "This list", "shortcuts", Key.F1, ModifierKeys.None) };

        // ---------------- doing it
        TextBox listSearch;
        void OnKeys119(object sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            var fe = Keyboard.FocusedElement;
            bool typing = fe is TextBoxBase || fe is PasswordBox || fe is ComboBox;
            var a = KeyAction(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, page, typing, fe != null && fe == listSearch);
            if (a != null && DoKey(a)) e.Handled = true;
        }
        public bool DoKey(string a)
        {
            if (a.StartsWith("tab:")) { Show(a.Substring(4)); return true; }
            switch (a)
            {
                case "add-file": AskFile(); return true;
                case "add-magnet": AskMagnet(); return true;
                case "paste": PasteMagnet(); return true;
                case "slow": ToggleSlow(); return true;
                case "shortcuts": ShowShortcuts(); return true;
                case "search":
                    if (page == "search" && searchField != null) { searchField.Focus(); searchField.SelectAll(); return true; }   // the Search page: its own box
                    if (page != "transfers") Show("transfers");
                    if (listSearch != null) { listSearch.Focus(); listSearch.SelectAll(); }
                    return true;
                case "clear": return ClearFilters();
            }
            // the rest needs the list
            if (page != "transfers" || listPanel == null) return false;
            var at = IndexOfSelected();
            switch (a)
            {
                case "prev": case "next": case "first": case "last": case "pageup": case "pagedown":
                    {
                        var rows = (int)Math.Max(1, (listPanel.ActualHeight > 0 ? listPanel.ActualHeight : 500) / RowHeight(Density)) - 1;
                        var i = NavIndex(items.Count, at, a, rows); if (i < 0) return true;
                        Select(items[i].Id); listPanel.ScrollIntoView(items[i]); return true;
                    }
            }
            if (at < 0) return a != "open";   // nothing picked: swallow Space / Ctrl+arrows (they'd scroll or click something else)
            var it = items[at];
            if (a == "open") { if (it.IsGroup) { ToggleShow(it.GroupKey); return true; } return false; }
            if (it.IsGroup || it.V == null) return true;
            var v = it.V;
            switch (a)
            {
                case "toggle": if (!c.SnapMode) { if (v.Paused) c.Core.Resume(v.Id); else c.Core.Pause(v.Id); } Say((v.Paused ? "Resumed " : "Paused ") + v.Name + "."); Refresh(); BuildDetails(); return true;
                case "force": SetForced(v, !v.Forced); return true;
                case "move-up": MoveIt(v, -1); return true;
                case "move-down": MoveIt(v, 1); return true;
                case "move-top": MoveIt(v, int.MinValue); return true;
                case "move-bottom": MoveIt(v, int.MaxValue); return true;
            }
            return false;
        }
        int IndexOfSelected()
        {
            if (selected == null) return -1;
            for (int i = 0; i < items.Count; i++) if (items[i].Id == selected) return i;
            return -1;
        }
        void MoveIt(TorrentView v, int delta)
        {
            if (!c.SnapMode) c.Core.Move(v.Id, delta);
            Refresh(); BuildDetails();
            LItem li; if (listPanel != null && itemById.TryGetValue(v.Id, out li)) listPanel.ScrollIntoView(li);
        }
        void SetForced(TorrentView v, bool on)
        {
            if (on && v.Complete) { Say("It has finished downloading - Resume lets it seed."); return; }
            if (!c.SnapMode) c.Core.ForceStart(v.Id, on);
            Say(on ? "Started " + v.Name + " now - it doesn't wait for its turn." + (c.Locked ? " (It still waits for your VPN.)" : "") : v.Name + " waits for its turn in the queue again.");
            Refresh(); BuildDetails();
        }
        void PasteMagnet()
        {
            string t = null;
            if (!c.SnapMode) try { if (Clipboard.ContainsText()) t = (Clipboard.GetText() ?? "").Trim(); } catch { }
            if (t != null && t.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase)) AskAdd(t);
            else Say("There's no magnet link on the clipboard. Copy one first, or use Ctrl+U to type it.");
        }
        bool ClearFilters()
        {
            bool any = kindFilter != "All" || filter != "All" || !string.IsNullOrEmpty(search);
            if (!any) return false;
            kindFilter = "All"; filter = "All"; search = "";
            Show("transfers"); Focus();
            return true;
        }
        public void ToggleSlow()
        {
            c.S.SlowMode = !c.S.SlowMode; c.S.Save(); c.WriteStatus();
            Say(c.S.SlowMode ? "Slow mode on - ↓ " + SlowModes.Kb(c.S.SlowDownKBps) + "  ↑ " + SlowModes.Kb(c.S.SlowUpKBps) + ". Ctrl+L turns it off." : "Slow mode off - back to your normal limits.");
            Refresh();
        }

        // ---------------- the status bar's slow-mode switch
        Button slowBtn;
        Button SlowButton()
        {
            slowBtn = new Button { Style = Ui.S("Ghost"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 11.5 };
            slowBtn.Click += (s, e) => ToggleSlow();
            UpdateSlow();
            return slowBtn;
        }
        void UpdateSlow()
        {
            if (slowBtn == null) return;
            bool on = c.S.SlowMode;
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(4), Background = on ? Ui.R("AccentBrush") : Ui.R("Faint"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            sp.Children.Add(new TextBlock { Text = on ? "Slow mode · ↓ " + SlowModes.Kb(c.S.SlowDownKBps) + "  ↑ " + SlowModes.Kb(c.S.SlowUpKBps) : "Slow mode", FontSize = 11.5, Foreground = on ? Ui.R("Text") : Ui.R("Muted"), VerticalAlignment = VerticalAlignment.Center });
            slowBtn.Content = sp;
            slowBtn.ToolTip = (on ? "Slow mode is on - click (or Ctrl+L) to go back to your normal limits." : "Slow mode: limit everything to ↓ " + SlowModes.Kb(c.S.SlowDownKBps) + "  ↑ " + SlowModes.Kb(c.S.SlowUpKBps) + " with one click (Ctrl+L).") + " The limits are in Settings > Downloads.";
        }

        // ---------------- empty states
        Border emptyBox; string emptyKey;
        Border EmptyBoxMake() { emptyBox = new Border { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24), Visibility = Visibility.Collapsed }; emptyKey = null; return emptyBox; }
        void UpdateEmpty(int total, bool show)
        {
            if (emptyBox == null) return;
            emptyBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            var w = EmptyList.For(total, kindFilter, filter, search);
            var key = w.Title + "|" + w.Line; if (key == emptyKey) return; emptyKey = key;
            var sp = new StackPanel { MaxWidth = 460 };
            var ic = Icons.Make(w.Add ? "magnet" : "filter", 26, Ui.R("Faint")); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.Margin = new Thickness(0, 0, 0, 12); sp.Children.Add(ic);
            var t = Ui.T(w.Title, 16, true); t.HorizontalAlignment = HorizontalAlignment.Center; t.TextAlignment = TextAlignment.Center; t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t);
            var l = Ui.Muted(w.Line, 12.5); l.TextAlignment = TextAlignment.Center; l.TextWrapping = TextWrapping.Wrap; l.Margin = new Thickness(0, 6, 0, 14); sp.Children.Add(l);
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (w.Add)
            {
                var a = Ui.Ghost("Add torrent file", AskFile, "Ctrl+O"); var b = Ui.Ghost("Add magnet link", AskMagnet, "Ctrl+U"); b.Margin = new Thickness(6, 0, 0, 0);
                row.Children.Add(a); row.Children.Add(b); sp.Children.Add(row);
                var h = Ui.Muted("Ctrl+O · Ctrl+U · Ctrl+V adds a copied magnet link · F1 shows every shortcut", 11); h.HorizontalAlignment = HorizontalAlignment.Center; h.TextAlignment = TextAlignment.Center; h.TextWrapping = TextWrapping.Wrap; h.Margin = new Thickness(0, 12, 0, 0); h.Foreground = Ui.R("Faint"); sp.Children.Add(h);
            }
            else { row.Children.Add(Ui.Btn("Clear filters", () => ClearFilters(), false, "Esc")); sp.Children.Add(row); }
            emptyBox.Child = sp;
        }

        // ---------------- F1: every shortcut
        public Window ShortcutsWindow()
        {
            var w = Dialogs.Make("Keyboard shortcuts", 560); var sp = Dialogs.Body(w);
            sp.Children.Add(Ui.T("Keyboard shortcuts", 17, true, null, 4));
            sp.Children.Add(Ui.Muted("The list keys work on Transfers, not while you type in a box.", 12, 6));
            foreach (var g in Shortcuts.GroupBy(x => x.Group))
            {
                var head = Ui.T(g.Key.ToUpperInvariant(), 11, true, Ui.R("Muted")); head.Margin = new Thickness(0, 12, 0, 4); sp.Children.Add(head);
                foreach (var s in g)
                {
                    var d = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                    var k = new Border { Background = Ui.R("PanelHi"), CornerRadius = new CornerRadius(5), Padding = new Thickness(8, 2, 8, 3), Width = 168, HorizontalAlignment = HorizontalAlignment.Left,
                        Child = new TextBlock { Text = s.Keys, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.R("Text") } };
                    var holder = new Border { Width = 184, Child = k }; DockPanel.SetDock(holder, Dock.Left); d.Children.Add(holder);
                    var t = Ui.T(s.What, 12.5, false, Ui.R("TextSoft")); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; d.Children.Add(t);
                    sp.Children.Add(d);
                }
            }
            var row = Dialogs.Buttons(sp);
            var close = Ui.Btn("Close", () => w.Close(), true); close.IsCancel = true; close.IsDefault = true; row.Children.Add(close);
            return w;
        }
        void ShowShortcuts() { var w = ShortcutsWindow(); Dialogs.Own(w, this); w.ShowDialog(); }

        // ---------------- large lists: the shown list follows the new one. Rows that stay keep their object (and their drawn row), moved,
        // not rebuilt; a row already in its place costs nothing (1.17 searched the whole list for every row - slow past a few thousand).
        public static void SyncList(ObservableCollection<LItem> items, Dictionary<string, LItem> byId, List<LItem> want)
        {
            var keep = new HashSet<string>(want.Select(x => x.Id + (x.IsGroup ? "|g" : "")));
            for (int i = items.Count - 1; i >= 0; i--) if (!keep.Contains(items[i].Id + (items[i].IsGroup ? "|g" : ""))) { byId.Remove(items[i].Id); items.RemoveAt(i); }
            for (int i = 0; i < want.Count; i++)
            {
                var w = want[i]; LItem have;
                if (byId.TryGetValue(w.Id, out have) && have.IsGroup == w.IsGroup)
                {
                    have.V = w.V; have.R = w.R; have.Child = w.Child; have.Open = w.Open; have.GroupKey = w.GroupKey; have.Members = w.Members;
                    if (i >= items.Count || !ReferenceEquals(items[i], have))
                    {
                        int j = -1; for (int k = i + 1; k < items.Count; k++) if (ReferenceEquals(items[k], have)) { j = k; break; }
                        if (j > i) items.Move(j, i);
                    }
                    have.Touch();
                }
                else { byId[w.Id] = w; items.Insert(Math.Min(i, items.Count), w); }
            }
            while (items.Count > want.Count) { byId.Remove(items[items.Count - 1].Id); items.RemoveAt(items.Count - 1); }
        }
    }
}
