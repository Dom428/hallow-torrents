// Hallow Torrents 1.18 - "Download finished" with the torrent's poster (Toasts118.cs). The poster is looked up first if the list
// hasn't found it yet (up to 12 s); with no poster it's still a proper notification with the clean name. Falls back to Notify().
using System;
using System.Collections.Generic;
using System.Threading;

namespace HallowTorrents
{
    public partial class Controller
    {
        bool toastIdChecked;
        void NotifyFinished(Entry x)
        {
            if (tray == null || TorSettings.TestDir != null || SnapMode) { Notify("Download finished", x.Name); return; }
            if (!toastIdChecked) { toastIdChecked = true; try { Log("toasts: shortcut " + Toasts.EnsureShortcutId(ExePath)); } catch { } }
            if (Toasts.State() != ToastState.On) { Notify("Download finished", x.Name); return; }
            var id = x.Id; var name = x.Name;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var r = ReleaseName.Of(name); var key = r == null ? null : r.GroupKey; var pics = Pics;
                    string poster = null, wide = null;
                    if (pics != null && pics.On && key != null)
                    {
                        poster = pics.Cache.PathOf(key, "");
                        if (poster == null)
                        {
                            ui.Invoke(new Action(() => pics.Ask(r, () => FoldersOf(id), true)));
                            for (int i = 0; i < 24 && poster == null; i++) { Thread.Sleep(500); poster = pics.Cache.PathOf(key, ""); }
                        }
                        wide = pics.Cache.PathOf(key, "w");
                    }
                    var tag = PosterCache.IdOf(key ?? name) + "-" + DateTime.UtcNow.Ticks;
                    string logo = null, hero = null;
                    try { logo = Toasts.SquarePoster(poster, tag); } catch (Exception e) { Log("toast poster: " + e.Message); }
                    try { hero = Toasts.CopyWide(wide, tag); } catch (Exception e) { Log("toast banner: " + e.Message); }
                    var xml = Toasts.Xml("Download finished", Nice(r, name), Detail(r), logo, hero);
                    ui.BeginInvoke(new Action(() =>
                    {
                        try { Notifications++; Log("notify: Download finished (toast" + (logo != null ? ", poster" : "") + (hero != null ? ", banner" : "") + ")"); WinToast.Show(Toasts.Aumid, xml, () => ui.BeginInvoke(new Action(() => ShowMain(null)))); }
                        catch (Exception e) { Log("toast: " + e.Message); Notify("Download finished", name); }
                    }));
                }
                catch (Exception e) { Log("toast: " + e.Message); ui.BeginInvoke(new Action(() => Notify("Download finished", name))); }
            });
        }
        static string Nice(ReleaseInfo r, string raw)
        {
            if (r == null || string.IsNullOrEmpty(r.Title)) return raw;
            if (r.Kind == "collection" && r.Titles != null && r.Titles.Count > 0) return string.Join(" · ", r.Titles.Count > 2 ? new List<string>(r.Titles).GetRange(0, 2).ToArray() : r.Titles.ToArray()) + (r.Titles.Count > 2 ? " +" + (r.Titles.Count - 2) + " more" : "");
            var s = r.Title;
            if (r.IsShow && r.Season >= 0) s += r.Episode >= 0 ? string.Format(" S{0:00}E{1:00}", r.Season, r.Episode) : " Season " + r.Season;
            else if (r.Year > 0) s += " (" + r.Year + ")";
            if (!string.IsNullOrEmpty(r.EpisodeTitle)) s += " · " + r.EpisodeTitle;
            return s;
        }
        static string Detail(ReleaseInfo r)
        {
            if (r == null) return null;
            var l = new List<string>(); foreach (var c in new[] { r.Quality, r.Codec, r.Audio, r.Hdr }) if (!string.IsNullOrEmpty(c)) l.Add(c);
            return l.Count == 0 ? null : string.Join(" · ", l.ToArray());
        }
    }
}
