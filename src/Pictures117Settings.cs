// Hallow Torrents 1.17 - Settings > Pictures: posters and banners on or off, and where they come from. Your media server is asked
// first (with the key you saved on the Media server page); online look-ups (TVMaze, Wikipedia) are off until you turn them on and
// read what they send; the finished files' own poster.jpg / folder.jpg is used last. One switch turns everything off.
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowTorrents
{
    public partial class MainWindow
    {
        public const string OnlineNote = "To find a poster, Hallow Torrents sends the cleaned-up title and year of a film or show (for example \"The Gilded Age\" or \"Wildwood 2026\") to TVMaze and Wikipedia - never the torrent's name, your files, your media server or anything about you. It goes over your VPN only (no VPN, no look-up), at most one every couple of seconds, and the pictures are kept on this PC so each title is asked once.";
        void PicturesSection(StackPanel page)
        {
            var S = c.S;
            var p = Section(page, "Pictures", "Posters and banners in the Transfers list (and on your phone in Hallow Remote). Nothing is looked up for torrents that aren't films or shows.");
            var inner = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
            p.Children.Add(Ui.Switch("Show pictures", S.PicturesOn, on => { S.PicturesOn = on; Saved(); PicImages.Clear(); inner.IsEnabled = on; }));
            inner.IsEnabled = S.PicturesOn;
            var srv = Nas.ServerName(S.MediaServer);
            inner.Children.Add(Ui.Switch(S.MediaServer == "none" ? "From your media server (none set up on the Media server page)" : "From your media server (" + srv + ") - asked first, on your network only", S.PicturesServer, on => { S.PicturesServer = on; Saved(); }));
            CheckBox online = null;
            online = Ui.Switch("Look up online too (TVMaze for shows, Wikipedia for films) - off until you turn it on", S.PicturesOnline && S.PicturesOnlineOk, on =>
            {
                if (on && !S.PicturesOnlineOk)
                {
                    if (c.SnapMode || !Dialogs.Confirm(this, "Look pictures up online?", OnlineNote, "Turn on", false)) { online.IsChecked = false; return; }
                    S.PicturesOnlineOk = true;
                }
                S.PicturesOnline = on; Saved();
            });
            inner.Children.Add(online);
            inner.Children.Add(Ui.Switch("Use the poster.jpg / folder.jpg / cover.jpg in a finished download's folder", S.PicturesLocal, on => { S.PicturesLocal = on; Saved(); }));
            var pics = c.PicsNow;
            var used = Ui.Muted("", 12, 0); used.VerticalAlignment = VerticalAlignment.Center; used.Margin = new Thickness(12, 0, 0, 0);
            Action show = () => { var n = pics == null ? 0 : pics.Cache.All().Count(e => !e.Miss); used.Text = n + (n == 1 ? " picture" : " pictures") + " kept, " + Fmt.Bytes(pics == null ? 0 : pics.Cache.TotalBytes) + " of 50 MB (the least recently shown go first)."; };
            var clear = Ui.Btn("Clear pictures", () => { if (pics == null || c.SnapMode) return; pics.Cache.Clear(); PicImages.Clear(); show(); Say("Pictures cleared - they're looked up again as rows are shown."); });
            var row = Ui.Row(clear, used); row.Margin = new Thickness(0, 8, 0, 0); inner.Children.Add(row);
            show();
            p.Children.Add(inner);
            p.Children.Add(Ui.Muted("Right-click a torrent > Change picture... to pick your own or look it up again. The list's look (Compact, Comfortable, Large) is under View on the Transfers page.", 12, 0));
        }
    }
}
