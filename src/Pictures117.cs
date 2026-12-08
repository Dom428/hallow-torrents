// Hallow Torrents 1.17 - posters and banners for the list. Where a picture comes from, in this order:
//   1. YOUR media server (Jellyfin / Emby / Plex from Media server / NAS): its library is searched by the clean title (and year),
//      then its Primary (poster) and Thumb / Banner / backdrop images are fetched. The same private-address-only rule as the
//      hand-off (ServerNet), never through the VPN binding; the stored key / token is read when it's needed and never logged.
//   2. Optional online lookups (OFF until you turn them on, after a one-time note that titles are sent): TVMaze for shows
//      (api.tvmaze.com/singlesearch/shows?q=, no key) and Wikipedia for films (the REST page summary of "<Title> (<year> film)" /
//      "<Title> (film)", no key). Only over the VPN (sockets bound to it, like RSS), https only, one request at a time with a gap,
//      and nothing but the clean title (and year) is sent - never the release name, group, hash or anything about you.
//   3. Pictures next to the files once a download has finished: poster.jpg / folder.jpg / cover.jpg (banner.jpg / fanart.jpg wide).
// "Change picture..." can set your own file (kept until you change it) or search again. Settings > Pictures turns all of it off.
// The cache (<data>\posters) keeps resized JPEGs: a poster, a wide picture and a small one for the phone (30 KB at most), 50 MB in
// all, the least recently shown go first. This file has no window code: resizing is behind IPictureShrink (the app gives WPF's;
// the headless copy has none, so it only serves pictures the app already saved).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace HallowTorrents
{
    // ---------------------------------------------------------------- what a source answers with, and the HTTP behind it
    public class ArtReply { public int Status; public byte[] Body; public string Text { get { return Body == null ? "" : Encoding.UTF8.GetString(Body); } } }
    public interface IArtFetch { ArtReply Get(string url, IDictionary<string, string> headers, int maxBytes); }
    public class ArtFound { public byte[] Poster, Wide; public string Source; }
    public interface IArtSource
    {
        string Name { get; }
        // false = can't ask right now (no server set up, the VPN is off): try again later, it isn't a miss
        bool Ready { get; }
        ArtFound Find(ReleaseInfo r);
    }
    public interface IPictureShrink
    {
        // a JPEG no bigger than maxW x maxH (and maxBytes when > 0); null = not a picture
        byte[] Jpeg(byte[] image, int maxW, int maxH, int maxBytes);
    }

    public static class ArtMatch
    {
        static string Bare(string t) { var n = ReleaseName.Norm(t); n = Regex.Replace(n, @"^(the|a|an) ", ""); n = Regex.Replace(n, @" (us|uk|au|nz|ca)$", ""); return Regex.Replace(n, @" (19|20)\d\d$", ""); }
        // the same title (case, punctuation, "The", a country or year suffix don't matter)
        public static bool Same(string a, string b) { return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && Bare(a) == Bare(b); }
        public static bool YearOk(int want, int got) { return want <= 0 || got <= 0 || Math.Abs(want - got) <= 1; }
        public static object Get(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        public static int Int(object o) { if (o == null) return 0; int i; return int.TryParse(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture), out i) ? i : 0; }
        public static Dictionary<string, object> Json(string s) { try { return new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 }.Deserialize<Dictionary<string, object>>(s); } catch { return null; } }
    }

    // ---------------------------------------------------------------- 1. your media server
    public class MediaServerArt : IArtSource
    {
        readonly Func<TorSettings> settings; readonly Func<string, string> key; readonly IArtFetch http;
        // key(server) = the stored key / token, read only when a request goes out
        public MediaServerArt(Func<TorSettings> settings, Func<string, string> key, IArtFetch http) { this.settings = settings; this.key = key; this.http = http; }
        string Server { get { var s = settings(); return s == null ? "none" : s.MediaServer; } }
        string Url { get { var s = settings(); return s == null ? null : Nas.UrlOf(s); } }
        public string Name { get { return Nas.ServerName(Server); } }
        public bool Ready { get { return Server != "none" && !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrEmpty(key(Server)); } }
        string Base(int port) { var u = ServerNet.Normalize(Url, port).TrimEnd('/'); if (Server == "emby" && !u.EndsWith("/emby", StringComparison.OrdinalIgnoreCase)) u += "/emby"; return u; }

        public ArtFound Find(ReleaseInfo r)
        {
            if (!Ready || r == null || string.IsNullOrEmpty(r.Title)) return null;
            return Server == "plex" ? Plex(r) : Emby(r);
        }
        // Jellyfin / Emby: GET /Items?searchTerm=<title>&IncludeItemTypes=Series|Movie&Recursive=true, then /Items/{id}/Images/Primary
        ArtFound Emby(ReleaseInfo r)
        {
            var b = Base(8096); var h = new Dictionary<string, string> { { "X-Emby-Token", key(Server) }, { "Accept", "application/json" } };
            var type = r.IsShow ? "Series" : "Movie";
            var a = http.Get(b + "/Items?searchTerm=" + Uri.EscapeDataString(r.Title) + "&IncludeItemTypes=" + type + "&Recursive=true&Limit=10&Fields=ProductionYear", h, 2 * 1024 * 1024);
            if (a == null || a.Status != 200) return null;
            var j = ArtMatch.Json(a.Text); var items = ArtMatch.Get(j, "Items") as System.Collections.ArrayList; if (items == null) return null;
            foreach (var it in items)
            {
                var name = ArtMatch.Get(it, "Name") as string; var year = ArtMatch.Int(ArtMatch.Get(it, "ProductionYear"));
                if (!ArtMatch.Same(name, r.Title) || (!r.IsShow && !ArtMatch.YearOk(r.Year, year))) continue;
                var id = ArtMatch.Get(it, "Id") as string; if (string.IsNullOrEmpty(id) || !Regex.IsMatch(id, "^[A-Za-z0-9-]{1,64}$")) continue;
                var tags = ArtMatch.Get(it, "ImageTags") as Dictionary<string, object>;
                var f = new ArtFound { Source = Name };
                if (tags == null || tags.ContainsKey("Primary")) { var p = http.Get(b + "/Items/" + id + "/Images/Primary?maxHeight=600&quality=90", h, 8 * 1024 * 1024); if (p != null && p.Status == 200 && p.Body != null && p.Body.Length > 0) f.Poster = p.Body; }
                string wide = tags != null && tags.ContainsKey("Thumb") ? "Thumb" : tags != null && tags.ContainsKey("Banner") ? "Banner" : null;
                var backs = ArtMatch.Get(it, "BackdropImageTags") as System.Collections.ArrayList;
                if (wide == null && backs != null && backs.Count > 0) wide = "Backdrop/0";
                if (wide != null) { var w = http.Get(b + "/Items/" + id + "/Images/" + wide + "?maxWidth=720&quality=90", h, 8 * 1024 * 1024); if (w != null && w.Status == 200 && w.Body != null && w.Body.Length > 0) f.Wide = w.Body; }
                if (f.Poster != null || f.Wide != null) return f;
            }
            return null;
        }
        // Plex: GET /hubs/search?query=<title> (X-Plex-Token header), the movie / show with that title, then its thumb (poster) and
        // banner / art (wide)
        ArtFound Plex(ReleaseInfo r)
        {
            var b = Base(32400); var h = new Dictionary<string, string> { { "X-Plex-Token", key("plex") }, { "Accept", "application/xml" } };
            var a = http.Get(b + "/hubs/search?query=" + Uri.EscapeDataString(r.Title) + "&limit=10", h, 4 * 1024 * 1024);
            if (a == null || a.Status == 404) a = http.Get(b + "/search?query=" + Uri.EscapeDataString(r.Title), h, 4 * 1024 * 1024);
            if (a == null || a.Status != 200) return null;
            System.Xml.Linq.XElement x; try { x = System.Xml.Linq.XElement.Parse(a.Text); } catch { return null; }
            var want = r.IsShow ? "show" : "movie";
            foreach (var e in x.Descendants().Where(d => (string)d.Attribute("type") == want))
            {
                var name = (string)e.Attribute("title"); var year = ArtMatch.Int((string)e.Attribute("year"));
                if (!ArtMatch.Same(name, r.Title) || (!r.IsShow && !ArtMatch.YearOk(r.Year, year))) continue;
                var f = new ArtFound { Source = "Plex" };
                Func<string, byte[]> img = p => { if (string.IsNullOrEmpty(p) || !p.StartsWith("/library/")) return null; var g = http.Get(b + p, h, 8 * 1024 * 1024); return g != null && g.Status == 200 && g.Body != null && g.Body.Length > 0 ? g.Body : null; };
                f.Poster = img((string)e.Attribute("thumb"));
                f.Wide = img((string)e.Attribute("banner") ?? (string)e.Attribute("art"));
                if (f.Poster != null || f.Wide != null) return f;
            }
            return null;
        }
    }

    // ---------------------------------------------------------------- 2. TVMaze and Wikipedia (optional, off by default)
    public partial class OnlineArt : IArtSource
    {
        readonly Func<TorSettings> settings; readonly IArtFetch http; readonly Func<bool> vpnUp;
        public Func<DateTime> Now = () => DateTime.UtcNow;
        public Action<int> Sleep = ms => Thread.Sleep(ms);
        public int GapMs = 1500;          // between two requests
        public int PerHour = 120;         // requests an hour, at most
        DateTime last = DateTime.MinValue; readonly Queue<DateTime> hour = new Queue<DateTime>();
        public readonly List<string> Sent = new List<string>();   // tests: every address asked (they hold the title and year only)
        public OnlineArt(Func<TorSettings> settings, Func<bool> vpnUp, IArtFetch http) { this.settings = settings; this.vpnUp = vpnUp; this.http = http; }
        public string Name { get { return "online"; } }
        public bool Ready { get { var s = settings(); return s != null && s.PicturesOn && s.PicturesOnline && s.PicturesOnlineOk && vpnUp(); } }
        public const string UserAgent = "HallowTorrents/" + BuildInfo.Version + " (picture lookup; https://github.com/Dom428/hallow-torrents)";

        ArtReply Ask(string url, int max)
        {
            if (!url.StartsWith("https://", StringComparison.Ordinal)) return null;   // https only
            lock (hour)
            {
                var now = Now();
                while (hour.Count > 0 && (now - hour.Peek()).TotalHours >= 1) hour.Dequeue();
                if (hour.Count >= PerHour) return null;
                var wait = GapMs - (int)(now - last).TotalMilliseconds; if (wait > 0) Sleep(wait);
                last = Now(); hour.Enqueue(last); Sent.Add(url);
            }
            return http.Get(url, new Dictionary<string, string> { { "User-Agent", UserAgent }, { "Accept", "application/json" } }, max);
        }
        public ArtFound Find(ReleaseInfo r)
        {
            if (!Ready || r == null || string.IsNullOrEmpty(r.Title)) return null;
            return r.IsShow ? Show(r) : Film(r);
        }
        // shows: https://api.tvmaze.com/singlesearch/shows?q=<title> (its "image.medium" / "original"), and its banner / background
        ArtFound Show(ReleaseInfo r)
        {
            var a = Ask("https://api.tvmaze.com/singlesearch/shows?q=" + Uri.EscapeDataString(r.Title), 512 * 1024);
            if (a == null || a.Status != 200) return null;
            var j = ArtMatch.Json(a.Text); if (j == null || !ArtMatch.Same(ArtMatch.Get(j, "name") as string, r.Title)) return null;
            var prem = ArtMatch.Get(j, "premiered") as string; int py = prem != null && prem.Length >= 4 ? ArtMatch.Int(prem.Substring(0, 4)) : 0;
            if (r.Year > 0 && py > 0 && Math.Abs(py - r.Year) > 1) return null;
            var img = ArtMatch.Get(j, "image");
            var url = (ArtMatch.Get(img, "medium") as string) ?? (ArtMatch.Get(img, "original") as string);
            var f = new ArtFound { Source = "TVMaze" };
            if (url != null) { var p = Ask(url, 4 * 1024 * 1024); if (p != null && p.Status == 200) f.Poster = p.Body; }
            var id = ArtMatch.Int(ArtMatch.Get(j, "id"));
            if (id > 0)
            {
                var im = Ask("https://api.tvmaze.com/shows/" + id + "/images", 1024 * 1024);
                var list = im != null && im.Status == 200 ? ArtMatch.Json("{\"a\":" + im.Text + "}") : null;
                var arr = list == null ? null : ArtMatch.Get(list, "a") as System.Collections.ArrayList;
                if (arr != null)
                {
                    var pick = arr.Cast<object>().FirstOrDefault(o => (ArtMatch.Get(o, "type") as string) == "background" && ArtMatch.Get(o, "main") is bool && (bool)ArtMatch.Get(o, "main"))
                        ?? arr.Cast<object>().FirstOrDefault(o => (ArtMatch.Get(o, "type") as string) == "background") ?? arr.Cast<object>().FirstOrDefault(o => (ArtMatch.Get(o, "type") as string) == "banner");
                    var res = ArtMatch.Get(pick, "resolutions"); var wu = (ArtMatch.Get(ArtMatch.Get(res, "medium"), "url") as string) ?? (ArtMatch.Get(ArtMatch.Get(res, "original"), "url") as string);
                    if (wu != null) { var w = Ask(wu, 6 * 1024 * 1024); if (w != null && w.Status == 200) f.Wide = w.Body; }
                }
            }
            return f.Poster != null || f.Wide != null ? f : null;
        }
        // films: https://en.wikipedia.org/api/rest_v1/page/summary/<Title>_(<year>_film), then <Title>_(film), then <Title> (1.17.1);
        // only an article about a film (FilmPages / FilmPageOk are in Pictures1171.cs)
        ArtFound Film(ReleaseInfo r)
        {
            foreach (var page in FilmPages(r))
            {
                var a = Ask("https://en.wikipedia.org/api/rest_v1/page/summary/" + Uri.EscapeDataString(page.Replace(' ', '_')), 512 * 1024);
                if (a == null || a.Status != 200) continue;
                var j = ArtMatch.Json(a.Text); if (!FilmPageOk(j, r.Year)) continue;
                var url = (ArtMatch.Get(ArtMatch.Get(j, "thumbnail"), "source") as string) ?? (ArtMatch.Get(ArtMatch.Get(j, "originalimage"), "source") as string);
                if (url == null) continue;
                var p = Ask(url, 6 * 1024 * 1024);
                if (p != null && p.Status == 200 && p.Body != null && p.Body.Length > 0) return new ArtFound { Poster = p.Body, Source = "Wikipedia" };
            }
            return null;
        }
    }

    // ---------------------------------------------------------------- 3. pictures next to the files
    public static class LocalArt
    {
        public static readonly string[] Posters = { "poster.jpg", "poster.png", "folder.jpg", "folder.png", "cover.jpg", "cover.png" };
        public static readonly string[] Wides = { "banner.jpg", "banner.png", "fanart.jpg", "backdrop.jpg", "landscape.jpg" };
        // folders = the torrent's own folder (or a single file's folder); pictures bigger than 10 MB are left alone
        public static ArtFound Find(IEnumerable<string> folders)
        {
            foreach (var d in folders ?? new string[0])
            {
                try
                {
                    if (string.IsNullOrEmpty(d) || !Directory.Exists(d)) continue;
                    Func<string[], byte[]> first = names => { foreach (var n in names) { var p = Path.Combine(d, n); var fi = new FileInfo(p); if (fi.Exists && fi.Length > 0 && fi.Length < 10 * 1024 * 1024) return File.ReadAllBytes(p); } return null; };
                    var f = new ArtFound { Poster = first(Posters), Wide = first(Wides), Source = "Folder" };
                    if (f.Poster != null || f.Wide != null) return f;
                }
                catch { }
            }
            return null;
        }
    }

    // ---------------------------------------------------------------- the cache on disk
    [DataContract]
    public class PicEntry
    {
        [DataMember] public string Key, Source;       // "show:the gilded age" / "movie:wildwood|2026"; "Jellyfin", "TVMaze", "Folder", "You"...
        [DataMember] public string Id;                // the files' name: <id>.jpg, <id>-w.jpg, <id>-s.jpg
        [DataMember] public bool HasPoster, HasWide, HasSmall, Manual, Miss;
        [DataMember] public long Bytes, Used;         // Used = ticks (UTC) it was last shown
        [DataMember] public string RetryAt;           // a miss: look again after this (UTC, "s")
        [DataMember] public bool LocalTried;          // a miss: the finished files were looked at too
        [DataMember] public int SmallW, SmallH;
        // 1.17.1: why a miss is a miss - "notfound" (every source was asked: 24 h), "nosource" (nothing could be asked: no server address,
        // online off) or "couldnt" (a source couldn't be asked: the VPN was off, an error). When a source changes only "notfound" keeps
        // its wait; 1.17's misses have no reason (most were made before anything could be asked) and are looked at again too.
        [DataMember] public string Why;
    }
    [DataContract]
    public class PicIndex { [DataMember] public List<PicEntry> Items = new List<PicEntry>(); }

    public class PosterCache
    {
        public readonly string Dir; public long MaxBytes;
        public Func<DateTime> Now = () => DateTime.UtcNow;
        PicIndex data = new PicIndex(); readonly object lk = new object();
        readonly Dictionary<string, PicEntry> byKey = new Dictionary<string, PicEntry>();   // the list asks for every row it shows
        string IndexFile { get { return Path.Combine(Dir, "index.json"); } }
        public PosterCache(string dir, long maxBytes = 50L * 1024 * 1024) { Dir = dir; MaxBytes = maxBytes; Load(); }
        public static string IdOf(string key)
        {
            using (var s = SHA1.Create()) return string.Concat(s.ComputeHash(Encoding.UTF8.GetBytes(key ?? "")).Take(10).Select(b => b.ToString("x2")));
        }
        void Load()
        {
            try { if (File.Exists(IndexFile)) using (var f = File.OpenRead(IndexFile)) data = (PicIndex)new DataContractJsonSerializer(typeof(PicIndex)).ReadObject(f) ?? new PicIndex(); } catch { data = new PicIndex(); }
            if (data.Items == null) data.Items = new List<PicEntry>();
            data.Items.RemoveAll(e => e == null || e.Key == null);
            byKey.Clear(); foreach (var e in data.Items) byKey[e.Key] = e;
        }
        void Save()
        {
            if (TorSettings.Frozen) return;
            try { Directory.CreateDirectory(Dir); var tmp = IndexFile + ".tmp"; using (var f = File.Create(tmp)) new DataContractJsonSerializer(typeof(PicIndex)).WriteObject(f, data); if (File.Exists(IndexFile)) File.Replace(tmp, IndexFile, null); else File.Move(tmp, IndexFile); } catch { }
        }
        public PicEntry Find(string key) { if (key == null) return null; lock (lk) { PicEntry e; return byKey.TryGetValue(key, out e) ? e : null; } }
        void Add(PicEntry e) { data.Items.Add(e); byKey[e.Key] = e; }
        void Drop(PicEntry e) { data.Items.Remove(e); PicEntry x; if (byKey.TryGetValue(e.Key, out x) && x == e) byKey.Remove(e.Key); }
        public List<PicEntry> All() { lock (lk) return data.Items.ToList(); }
        public long TotalBytes { get { lock (lk) return data.Items.Sum(e => e.Bytes); } }
        public string PathOf(string key, string kind)   // kind "" poster, "w" wide, "s" small
        {
            var e = Find(key); if (e == null || e.Miss) return null;
            if ((kind == "" && !e.HasPoster) || (kind == "w" && !e.HasWide) || (kind == "s" && !e.HasSmall)) return null;
            var p = Path.Combine(Dir, e.Id + (kind == "" ? "" : "-" + kind) + ".jpg");
            return System.IO.File.Exists(p) ? p : null;
        }
        public byte[] Small(string key) { var p = PathOf(key, "s"); try { return p == null ? null : System.IO.File.ReadAllBytes(p); } catch { return null; } }
        // shown: it moves to the back of the "least recently used" line (saved at most once a minute per picture)
        public void Touch(string key)
        {
            lock (lk) { PicEntry e; if (key == null || !byKey.TryGetValue(key, out e)) return; var t = Now().Ticks; if (t - e.Used < TimeSpan.TicksPerMinute) return; e.Used = t; }
            Save();
        }
        public void Put(string key, string source, byte[] poster, byte[] wide, byte[] small, bool manual, int smallW = 0, int smallH = 0)
        {
            lock (lk)
            {
                Directory.CreateDirectory(Dir);
                PicEntry e; byKey.TryGetValue(key, out e);
                if (e != null) { Delete(e); Drop(e); }
                e = new PicEntry { Key = key, Source = source, Id = IdOf(key), Manual = manual, Used = Now().Ticks, SmallW = smallW, SmallH = smallH };
                Action<byte[], string> write = (b, suffix) => { if (b == null) return; System.IO.File.WriteAllBytes(Path.Combine(Dir, e.Id + suffix + ".jpg"), b); e.Bytes += b.Length; };
                write(poster, ""); write(wide, "-w"); write(small, "-s");
                e.HasPoster = poster != null; e.HasWide = wide != null; e.HasSmall = small != null;
                Add(e);
                Evict(e);
            }
            Save();
        }
        public void Miss(string key, DateTime retryAt, bool localTried, string why = null)
        {
            lock (lk)
            {
                PicEntry e; byKey.TryGetValue(key, out e);
                if (e != null) { if (e.Manual) return; Delete(e); Drop(e); }
                Add(new PicEntry { Key = key, Id = IdOf(key), Miss = true, RetryAt = retryAt.ToString("s"), LocalTried = localTried, Used = Now().Ticks, Why = why });
                // misses are tiny, but never more than 5,000 of them
                var misses = data.Items.Where(x => x.Miss).OrderBy(x => x.Used).ToList(); foreach (var m in misses.Take(Math.Max(0, misses.Count - 5000))) Drop(m);
            }
            Save();
        }
        // 1.17.1: a source changed (online turned on, a media server saved, the VPN came up): drop the misses that only happened because
        // nothing could be asked, so they're looked up again now. Real "not found" misses keep their day. Returns the keys dropped.
        public List<string> ClearWaiting()
        {
            List<string> keys;
            lock (lk) { var drop = data.Items.Where(e => e.Miss && e.Why != PicWhy.NotFound).ToList(); keys = drop.Select(e => e.Key).ToList(); foreach (var e in drop) Drop(e); }
            if (keys.Count > 0) Save();
            return keys;
        }
        public void Forget(string key)
        {
            lock (lk) { PicEntry e; if (key == null || !byKey.TryGetValue(key, out e)) return; Delete(e); Drop(e); }
            Save();
        }
        public void Clear()
        {
            lock (lk) { foreach (var e in data.Items) Delete(e); data.Items.Clear(); byKey.Clear(); }
            Save();
        }
        void Delete(PicEntry e)
        {
            foreach (var s in new[] { "", "-w", "-s" }) try { var p = Path.Combine(Dir, e.Id + s + ".jpg"); if (System.IO.File.Exists(p)) System.IO.File.Delete(p); } catch { }
        }
        // over the limit: the least recently shown go first (your own pictures last), never the one just added
        void Evict(PicEntry keep)
        {
            long total = data.Items.Sum(x => x.Bytes);
            foreach (var e in data.Items.Where(x => x != keep && x.Bytes > 0).OrderBy(x => x.Manual ? 1 : 0).ThenBy(x => x.Used).ToList())
            {
                if (total <= MaxBytes) break;
                total -= e.Bytes; Delete(e); Drop(e);
            }
        }
    }

    // ---------------------------------------------------------------- the service: what the list wants, looked up one at a time
    public partial class Pictures : IDisposable
    {
        public readonly PosterCache Cache; readonly Func<TorSettings> settings;
        public IArtSource Server, Online;          // the app sets the real ones; tests set fakes
        public IPictureShrink Shrink;               // null in the headless copy: nothing new is saved there
        public event Action<string> Changed;        // a key's picture arrived / went
        public Action<string> Log = s => { };
        public Func<DateTime> Now = () => DateTime.UtcNow;
        public int MissHours = 24;
        readonly object lk = new object(); readonly Queue<Want> queue = new Queue<Want>(); readonly HashSet<string> queued = new HashSet<string>();
        readonly AutoResetEvent wake = new AutoResetEvent(false); volatile bool stop; Thread worker;
        public class Want { public string Key; public ReleaseInfo R; public Func<IEnumerable<string>> Folders; public bool Complete, Force; }

        public Pictures(string dir, Func<TorSettings> settings) { Cache = new PosterCache(dir); this.settings = settings; }
        TorSettings S { get { return settings(); } }
        public bool On { get { var s = S; return s != null && s.PicturesOn; } }
        public static string KeyOf(ReleaseInfo r) { return r == null ? null : r.GroupKey; }

        // the list shows a row: look its picture up if there isn't one yet (a miss is looked at again after a day, or once it has
        // finished and its folder hasn't been checked)
        public void Ask(ReleaseInfo r, Func<IEnumerable<string>> folders, bool complete)
        {
            var w = Due(r, folders, complete); if (w != null) Enqueue(w);
        }
        // the Want for a row if its picture should be looked up now (null = it has one, or its miss isn't due yet)
        Want Due(ReleaseInfo r, Func<IEnumerable<string>> folders, bool complete)
        {
            if (!On || Shrink == null) return null;
            var key = KeyOf(r); if (key == null) return null;
            var e = Cache.Find(key);
            if (e != null && !e.Miss) return null;
            if (e != null && e.Miss)
            {
                DateTime at; bool due = !DateTime.TryParse(e.RetryAt, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal, out at) || Now() >= at;
                if (!due && !(complete && !e.LocalTried && S.PicturesLocal)) return null;
            }
            return new Want { Key = key, R = r, Folders = folders, Complete = complete };
        }
        // 1.17.1: a source changed - the misses that came from "nothing could be asked" go, and the rows on screen are looked up first
        // (in their order, ahead of anything already waiting); the rest follow as they're shown. Returns how many misses were dropped.
        public int SourceChanged(IEnumerable<Want> visible)
        {
            var n = Cache.ClearWaiting().Count;
            AskFirst(visible);
            return n;
        }
        public void AskFirst(IEnumerable<Want> rows)
        {
            var first = new List<Want>();
            foreach (var x in rows ?? new Want[0]) { if (x == null) continue; var w = Due(x.R, x.Folders, x.Complete); if (w != null && !first.Any(f => f.Key == w.Key)) first.Add(w); }
            if (first.Count == 0) return;
            lock (lk)
            {
                var keys = new HashSet<string>(first.Select(w => w.Key));
                var rest = queue.Where(w => !keys.Contains(w.Key)).ToList();
                queue.Clear(); foreach (var w in first.Concat(rest)) { queue.Enqueue(w); queued.Add(w.Key); }
            }
            Start();
        }
        public bool NoWorker;   // tests: the queue is only filled, never worked through
        public List<string> PendingKeys { get { lock (lk) return queue.Select(w => w.Key).ToList(); } }
        public void SearchAgain(ReleaseInfo r, Func<IEnumerable<string>> folders, bool complete)
        {
            var key = KeyOf(r); if (key == null) return;
            Cache.Forget(key); Fire(key);
            Enqueue(new Want { Key = key, R = r, Folders = folders, Complete = complete, Force = true });
        }
        void Enqueue(Want w)
        {
            lock (lk) { if (!queued.Add(w.Key)) return; queue.Enqueue(w); }
            Start();
        }
        void Start()
        {
            if (NoWorker) return;
            if (worker == null) lock (lk) if (worker == null) { worker = new Thread(Loop) { IsBackground = true, Name = "pictures", Priority = ThreadPriority.BelowNormal }; worker.Start(); }
            wake.Set();
        }
        public int Pending { get { lock (lk) return queue.Count; } }
        void Loop()
        {
            while (!stop)
            {
                Want w = null; lock (lk) if (queue.Count > 0) w = queue.Dequeue();
                if (w == null) { wake.WaitOne(30000); continue; }
                try { Lookup(w); } catch (Exception e) { try { Log("pictures: " + Family.OneLine(e.Message)); } catch { } }
                lock (lk) queued.Remove(w.Key);
            }
        }
        // one lookup, in the order: your media server, online (if on), the finished files. Returns the source used, or null. (Tests
        // call it straight.)
        public string Lookup(Want w)
        {
            var s = S; if (s == null || !s.PicturesOn || Shrink == null || w == null || w.R == null) return null;
            ArtFound f = null; bool waiting = false, asked = false;
            var info = ArtInfo(w.R);   // 1.17.1: a collection is looked up by its first title
            var srcs = new List<IArtSource>();
            if (s.PicturesServer && Server != null) srcs.Add(Server);
            if (s.PicturesOnline && Online != null) srcs.Add(Online);
            foreach (var src in srcs)
            {
                if (!src.Ready) { if (src == Online && s.PicturesOnline && s.PicturesOnlineOk) waiting = true; continue; }
                try { f = src.Find(info); asked = true; } catch (Exception e) { Log("pictures: " + src.Name + " - " + Family.OneLine(e.Message)); waiting = true; }
                if (f != null && (f.Poster != null || f.Wide != null)) break;
                f = null;
            }
            bool localTried = false;
            if (f == null && s.PicturesLocal && w.Complete && w.Folders != null) { localTried = true; f = LocalArt.Find(w.Folders()); }
            if (f == null)
            {
                // nothing anywhere: not asked again for a day (sooner if a source couldn't be asked, e.g. the VPN was off). 1.17.1: the
                // reason is kept, so a miss that only happened because nothing could be asked is dropped as soon as a source changes
                var why = PicWhy.Of(asked, waiting);
                Cache.Miss(w.Key, Now().AddHours(why == PicWhy.Couldnt ? 1 : MissHours), localTried, why);
                return null;
            }
            return Store(w.Key, f.Source, f.Poster, f.Wide, false) ? f.Source : null;
        }
        // resized into the cache: poster 300 x 450, wide 640 x 360, small for the phone 120 x 180 and 30 KB at most
        public bool Store(string key, string source, byte[] poster, byte[] wide, bool manual)
        {
            if (Shrink == null) return false;
            byte[] p = null, w = null, sm = null;
            try { if (poster != null) p = Shrink.Jpeg(poster, 300, 450, 0); } catch { p = null; }
            try { if (wide != null) w = Shrink.Jpeg(wide, 640, 360, 0); } catch { w = null; }
            try { var from = poster ?? wide; if (from != null) sm = Shrink.Jpeg(from, 120, 180, 30 * 1024); } catch { sm = null; }
            if (p == null && w == null) return false;
            Cache.Put(key, source, p, w, sm != null && sm.Length <= 30 * 1024 ? sm : null, manual);
            Fire(key);
            return true;
        }
        // "Change picture..." > a file of your own
        public string SetOwn(ReleaseInfo r, string file)
        {
            var key = KeyOf(r); if (key == null) return "This one has no picture slot (it isn't a film or a show).";
            byte[] b; try { var fi = new FileInfo(file); if (!fi.Exists) return "That file isn't there."; if (fi.Length > 20 * 1024 * 1024) return "That picture is too big (20 MB at most)."; b = File.ReadAllBytes(file); } catch (Exception e) { return "Couldn't read it: " + Family.OneLine(e.Message); }
            return Store(key, "You", b, null, true) ? null : "That isn't a picture Hallow Torrents can read (JPEG, PNG, BMP or GIF).";
        }
        void Fire(string key) { var h = Changed; if (h != null) try { h(key); } catch { } }
        public void Dispose() { stop = true; wake.Set(); }
    }

    // ---------------------------------------------------------------- the real HTTP (tests use fakes - never these)
    // your media server: its address checked like the hand-off (private only), never through the VPN binding
    public class ServerArtFetch : IArtFetch
    {
        readonly Func<string, IPAddress[]> resolve;
        public ServerArtFetch(Func<string, IPAddress[]> resolve) { this.resolve = resolve; }
        public ArtReply Get(string url, IDictionary<string, string> headers, int maxBytes)
        {
            Uri u; string why; var pin = ServerNet.Pin(url, 8096, "The media server", resolve, out u, out why); if (pin == null) return null;
            using (var c = ServerNet.Client("pictures", pin)) return Read(c, u, headers, maxBytes, TimeSpan.FromSeconds(15));
        }
        public static ArtReply Read(HttpClient c, Uri u, IDictionary<string, string> headers, int maxBytes, TimeSpan timeout)
        {
            var m = new HttpRequestMessage(HttpMethod.Get, u);
            foreach (var h in headers ?? new Dictionary<string, string>()) { if (h.Key == "User-Agent") m.Headers.Remove("User-Agent"); m.Headers.TryAddWithoutValidation(h.Key, h.Value); }
            using (var r = c.SendAsync(m, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                if (!r.IsSuccessStatusCode) return new ArtReply { Status = (int)r.StatusCode };
                using (var s = r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                {
                    var ms = new MemoryStream(); var buf = new byte[65536]; int n; var until = DateTime.UtcNow + timeout;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > maxBytes) return new ArtReply { Status = 413 }; if (DateTime.UtcNow > until) return null; }
                    return new ArtReply { Status = (int)r.StatusCode, Body = ms.ToArray() };
                }
            }
        }
    }
    // TVMaze / Wikipedia: only over the VPN (sockets bound to its address, names looked up over it), https only, one redirect at most
    // (to https), no cookies; nothing at all while the VPN is off
    public class VpnArtFetch : IArtFetch
    {
        readonly Func<IPAddress> ip; readonly Func<List<IPAddress>> dns;
        public VpnArtFetch(Func<IPAddress> ip, Func<List<IPAddress>> dns) { this.ip = ip; this.dns = dns; }
        public ArtReply Get(string url, IDictionary<string, string> headers, int maxBytes)
        {
            var a = ip(); if (a == null) throw new VpnFetch.LockedException();
            Uri u; if (!Uri.TryCreate(url, UriKind.Absolute, out u) || u.Scheme != "https") return null;
            for (int hop = 0; hop < 2; hop++)
            {
                using (var c = BoundHttp.Create(a, dns() ?? new List<IPAddress>(), false))
                {
                    c.Timeout = TimeSpan.FromSeconds(20);
                    var m = new HttpRequestMessage(HttpMethod.Get, u);
                    foreach (var h in headers ?? new Dictionary<string, string>()) m.Headers.TryAddWithoutValidation(h.Key, h.Value);
                    using (var r = c.SendAsync(m, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                    {
                        int code = (int)r.StatusCode;
                        if (code >= 300 && code < 400 && r.Headers.Location != null)
                        {
                            var next = r.Headers.Location.IsAbsoluteUri ? r.Headers.Location : new Uri(u, r.Headers.Location);
                            if (next.Scheme != "https") return null; u = next; continue;
                        }
                        if (!r.IsSuccessStatusCode) return new ArtReply { Status = code };
                        using (var s = r.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                        {
                            var ms = new MemoryStream(); var buf = new byte[65536]; int n;
                            while ((n = s.Read(buf, 0, buf.Length)) > 0) { ms.Write(buf, 0, n); if (ms.Length > maxBytes) return new ArtReply { Status = 413 }; }
                            return new ArtReply { Status = code, Body = ms.ToArray() };
                        }
                    }
                }
            }
            return null;
        }
    }
}
