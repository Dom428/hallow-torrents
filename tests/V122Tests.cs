// Hallow Torrents 1.22 - the Graphite look: every page is an icon in the bar on the left, and the whole bar fits the smallest window.
using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        static void V122Unit()
        {
            Exception err = null;
            var t = new Thread(() => { try { Rail122(); } catch (Exception e) { err = e; } finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); } });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
            Ok(err == null, "1.22 bar: no error (" + (err == null ? "" : err.ToString()) + ")");
        }
        static void Rail122()
        {
            var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var light in new[] { false, true })
            {
                string x; using (var s = typeof(Program).Assembly.GetManifestResourceStream("HallowTorrents.Theme.xaml")) using (var r = new System.IO.StreamReader(s)) x = r.ReadToEnd();
                if (light) x = Mode.LightTheme(x, Accent.Default);
                app.Resources.MergedDictionaries.Clear();
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(x.Replace("assembly=HallowTorrents", "assembly=" + typeof(Run).Assembly.GetName().Name)));
                var c = new Controller(true, true); c.S = new TorSettings(); c.S.Fix(); c.SnapViews = new System.Collections.Generic.List<TorrentView>();
                var w = new MainWindow(c); var root = (FrameworkElement)w.Content; w.Content = null;
                root.Measure(new Size(1044, 520)); root.Arrange(new Rect(0, 0, 1044, 520)); root.UpdateLayout();   // MinWidth x MinHeight, less the title bar
                var rail = ((DockPanel)root).Children.OfType<Rail>().Single();
                var all = rail.Pages.Children.OfType<RailButton>().Concat(rail.End.Children.OfType<RailButton>()).ToList(); var how = light ? " (light)" : " (dark)";
                Ok(MainWindow.Pages.All(p => all.Count(b => (string)b.Content == p[1]) == 1), "1.22 bar: every page has one button" + how);
                Ok(all.All(b => b.Icon != null && b.ToolTip != null && AutomationProperties.GetName(b) == (string)b.Content), "1.22 bar: every button has an icon, a tooltip and a name for screen readers" + how);
                var ys = all.Select(b => b.TransformToAncestor(root).Transform(new Point(0, 0)).Y).ToList();
                Ok(all.Select((b, i) => new { b, y = ys[i], i }).All(a => a.b.ActualHeight >= 34 && a.y >= 0 && a.y + a.b.ActualHeight <= (a.i + 1 < ys.Count ? ys[a.i + 1] : 520)), "1.22 bar: all of them fit the smallest window without overlapping" + how);
                w.Show("proof"); Ok(all.Single(b => b.IsChecked == true).Content as string == "Speed & leaks", "1.22 bar: only the open page is marked" + how);
                w.Show("settings"); Ok(all.Single(b => b.IsChecked == true).Content as string == "Settings", "1.22 bar: Settings is marked while it's open" + how);
            }
        }
    }
}
