// Hallow Torrents 1.17.1 - posters that actually turn up. 1.17 could end up asking nobody: pictures on, but no media server address
// saved and online look-ups off, so every row was cached as a miss for a day and the list showed only initials, with nothing saying
// why. Now:
//   - PicSources says whether anything can find a poster (and if not, why, in plain words) - the list shows a "Posters need a source."
//     strip and Settings > Pictures shows the reason;
//   - each miss keeps its reason (PicWhy): when a source changes (online turned on, a media server saved, the VPN came up) the misses
//     that only happened because nothing could be asked are dropped and the rows on screen are looked up first; real "not found"
//     misses keep their 24 hours;
//   - Wikipedia gets a third try, the bare title, and a page is used only when its description says film / movie or has the year;
//   - a collection ("Yogi's First Christmas (1980) · A Scooby-Doo Christmas (2002) · ...") uses its first title's picture;
//   - while there's no picture, the tile is a soft gradient tinted by the title (TileTint) - the same title, the same colour.
// No window code here (the headless copy has it too).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowTorrents
{
    // why a miss is a miss
    public static class PicWhy
    {
        public const string NotFound = "notfound";   // every usable source was asked and had nothing: looked at again after a day
        public const string NoSource = "nosource";   // nothing could be asked (no media server address / key, online look-ups off)
        public const string Couldnt = "couldnt";     // a source couldn't be asked right now (no VPN, an error): after an hour
        public static string Of(bool asked, bool waiting) { return waiting ? Couldnt : asked ? NotFound : NoSource; }
    }

    // can anything find a poster? (keySaved = a key / token is saved for the picked media server)
    public static class PicSources
    {
        public static bool ServerUsable(TorSettings s, bool keySaved)
        {
            return s != null && s.PicturesServer && s.MediaServer != "none" && !string.IsNullOrWhiteSpace(Nas.UrlOf(s)) && keySaved;
        }
        // online counts once it's on and agreed to, even while the VPN is off (it's asked as soon as the VPN is back)
        public static bool OnlineUsable(TorSettings s) { return s != null && s.PicturesOnline && s.PicturesOnlineOk; }
        public static bool Any(TorSettings s, bool keySaved) { return ServerUsable(s, keySaved) || OnlineUsable(s); }

        // null = pictures are off, or a source can be asked; otherwise why nothing can find a poster, in plain words
        public static string Reason(TorSettings s, bool keySaved)
        {
            if (s == null || !s.PicturesOn || Any(s, keySaved)) return null;
            string server;
            if (!s.PicturesServer) server = "Your media server is turned off for pictures";
            else if (s.MediaServer == "none") server = "No media server is picked";
            else if (string.IsNullOrWhiteSpace(Nas.UrlOf(s))) server = "No " + Nas.ServerName(s.MediaServer) + " address is saved";
            else server = "No " + Nas.ServerName(s.MediaServer) + (s.MediaServer == "plex" ? " token" : " API key") + " is saved";
            var online = s.PicturesOnline ? "online look-ups are waiting for your OK" : "online look-ups are off";
            return server + " and " + online + ", so nothing can find a poster - the list shows initials instead."
                + (s.PicturesLocal ? " (A finished download's own poster.jpg / folder.jpg is still used.)" : "");
        }

        // the strip above the list: "show", or why it's hidden - "off" (pictures off), "compact" (that density has no pictures), "ok" (a
        // source can be asked), "dismissed" (Not now)
        public static string Strip(TorSettings s, bool keySaved, string density)
        {
            if (s == null || !s.PicturesOn) return "off";
            if (density == "compact") return "compact";
            if (Any(s, keySaved)) return "ok";
            if (s.PicturesHintDismissed) return "dismissed";
            return "show";
        }
    }

    public partial class OnlineArt
    {
        // the Wikipedia pages tried for a film, in order: "<Title> (<year> film)", "<Title> (film)", "<Title>"
        public static List<string> FilmPages(ReleaseInfo r)
        {
            var l = new List<string>(); if (r == null || string.IsNullOrWhiteSpace(r.Title)) return l;
            var t = r.Title.Trim();
            if (r.Year > 0) l.Add(t + " (" + r.Year + " film)");
            l.Add(t + " (film)");
            l.Add(t);
            return l;
        }
        static readonly Regex filmWord = new Regex(@"\b(film|films|movie|movies)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // a page summary that's about a film: a "standard" page (not a disambiguation) whose description says film / movie, or has the
        // film's year (when there's no description, the first sentence of the extract stands in for it)
        public static bool FilmPageOk(Dictionary<string, object> j, int year)
        {
            if (j == null || (ArtMatch.Get(j, "type") as string) != "standard") return false;
            var desc = ArtMatch.Get(j, "description") as string;
            if (string.IsNullOrWhiteSpace(desc))
            {
                var ex = (ArtMatch.Get(j, "extract") as string) ?? ""; var dot = ex.IndexOf(". ", StringComparison.Ordinal);
                desc = dot > 0 ? ex.Substring(0, dot) : ex;
            }
            if (filmWord.IsMatch(desc)) return true;
            return year > 0 && Regex.IsMatch(desc, @"(?<!\d)" + year + @"(?!\d)");
        }
    }

    public partial class Pictures
    {
        // what a source is asked for: the row's own release, except a collection of several titles - its first title (and year), as a
        // film. (Its cache key stays the collection's, which is the first title's anyway.)
        public static ReleaseInfo ArtInfo(ReleaseInfo r)
        {
            if (r == null || r.Kind != "collection" || r.Titles.Count < 2) return r;
            var first = r.Titles[0]; var m = Regex.Match(first, @"^(.*?)\s*\(((?:19|20)\d\d)\)$");
            var x = new ReleaseInfo { Raw = r.Raw, Kind = "movie", Title = m.Success ? m.Groups[1].Value : first, Year = m.Success ? int.Parse(m.Groups[2].Value) : r.Year };
            return x;
        }
    }

    // the placeholder tile's colours: a hue from a stable hash of the title (FNV-1a of its normalised form), so a title always gets the
    // same tint - soft (not loud), never grey, dark enough for white initials, the same in dark and light mode
    public static class TileTint
    {
        public static uint Hash(string title)
        {
            uint h = 2166136261; foreach (var b in Encoding.UTF8.GetBytes(ReleaseName.Norm(title ?? ""))) { h ^= b; h *= 16777619; }
            return h;
        }
        public static int Hue(string title) { return (int)(Hash(title) % 360); }
        // [top-left, bottom-right] as RGB bytes
        public static byte[][] Colors(string title)
        {
            var h = Hue(title);
            return new[] { Hsl(h, 0.40, 0.40), Hsl((h + 32) % 360, 0.44, 0.26) };
        }
        public static byte[] Hsl(double h, double s, double l)
        {
            double c = (1 - Math.Abs(2 * l - 1)) * s, hp = h / 60.0, x = c * (1 - Math.Abs(hp % 2 - 1)), m = l - c / 2;
            double r = 0, g = 0, b = 0;
            if (hp < 1) { r = c; g = x; } else if (hp < 2) { r = x; g = c; } else if (hp < 3) { g = c; b = x; } else if (hp < 4) { g = x; b = c; } else if (hp < 5) { r = x; b = c; } else { r = c; b = x; }
            Func<double, byte> k = v => (byte)Math.Max(0, Math.Min(255, Math.Round((v + m) * 255)));
            return new[] { k(r), k(g), k(b) };
        }
    }

    // the list's title for a row: a collection shows two titles at most, then "+N more" (all of them are in the tooltip)
    public static class ListText
    {
        public static string Line(ReleaseInfo r)
        {
            if (r == null) return "";
            if (r.Kind == "collection" && r.Titles.Count > 2) return r.Titles[0] + " · " + r.Titles[1] + " · +" + (r.Titles.Count - 2) + " more";
            return r.Kind == "other" ? r.Raw : r.Line;
        }
        // the tooltip: a collection's every title, then the raw name
        public static string Tip(ReleaseInfo r, string raw)
        {
            if (r != null && r.Kind == "collection" && r.Titles.Count > 2) return string.Join("\n", r.Titles) + "\n\n" + raw;
            return raw;
        }
    }
}
