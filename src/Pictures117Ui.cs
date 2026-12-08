// Hallow Torrents 1.17 - the window side of posters and banners: WPF resizes pictures into small JPEGs (IPictureShrink), the app wires
// the real sources (your media server; TVMaze / Wikipedia only when you turned them on, over the VPN), and the list's thumbnails are
// decoded at the size they're shown and kept in memory. --snap draws made-up posters (gradients with a title) - nothing is fetched.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowTorrents
{
    // WPF's decoders (JPEG, PNG, BMP, GIF, TIFF, WebP when Windows has it) -> a JPEG of at most maxW x maxH (never enlarged)
    public class WpfShrink : IPictureShrink
    {
        public byte[] Jpeg(byte[] image, int maxW, int maxH, int maxBytes)
        {
            if (image == null || image.Length == 0) return null;
            BitmapSource src;
            try
            {
                using (var ms = new MemoryStream(image))
                {
                    var d = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                    src = d.Frames[0];
                }
            }
            catch { return null; }
            if (src.PixelWidth < 8 || src.PixelHeight < 8) return null;
            double sc = Math.Min(1.0, Math.Min(maxW / (double)src.PixelWidth, maxH / (double)src.PixelHeight));
            BitmapSource s = sc < 1 ? (BitmapSource)new TransformedBitmap(src, new ScaleTransform(sc, sc)) : src;
            if (s.Format != PixelFormats.Bgr24 && s.Format != PixelFormats.Bgr32) s = new FormatConvertedBitmap(s, PixelFormats.Bgr24, null, 0);
            for (int q = 88; q >= 30; q -= 12)
            {
                var enc = new JpegBitmapEncoder { QualityLevel = q }; enc.Frames.Add(BitmapFrame.Create(s));
                using (var o = new MemoryStream()) { enc.Save(o); if (maxBytes <= 0 || o.Length <= maxBytes) return o.ToArray(); }
            }
            return null;
        }
    }

    public partial class Controller
    {
        public Pictures Pics;   // v1.17 (null in --snap: SnapPics instead)
        public Pictures PicsNow { get { return SnapMode ? SnapPics : Pics; } }
        public Pictures SnapPics;
        void SetupPictures()
        {
            Pics = new Pictures(Path.Combine(TorSettings.Dir, "posters"), () => S) { Shrink = new WpfShrink(), Log = Log };
            Pics.Server = new MediaServerArt(() => S, server => Nas == null ? null : server == "emby" ? Nas.EmbyKey : server == "plex" ? Nas.PlexToken : server == "jellyfin" ? Nas.JellyfinKey : null,
                new ServerArtFetch(h => Nas.Resolve(h)));
            Pics.Online = new OnlineArt(() => S, () => Core.EngineUp, new VpnArtFetch(() => Core.EngineUp ? Core.BoundIp : null, () => Core.BoundDns));
            Core.Pictures = Pics;
            Pics.Changed += key => ui.BeginInvoke(new Action(() => { PicImages.Forget(key); var h = PictureChanged; if (h != null) h(key); }));
        }
        public event Action<string> PictureChanged;
        // where a finished torrent's own pictures could be (its folder, or a single file's folder)
        public IEnumerable<string> FoldersOf(string id)
        {
            if (SnapMode || Core == null) return new string[0];
            var root = Core.RootOf(id); if (root == null) return new string[0];
            var l = new List<string>();
            try { if (Directory.Exists(root)) l.Add(root); else { var d = Path.GetDirectoryName(root); if (d != null) l.Add(d); } } catch { }
            return l;
        }
    }

    // the list's thumbnails: decoded once at the size they're shown, frozen, and kept for the pictures on screen
    public static class PicImages
    {
        static readonly Dictionary<string, ImageSource> mem = new Dictionary<string, ImageSource>();
        public static ImageSource For(Pictures p, string key, bool wide, int decodeHeight)
        {
            if (p == null || key == null || !p.On) return null;
            var id = key + (wide ? "|w" : "|p") + decodeHeight; ImageSource s;
            if (mem.TryGetValue(id, out s)) return s;
            var path = p.Cache.PathOf(key, wide ? "w" : ""); s = null;
            if (path != null)
            {
                try
                {
                    var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    b.DecodePixelHeight = decodeHeight; b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); s = b;
                    p.Cache.Touch(key);
                }
                catch { s = null; }
            }
            if (mem.Count > 1500) mem.Clear();
            if (s != null) mem[id] = s;
            return s;
        }
        public static void Forget(string key) { foreach (var k in mem.Keys.Where(k => k.StartsWith(key + "|")).ToList()) mem.Remove(k); }
        public static void Clear() { mem.Clear(); }

        // --snap: a made-up poster (a soft gradient, a few shapes and the title) - never a real picture
        public static byte[] MadeUp(string title, int seed, bool wide)
        {
            int w = wide ? 640 : 300, h = wide ? 360 : 450;
            var rnd = new Random(seed);
            Func<Color> col = () => Color.FromRgb((byte)rnd.Next(30, 200), (byte)rnd.Next(30, 180), (byte)rnd.Next(60, 220));
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                var a = col(); var b = col();
                dc.DrawRectangle(new LinearGradientBrush(a, b, new Point(0, 0), new Point(1, 1)), null, new Rect(0, 0, w, h));
                for (int i = 0; i < 5; i++) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), null, new Point(rnd.Next(w), rnd.Next(h)), rnd.Next(40, 160), rnd.Next(40, 160));
                dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(170, 0, 0, 0), 90), null, new Rect(0, h * 0.55, w, h * 0.45));
                var ft = new FormattedText(title.ToUpperInvariant(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), wide ? 44 : 34, Brushes.White, 1.0);
                ft.MaxTextWidth = w - 40; ft.TextAlignment = TextAlignment.Left;
                dc.DrawText(ft, new Point(20, h - ft.Height - 22));
            }
            var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
    }
}
