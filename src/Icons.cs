// Hallow Torrents - Font Awesome icons (path data in Icons.g.cs). Buttons get their icon from their label,
// so a label that changes ("Mute" -> "Muted") changes its icon too.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowTorrents
{
    public static partial class Icons
    {
        static readonly Dictionary<string, Geometry> cache = new Dictionary<string, Geometry>();

        // exact label -> icon
        static readonly Dictionary<string, string> Labels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "Add torrent file", "file-arrow-down" }, { "Add magnet link", "magnet" }, { "Pause all", "pause" }, { "Resume all", "play" }, { "Remove all", "trash-can" }, { "Pause", "pause" }, { "Resume", "play" },
            { "Remove", "trash-can" }, { "Open folder", "folder-open" }, { "Move up", "arrow-up" }, { "Move down", "arrow-down" }, { "Force recheck", "arrows-rotate" }, { "Scan again", "shield-halved" },
            { "Send to library", "share-from-square" }, { "Connect Hallow VPN", "lock" }, { "VPN settings", "gear" }, { "Browse...", "folder-open" }, { "Set", "check" }, { "Save", "check" }, { "OK", "check" },
            { "Cancel", "xmark" }, { "Add", "plus" }, { "Yes, use Hallow Torrents", "check" }, { "Not now", "xmark" }, { "Got it", "check" }, { "Check for updates", "arrows-rotate" }, { "Open data folder", "folder-open" },
            { "Check my torrent IP", "magnifying-glass" }, { "Add rule", "plus" }, { "Delete", "trash-can" }, { "Show details", "eye" }, { "Update", "download" }, { "Refresh", "arrows-rotate" }, { "Clear", "xmark" },
            { "Remove and delete files", "trash-can" }, { "Add and start", "play" }, { "Add paused", "pause" },
            { "Create torrent", "file-circle-plus" }, { "Create", "file-circle-plus" }, { "Add feed", "rss" }, { "Add tracker", "plus" }, { "Move storage...", "truck-moving" }, { "Rename", "pen" },
            { "Rename folder...", "folder-tree" }, { "Edit", "pen" }, { "Folder...", "folder-open" }, { "File...", "file-arrow-down" }, { "Update now", "arrows-rotate" },
            { "Switch to a P2P server", "arrows-rotate" }, { "Try again now", "arrows-rotate" }, { "Hide tip", "xmark" },   // 1.9
            { "More", "ellipsis" }, { "Settings", "gear" }   // 1.14: the top bar's icon buttons
        };
        static readonly string[][] Prefixes = { new[] { "Update to", "download" } };
        public static string ForLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            string n; if (Labels.TryGetValue(label.Trim(), out n)) return n;
            foreach (var p in Prefixes) if (label.StartsWith(p[0], StringComparison.OrdinalIgnoreCase)) return p[1];
            return null;
        }

        public static Geometry Get(string name)
        {
            if (name == null) return null;
            Geometry g;
            if (!cache.TryGetValue(name, out g))
            {
                string d; if (!Data.TryGetValue(name, out d)) return null;
                g = Geometry.Parse(d); g.Freeze(); cache[name] = g;
            }
            return g;
        }

        // A standalone icon (strip headers, the header bar).
        public static FrameworkElement Make(string name, double size, Brush fill)
        {
            return new Path { Data = Get(name), Fill = fill, Stretch = Stretch.Uniform, Width = size, Height = size, SnapsToDevicePixels = true };
        }
        // Icon + text for places that aren't styled buttons.
        public static FrameworkElement WithText(string name, string text, double size, Brush fill)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            var ic = Make(name, size, fill); ic.Margin = new Thickness(0, 0, 7, 0); ic.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(ic); sp.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }
    }

    // Used by the button styles in Theme.xaml.
    public class IconConv : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.Get(Icons.ForLabel(v as string)); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    public class IconVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return Icons.ForLabel(v as string) != null ? Visibility.Visible : Visibility.Collapsed; }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // 1.22: a button's corners - 12 px, and 7 on the small ones in rows (12 would make them pills)
    public class Corner : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c) { return new CornerRadius(v is double && (double)v < 25 ? 7 : 12); }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // Space between icon and text (none when the text is hidden).
    public class IconGap : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string;
            return s != null && s.Length > 1 ? new Thickness(0, 0, 7, 0) : new Thickness(0);
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
    // Hides the text of one-character labels that have an icon ("+", "x").
    public class LabelVis : IValueConverter
    {
        public object Convert(object v, Type t, object p, CultureInfo c)
        {
            var s = v as string;
            return s != null && s.Length == 1 && Icons.ForLabel(s) != null ? Visibility.Collapsed : Visibility.Visible;
        }
        public object ConvertBack(object v, Type t, object p, CultureInfo c) { throw new NotSupportedException(); }
    }
}
