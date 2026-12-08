// Hallow Torrents 1.17 tests: the release-name parser (a table of 124 names), the list's grouping / filters / search (and 600
// torrents), the picture sources in their order - your media server (Jellyfin, Emby, Plex), online (TVMaze, Wikipedia), the
// finished files - all against FAKES (hand-written replies; nothing goes on the network), the picture cache's limits, the new pipe
// fields and "poster <hash>" for old and new Hallow Remotes, 1.16 settings loading, and a windowed + headless test copy.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows.Input;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        class FakeFetch : IArtFetch
        {
            public readonly List<string> Urls = new List<string>(); public readonly List<IDictionary<string, string>> Heads = new List<IDictionary<string, string>>();
            public Func<string, ArtReply> Answer = u => new ArtReply { Status = 404 };
            public ArtReply Get(string url, IDictionary<string, string> headers, int maxBytes) { Urls.Add(url); Heads.Add(headers); return Answer(url); }
        }
        class FakeShrink : IPictureShrink
        {
            public readonly List<string> Asked = new List<string>();
            public byte[] Jpeg(byte[] image, int maxW, int maxH, int maxBytes) { Asked.Add(maxW + "x" + maxH + "/" + maxBytes); return Encoding.ASCII.GetBytes("jpeg " + maxW + "x" + maxH + " of " + Encoding.ASCII.GetString(image)); }
        }
        class FakeSource : IArtSource
        {
            public string Name { get; set; }
            public bool Ready { get; set; }
            public int Calls; public Func<ReleaseInfo, ArtFound> F = r => null;
            public ArtFound Find(ReleaseInfo r) { Calls++; return F(r); }
        }
        static ArtReply Text(string s) { return new ArtReply { Status = 200, Body = Encoding.UTF8.GetBytes(s) }; }
        static ArtReply Bytes(string s) { return new ArtReply { Status = 200, Body = Encoding.ASCII.GetBytes(s) }; }
        static string Str(byte[] b) { return b == null ? null : Encoding.ASCII.GetString(b); }

        static void V117Unit()
        {
            ReleaseName.MaxYear = 2027;   // the table was read with 2027 as the latest year a film can have
            V117Names(); V117List(); V117Settings(); V117Sources(); V117Online(); V117Order(); V117Cache(); V117Pipe(); V117Ui();
        }

        // ---------------- the parser
        static void V117Names()
        {
            int bad = 0;
            foreach (var t in NameTable)
            {
                var r = ReleaseName.Parse(t[0]);
                var chips = string.Join(",", r.Chips);
                bool ok = r.Kind == t[1] && r.Line == t[2] && r.Title == t[3] && r.Year.ToString() == t[4] && r.Season.ToString() == t[5] && r.Episode.ToString() == t[6]
                    && (r.EpisodeTitle ?? "") == t[7] && chips == t[8] && (r.Group ?? "") == t[9] && (r.Site ?? "") == t[10] && (r.GroupKey ?? "") == t[11];
                if (!ok) bad++;
                Ok(ok, "1.17 name: " + t[0] + " -> " + r.Kind + " | " + r.Line + " | " + chips + (ok ? "" : " | y=" + r.Year + " s=" + r.Season + " e=" + r.Episode + " et=" + r.EpisodeTitle + " g=" + r.Group + " site=" + r.Site + " key=" + r.GroupKey));
            }
            Ok(NameTable.Length >= 100 && bad == 0, "1.17 the name table: " + NameTable.Length + " names, " + bad + " wrong");
            // the request's own examples, spelled out
            var g = ReleaseName.Of("The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv");
            Ok(g.Kind == "episode" && g.Line == "The Gilded Age · S4 E3 · Aint That Good News" && g.KindLabel == "Show" && g.FilterKind == "shows" && g.Code == "S4 E3" && g.Initials == "GA", "1.17 The Gilded Age S04E03: " + g.Line + " / " + g.Initials);
            var w = ReleaseName.Of("Wildwood (2026) [1080p] [WEBRip] [5.1] [YTS.GG - YTS.BZ]");
            Ok(w.Kind == "movie" && w.Line == "Wildwood (2026)" && w.KindLabel == "Movie" && w.FilterKind == "movies" && string.Join(",", w.Chips) == "1080p,5.1", "1.17 Wildwood (2026): " + w.Line);
            var y = ReleaseName.Of("Yogi's First Christmas 1980 A Scooby-Doo Christmas 2002 A Flintstones Christmas Carol 1994 DVDRip x264");
            Ok(y.Kind == "collection" && y.KindLabel == "Collection" && y.Titles.Count == 3 && y.FilterKind == "movies", "1.17 a bundle of three films is a collection: " + string.Join(" / ", y.Titles));
            var p = ReleaseName.Of("Paper.Lanterns.S01.COMPLETE.1080p.WEB.x264-GalaxyTV[TGx]");
            Ok(p.Kind == "season" && p.KindLabel == "Pack" && p.Code == "Season 1" && p.GroupKey == "show:paper lanterns", "1.17 a season pack: " + p.Line);
            var u = ReleaseName.Of("ubuntu-24.04.1-desktop-amd64.iso");
            Ok(u.Kind == "other" && u.KindLabel == "Other" && u.GroupKey == null && Pictures.KeyOf(u) == null, "1.17 an ISO is Other - no picture slot, no group");
            Ok(ReleaseName.Of("") != null && ReleaseName.Of(null) != null && ReleaseName.Parse(new string('.', 3000)).Kind == "other", "1.17 empty / odd names don't throw");
            Ok(ReferenceEquals(ReleaseName.Of(g.Raw), g), "1.17 a name is read once (cached)");
        }

        static TorrentView TV(string id, string name, double pct, string state, long size = 1000, int q = 0)
        {
            return new TorrentView { Id = id, Name = name, Progress = pct, Complete = pct >= 100, State = state, Size = size, Queue = q, Paused = state == "Paused" };
        }
        static List<TorrentView> Made117List()
        {
            return new List<TorrentView> {
                TV("g3", "The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 50, "Downloading", 600, 1),
                TV("w1", "Wildwood (2026) [1080p] [WEBRip] [5.1] [YTS.GG - YTS.BZ]", 100, "Seeding", 2000, 2),
                TV("g1", "The.Gilded.Age.S04E01.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv", 100, "Seeding", 200, 3),
                TV("n1", "Night.Sky.S02E05.1080p.WEB-DL.DDP5.1.H.264-NTb", 30, "Paused", 900, 4),
                TV("u1", "ubuntu-24.04.1-desktop-amd64.iso", 100, "Seeding", 5000, 5),
                TV("g2", "The Gilded Age S04E02 720p", 100, "Done", 200, 6),
                TV("y1", "Yogi's First Christmas 1980 A Scooby-Doo Christmas 2002 A Flintstones Christmas Carol 1994 DVDRip x264", 10, "Downloading", 3000, 7) };
        }
        // ---------------- the list: grouping, filters, search
        static void V117List()
        {
            var vs = Made117List(); var open = new List<string>(); var un = new List<string>();
            Func<List<LItem>, string> ids = l => string.Join(",", l.Select(x => x.IsGroup ? "[" + x.GroupKey + ":" + x.Count + "]" : x.Id));
            var a = ListModel.Arrange(vs, null, "All", "All", "", true, un, open);
            Ok(ids(a) == "[show:the gilded age:3],w1,n1,u1,y1", "1.17 three Gilded Age episodes become one show row at the first one's place; one Night Sky episode stays a row: " + ids(a));
            var grp = a[0];
            Ok(grp.Size == 1000 && Math.Abs(grp.Progress - 70) < 0.01 && grp.State == "Downloading" && grp.CountText == "3 episodes · 2 done" && grp.R.Title == "The Gilded Age", "1.17 the show row adds up: size, progress by size (70%), state, '3 episodes · 2 done': " + grp.Progress + " " + grp.State + " " + grp.CountText);
            open.Add("show:the gilded age");
            a = ListModel.Arrange(vs, null, "All", "All", "", true, un, open);
            Ok(ids(a) == "[show:the gilded age:3],g1,g2,g3,w1,n1,u1,y1" && a[1].Child && a[3].Child && a[0].Open, "1.17 an open show lists its episodes under it, in episode order: " + ids(a));
            a = ListModel.Arrange(vs, null, "All", "All", "", false, un, open);
            Ok(ids(a) == "g3,w1,g1,n1,u1,g2,y1", "1.17 grouping off: every torrent its own row, queue order: " + ids(a));
            un.Add("show:the gilded age");
            a = ListModel.Arrange(vs, null, "All", "All", "", true, un, open);
            Ok(ids(a) == "g3,w1,g1,n1,u1,g2,y1", "1.17 grouping off for one show: its episodes are rows again: " + ids(a));
            un.Clear();
            Ok(ids(ListModel.Arrange(vs, null, "Movies", "All", "", true, un, null)) == "w1,y1", "1.17 Movies: films and collections");
            Ok(ids(ListModel.Arrange(vs, null, "Shows", "All", "", true, un, null)) == "[show:the gilded age:3],n1", "1.17 Shows: the show row and the lone episode");
            Ok(ids(ListModel.Arrange(vs, null, "Other", "All", "", true, un, null)) == "u1", "1.17 Other: the ISO");
            Ok(ids(ListModel.Arrange(vs, null, "All", "Downloading", "", true, un, null)) == "g3,y1", "1.17 the state filter first: one Gilded Age episode downloading isn't a group");
            Ok(ids(ListModel.Arrange(vs, null, "Shows", "Paused", "", true, un, null)) == "n1", "1.17 kind and state together");
            Ok(ids(ListModel.Arrange(vs, null, "All", "All", "gilded", true, un, null)) == "[show:the gilded age:3]", "1.17 search 'gilded': the show row");
            Ok(ids(ListModel.Arrange(vs, null, "All", "All", "AINT that", true, un, null)) == "g3", "1.17 search by episode name, any case: " + ids(ListModel.Arrange(vs, null, "All", "All", "AINT that", true, un, null)));
            Ok(ids(ListModel.Arrange(vs, null, "All", "All", "MeGusta", true, un, null)) == "[show:the gilded age:2]", "1.17 search the raw name too (the 720p one has no group tag)");
            Ok(ids(ListModel.Arrange(vs, null, "All", "All", "scooby", true, un, null)) == "y1" && ids(ListModel.Arrange(vs, null, "All", "All", "nothing like this", true, un, null)) == "", "1.17 search a collection's other titles; no match: nothing");
            Ok(ListModel.GroupState(new List<TorrentView> { TV("a", "x", 100, "Seeding"), TV("b", "y", 100, "Done") }) == "Seeding" && ListModel.GroupState(new List<TorrentView> { TV("a", "x", 10, "Paused"), TV("b", "y", 20, "Paused") }) == "Paused"
                && ListModel.GroupState(new List<TorrentView> { TV("a", "x", 10, "Waiting for VPN"), TV("b", "y", 100, "Done") }) == "Waiting for VPN", "1.17 a show row's state: seeding / paused / waiting for the VPN");
            // 600 torrents
            var many = new List<TorrentView>();
            for (int i = 0; i < 600; i++) many.Add(TV("m" + i, i % 3 == 0 ? "Show.Number." + (i / 30) + ".S01E" + (i % 30).ToString("00") + ".1080p.WEB.x264-GRP" : i % 3 == 1 ? "Some Film " + i + " (" + (1990 + i % 30) + ") 1080p" : "made-up-image-" + i + ".iso", i % 100, "Downloading", 1000, i));
            var sw = Stopwatch.StartNew(); var first = ListModel.Arrange(many, null, "All", "All", "", true, un, null); var t1 = sw.ElapsedMilliseconds;
            sw.Restart(); for (int i = 0; i < 10; i++) ListModel.Arrange(many, null, "All", "All", "film", true, un, null); var t2 = sw.ElapsedMilliseconds / 10.0;
            Ok(first.Count(x => x.IsGroup) == 20 && first.Count == 420 && t1 < 1500 && t2 < 100, "1.17 600 torrents: 20 shows grouped, " + first.Count + " rows; first arrange " + t1 + " ms (names read), then " + t2.ToString("0.0") + " ms each");
        }

        // ---------------- settings: 1.16 files load with the new defaults
        static string Settings116Json()
        {
            var s = new TorSettings(); s.Fix(); s.SaveFolder = @"C:\Made\Up\Downloads"; s.LegalSeen = true;
            string json; using (var m = new MemoryStream()) { new DataContractJsonSerializer(typeof(TorSettings)).WriteObject(m, s); json = Encoding.UTF8.GetString(m.ToArray()); }
            var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            foreach (var k in d.Keys.Where(k => k.StartsWith("Pictures") || k == "ListDensity" || k == "ListExpanded" || k == "GroupShows" || k == "UngroupedShows" || k == "OpenShows").ToList()) d.Remove(k);
            return new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(d);
        }
        static void V117Settings()
        {
            var j = Settings116Json();
            Ok(!j.Contains("Pictures") && !j.Contains("ListDensity") && j.Contains("SaveFolder"), "1.17 a 1.16-shaped settings file (every 1.16 field, none of 1.17's)");
            var s = FromJson(j);
            Ok(s.PicturesOn && s.PicturesServer && !s.PicturesOnline && !s.PicturesOnlineOk && s.PicturesLocal, "1.17 1.16 settings load: pictures on, from the media server and the files; online off and not agreed to");
            Ok(s.ListDensity == "comfortable" && !s.ListExpanded && s.GroupShows && s.UngroupedShows != null && s.OpenShows != null && s.SaveFolder == @"C:\Made\Up\Downloads" && s.LegalSeen, "1.17 ...Comfortable, not expanded, shows grouped, empty lists; the 1.16 values kept");
            var n = new TorSettings(); n.Fix();
            Ok(n.PicturesOn && !n.PicturesOnline && n.ListDensity == "comfortable" && n.GroupShows, "1.17 a new install: the same defaults");
            Ok(FromJson("{\"ListDensity\":\"huge\"}").ListDensity == "comfortable" && FromJson("{\"ListDensity\":\"large\",\"ListExpanded\":true}").ListExpanded && FromJson("{\"ListDensity\":\"large\"}").ListDensity == "large", "1.17 an unknown density becomes Comfortable; Large and expanded are kept");
            var off = FromJson("{\"PicturesOn\":false,\"PicturesOnline\":true,\"PicturesOnlineOk\":true,\"GroupShows\":false,\"OpenShows\":[\"show:x\"]}");
            Ok(!off.PicturesOn && off.PicturesOnline && off.PicturesOnlineOk && !off.GroupShows && off.OpenShows.Count == 1, "1.17 the new settings round-trip");
        }

        // ---------------- 1. your media server (fakes: hand-written Jellyfin / Emby / Plex replies)
        static void V117Sources()
        {
            var s = new TorSettings(); s.Fix();
            var gilded = ReleaseName.Of("The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv");
            var wild = ReleaseName.Of("Wildwood (2026) [1080p] [WEBRip] [5.1] [YTS.GG - YTS.BZ]");
            // Jellyfin
            s.MediaServer = "jellyfin"; s.JellyfinUrl = "http://192.168.50.10:8096";
            var f = new FakeFetch();
            f.Answer = u =>
                u.StartsWith("http://192.168.50.10:8096/Items?searchTerm=The%20Gilded%20Age&IncludeItemTypes=Series&") ? Text("{\"Items\":[{\"Id\":\"zz1\",\"Name\":\"The Gilded Cage\",\"ProductionYear\":2021,\"ImageTags\":{\"Primary\":\"p\"}},{\"Id\":\"ab12cd\",\"Name\":\"The Gilded Age\",\"ProductionYear\":2022,\"ImageTags\":{\"Primary\":\"p\",\"Thumb\":\"t\"}}],\"TotalRecordCount\":2}")
                : u == "http://192.168.50.10:8096/Items/ab12cd/Images/Primary?maxHeight=600&quality=90" ? Bytes("POSTER-J")
                : u == "http://192.168.50.10:8096/Items/ab12cd/Images/Thumb?maxWidth=720&quality=90" ? Bytes("WIDE-J") : new ArtReply { Status = 404 };
            string keyAsked = null;
            var ms = new MediaServerArt(() => s, srv => { keyAsked = srv; return srv == "jellyfin" ? "made-up-jellyfin-key" : null; }, f);
            var a = ms.Find(gilded);
            Ok(a != null && a.Source == "Jellyfin" && Str(a.Poster) == "POSTER-J" && Str(a.Wide) == "WIDE-J", "1.17 Jellyfin: the show by its title (not 'The Gilded Cage'), its Primary poster and Thumb: " + string.Join(" ", f.Urls));
            Ok(f.Heads.All(h => h["X-Emby-Token"] == "made-up-jellyfin-key") && keyAsked == "jellyfin" && f.Urls.All(x => !x.Contains("made-up-jellyfin-key")), "1.17 ...the stored key goes in a header (never in an address)");
            Ok(f.Urls.All(x => !x.Contains("1080p") && !x.Contains("MeGusta") && !x.Contains("EZTV")), "1.17 ...only the clean title is searched");
            // Emby: the /emby base, a film with a year (the 2019 one with the same name is skipped), Backdrop as the wide picture
            s.MediaServer = "emby"; s.EmbyUrl = "http://192.168.50.11:8096"; f = new FakeFetch();
            f.Answer = u =>
                u.StartsWith("http://192.168.50.11:8096/emby/Items?searchTerm=Wildwood&IncludeItemTypes=Movie&") ? Text("{\"Items\":[{\"Id\":\"old1\",\"Name\":\"Wildwood\",\"ProductionYear\":2019,\"ImageTags\":{\"Primary\":\"p\"}},{\"Id\":\"new2\",\"Name\":\"Wildwood\",\"ProductionYear\":2026,\"ImageTags\":{\"Primary\":\"p\"},\"BackdropImageTags\":[\"b\"]}]}")
                : u == "http://192.168.50.11:8096/emby/Items/new2/Images/Primary?maxHeight=600&quality=90" ? Bytes("POSTER-E")
                : u == "http://192.168.50.11:8096/emby/Items/new2/Images/Backdrop/0?maxWidth=720&quality=90" ? Bytes("WIDE-E") : new ArtReply { Status = 404 };
            ms = new MediaServerArt(() => s, srv => srv == "emby" ? "made-up-emby-key" : null, f);
            a = ms.Find(wild);
            Ok(a != null && a.Source == "Emby" && Str(a.Poster) == "POSTER-E" && Str(a.Wide) == "WIDE-E" && !f.Urls.Any(x => x.Contains("old1")), "1.17 Emby: /emby, the 2026 film (not 2019's), its backdrop as the wide picture: " + string.Join(" ", f.Urls));
            // a reply with an odd id is never used in an address
            f.Answer = u => u.Contains("/Items?") ? Text("{\"Items\":[{\"Id\":\"../../x?y\",\"Name\":\"Wildwood\",\"ProductionYear\":2026}]}") : new ArtReply { Status = 404 };
            f.Urls.Clear(); Ok(ms.Find(wild) == null && f.Urls.Count == 1, "1.17 ...an id that isn't letters / digits is skipped");
            // Plex: /hubs/search with the token in a header; only /library/ picture paths
            s.MediaServer = "plex"; s.PlexUrl = "http://192.168.50.12:32400"; f = new FakeFetch();
            f.Answer = u =>
                u == "http://192.168.50.12:32400/hubs/search?query=The%20Gilded%20Age&limit=10" ? Text("<MediaContainer size=\"2\"><Hub type=\"show\"><Directory type=\"show\" title=\"The Gilded Age\" year=\"2022\" thumb=\"/library/metadata/77/thumb/1\" art=\"/library/metadata/77/art/1\"/></Hub><Hub type=\"movie\"><Video type=\"movie\" title=\"The Gilded Age\" year=\"1990\" thumb=\"/library/metadata/1/thumb/1\"/></Hub></MediaContainer>")
                : u == "http://192.168.50.12:32400/library/metadata/77/thumb/1" ? Bytes("POSTER-P") : u == "http://192.168.50.12:32400/library/metadata/77/art/1" ? Bytes("WIDE-P") : new ArtReply { Status = 404 };
            ms = new MediaServerArt(() => s, srv => srv == "plex" ? "made-up-plex-token" : null, f);
            a = ms.Find(gilded);
            Ok(a != null && a.Source == "Plex" && Str(a.Poster) == "POSTER-P" && Str(a.Wide) == "WIDE-P" && f.Heads.All(h => h["X-Plex-Token"] == "made-up-plex-token") && f.Urls.All(x => !x.Contains("made-up-plex-token")), "1.17 Plex: the show (not the film with the same name), thumb + art, the token in a header: " + string.Join(" ", f.Urls));
            f = new FakeFetch();
            f.Answer = u => u.Contains("/hubs/search") ? new ArtReply { Status = 404 } : u == "http://192.168.50.12:32400/search?query=Wildwood" ? Text("<MediaContainer><Video type=\"movie\" title=\"Wildwood\" year=\"2026\" thumb=\"http://elsewhere.example/x.jpg\" art=\"/library/metadata/9/art/2\"/></MediaContainer>")
                : u == "http://192.168.50.12:32400/library/metadata/9/art/2" ? Bytes("WIDE-P2") : new ArtReply { Status = 404 };
            ms = new MediaServerArt(() => s, srv => "made-up-plex-token", f);
            a = ms.Find(wild);
            Ok(a != null && a.Poster == null && Str(a.Wide) == "WIDE-P2" && !f.Urls.Any(x => x.Contains("elsewhere")), "1.17 Plex: an older server's /search; a picture address outside /library/ is never fetched: " + string.Join(" ", f.Urls));
            // not set up: nothing asked
            f = new FakeFetch(); ms = new MediaServerArt(() => s, srv => null, f);
            Ok(!ms.Ready && ms.Find(wild) == null && f.Urls.Count == 0, "1.17 no saved key: the media server isn't asked");
            s.MediaServer = "none"; ms = new MediaServerArt(() => s, srv => "k", f);
            Ok(!ms.Ready && f.Urls.Count == 0, "1.17 no media server picked: not asked");
        }

        // ---------------- 2. online (fakes: hand-written TVMaze and Wikipedia replies)
        static void V117Online()
        {
            var s = new TorSettings(); s.Fix(); bool vpn = true;
            var gilded = ReleaseName.Of("The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv");
            var wild = ReleaseName.Of("Wildwood (2026) [1080p] [WEBRip] [5.1] [YTS.GG - YTS.BZ]");
            var f = new FakeFetch();
            f.Answer = u =>
                u == "https://api.tvmaze.com/singlesearch/shows?q=The%20Gilded%20Age" ? Text("{\"id\":4242,\"name\":\"The Gilded Age\",\"premiered\":\"2022-01-24\",\"image\":{\"medium\":\"https://static.tvmaze.example/medium_portrait/1.jpg\",\"original\":\"https://static.tvmaze.example/original/1.jpg\"}}")
                : u == "https://api.tvmaze.com/shows/4242/images" ? Text("[{\"id\":1,\"type\":\"poster\",\"main\":true,\"resolutions\":{\"original\":{\"url\":\"https://static.tvmaze.example/p.jpg\"}}},{\"id\":2,\"type\":\"background\",\"main\":true,\"resolutions\":{\"original\":{\"url\":\"https://static.tvmaze.example/bg.jpg\"},\"medium\":{\"url\":\"https://static.tvmaze.example/bg-m.jpg\"}}}]")
                : u == "https://static.tvmaze.example/medium_portrait/1.jpg" ? Bytes("POSTER-T") : u == "https://static.tvmaze.example/bg-m.jpg" ? Bytes("WIDE-T")
                : u == "https://en.wikipedia.org/api/rest_v1/page/summary/Wildwood_(2026_film)" ? new ArtReply { Status = 404 }
                : u == "https://en.wikipedia.org/api/rest_v1/page/summary/Wildwood_(film)" ? Text("{\"type\":\"standard\",\"title\":\"Wildwood (film)\",\"description\":\"2026 American film\",\"extract\":\"Wildwood is a made-up film.\",\"thumbnail\":{\"source\":\"https://upload.wikimedia.example/w.jpg\",\"width\":220},\"originalimage\":{\"source\":\"https://upload.wikimedia.example/w-big.jpg\"}}")
                : u == "https://upload.wikimedia.example/w.jpg" ? Bytes("POSTER-W") : new ArtReply { Status = 404 };
            var clock = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc); var slept = new List<int>();
            var on = new OnlineArt(() => s, () => vpn, f) { Now = () => clock, Sleep = ms => { slept.Add(ms); clock = clock.AddMilliseconds(ms); } };
            Ok(!on.Ready && on.Find(gilded) == null && f.Urls.Count == 0, "1.17 online look-ups are off by default: nothing sent");
            s.PicturesOnline = true;
            Ok(!on.Ready && on.Find(gilded) == null && f.Urls.Count == 0, "1.17 ...turned on but the note not agreed to: nothing sent");
            s.PicturesOnlineOk = true; vpn = false;
            Ok(!on.Ready && on.Find(gilded) == null && f.Urls.Count == 0, "1.17 ...no VPN: nothing sent");
            vpn = true;
            var a = on.Find(gilded);
            Ok(a != null && a.Source == "TVMaze" && Str(a.Poster) == "POSTER-T" && Str(a.Wide) == "WIDE-T", "1.17 TVMaze: singlesearch by title, the medium poster, the main background as the wide picture: " + string.Join(" ", on.Sent));
            Ok(on.Sent[0] == "https://api.tvmaze.com/singlesearch/shows?q=The%20Gilded%20Age", "1.17 ...what's sent: the clean title only (no quality, group, site or episode)");
            Ok(f.Heads.All(h => h["User-Agent"] == OnlineArt.UserAgent) && !OnlineArt.UserAgent.Contains(Environment.UserName) && !OnlineArt.UserAgent.Contains(Environment.MachineName) && OnlineArt.UserAgent.StartsWith("HallowTorrents/" + BuildInfo.Version + " "), "1.17 ...a plain user agent (the app and version, nothing about you): " + OnlineArt.UserAgent);
            Ok(slept.Count >= 2 && slept.All(x => x > 0 && x <= 1500), "1.17 ...at most one request every 1.5 s: waited " + string.Join(",", slept));
            f.Urls.Clear(); on.Sent.Clear();
            a = on.Find(wild);
            Ok(a != null && a.Source == "Wikipedia" && Str(a.Poster) == "POSTER-W" && a.Wide == null && on.Sent.Count == 3 && on.Sent[0].EndsWith("/Wildwood_(2026_film)") && on.Sent[1].EndsWith("/Wildwood_(film)"), "1.17 Wikipedia: '<Title> (<year> film)', then '<Title> (film)', its thumbnail: " + string.Join(" ", on.Sent));
            Ok(on.Sent.All(x => x.StartsWith("https://")) && !on.Sent.Any(x => x.Contains("1080p") || x.Contains("YTS") || x.Contains("WEBRip")), "1.17 ...https only; only the title and year");
            // not a film article (a disambiguation page, or about something else): skipped
            f.Answer = u => u.Contains("/page/summary/") ? Text(u.Contains("2026") ? "{\"type\":\"disambiguation\",\"description\":\"film\",\"thumbnail\":{\"source\":\"https://upload.wikimedia.example/d.jpg\"}}" : "{\"type\":\"standard\",\"description\":\"A town in New Jersey\",\"thumbnail\":{\"source\":\"https://upload.wikimedia.example/t.jpg\"}}") : Bytes("X");
            on.Sent.Clear();
            Ok(on.Find(wild) == null && on.Sent.Count == 3 && !on.Sent.Any(x => x.Contains("upload.wikimedia")), "1.17 ...a disambiguation page or an article that isn't about a film: no picture (1.17.1: the bare title is a third try)");
            // a show that premiered years off, or another name: not used
            f.Answer = u => u.Contains("singlesearch") ? Text("{\"id\":1,\"name\":\"The Gilded Age\",\"premiered\":\"1998-01-01\",\"image\":{\"medium\":\"https://static.tvmaze.example/x.jpg\"}}") : Bytes("X");
            var dated = ReleaseName.Of("The.Gilded.Age.2022.S04E03.1080p.WEB.x264");
            Ok(dated.Year == 2022 && on.Find(dated) == null, "1.17 TVMaze: a show premiered far from the name's year isn't used");
            f.Answer = u => u.Contains("singlesearch") ? Text("{\"id\":1,\"name\":\"The Gilded Cage\",\"image\":{\"medium\":\"https://static.tvmaze.example/x.jpg\"}}") : Bytes("X");
            Ok(on.Find(gilded) == null, "1.17 ...nor one with another name");
            // http picture addresses are refused
            f.Answer = u => u.Contains("singlesearch") ? Text("{\"id\":0,\"name\":\"The Gilded Age\",\"image\":{\"medium\":\"http://static.tvmaze.example/plain.jpg\"}}") : Bytes("X");
            on.Sent.Clear(); f.Urls.Clear();
            Ok(on.Find(gilded) == null && !f.Urls.Any(x => x.StartsWith("http:")), "1.17 an http:// picture address isn't fetched (https only)");
            // at most PerHour requests an hour
            var on2 = new OnlineArt(() => s, () => true, new FakeFetch()) { Now = () => clock, Sleep = ms => clock = clock.AddMilliseconds(ms), PerHour = 3 };
            for (int i = 0; i < 5; i++) on2.Find(ReleaseName.Of("Made Up Film " + i + " (2001) 1080p"));
            Ok(on2.Sent.Count == 3, "1.17 at most " + on2.PerHour + " requests an hour (here 3): " + on2.Sent.Count + " sent");
            clock = clock.AddHours(1.1); on2.Find(ReleaseName.Of("Made Up Film 9 (2001) 1080p"));
            Ok(on2.Sent.Count > 3, "1.17 ...and more after the hour");
        }

        // ---------------- the order: media server, online, the finished files; misses; resizing
        static void V117Order()
        {
            var dir = Path.Combine(Dir, "pics117"); var s = new TorSettings(); s.Fix();
            var p = new Pictures(dir, () => s) { Shrink = new FakeShrink() };
            var clock = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc); p.Now = () => clock; p.Cache.Now = () => clock;
            var server = new FakeSource { Name = "Jellyfin", Ready = true }; var online = new FakeSource { Name = "online", Ready = true };
            p.Server = server; p.Online = online;
            var g = ReleaseName.Of("The.Gilded.Age.S04E03.1080p.WEB.x264"); var key = Pictures.KeyOf(g);
            var folder = Path.Combine(Dir, "pics117-files"); Directory.CreateDirectory(folder); File.WriteAllText(Path.Combine(folder, "folder.jpg"), "LOCAL");
            Func<bool, Pictures.Want> want = done => new Pictures.Want { Key = key, R = g, Folders = () => new[] { folder }, Complete = done };
            server.F = r => new ArtFound { Poster = Encoding.ASCII.GetBytes("S"), Source = "Jellyfin" }; online.F = r => new ArtFound { Poster = Encoding.ASCII.GetBytes("O"), Source = "TVMaze" };
            s.PicturesOnline = true; s.PicturesOnlineOk = true;
            Ok(p.Lookup(want(true)) == "Jellyfin" && server.Calls == 1 && online.Calls == 0, "1.17 your media server first: found there, online isn't asked");
            var sh = (FakeShrink)p.Shrink;
            Ok(sh.Asked.Contains("300x450/0") && sh.Asked.Contains("120x180/30720") && Str(File.ReadAllBytes(p.Cache.PathOf(key, ""))) == "jpeg 300x450 of S" && p.Cache.Small(key).Length <= RemoteApi.MaxPosterBytes, "1.17 ...stored resized: poster 300 x 450, a small one for the phone (120 x 180, 30 KB at most)");
            p.Cache.Forget(key); server.F = r => null;
            Ok(p.Lookup(want(true)) == "TVMaze" && online.Calls == 1, "1.17 not on the media server: online (when on)");
            p.Cache.Forget(key); online.F = r => null;
            Ok(p.Lookup(want(true)) == "Folder" && Str(File.ReadAllBytes(p.Cache.PathOf(key, ""))) == "jpeg 300x450 of LOCAL", "1.17 nowhere else: the finished download's folder.jpg");
            p.Cache.Forget(key);
            Ok(p.Lookup(want(false)) == null && p.Cache.Find(key).Miss && !p.Cache.Find(key).LocalTried && p.Cache.PathOf(key, "") == null, "1.17 still downloading: the folder isn't looked at; a miss is kept");
            Ok(p.Cache.Find(key).RetryAt == clock.AddHours(24).ToString("s"), "1.17 ...asked again after a day: " + p.Cache.Find(key).RetryAt);
            online.Ready = false; p.Cache.Forget(key);
            p.Lookup(want(false)); Ok(p.Cache.Find(key).RetryAt == clock.AddHours(1).ToString("s"), "1.17 ...after an hour when online look-ups couldn't be asked (no VPN)");
            online.Ready = true; s.PicturesOnline = false; server.Calls = 0; online.Calls = 0; p.Cache.Forget(key);
            p.Lookup(want(false)); Ok(server.Calls == 1 && online.Calls == 0, "1.17 online off in Settings: never asked");
            s.PicturesServer = false; server.Calls = 0; p.Cache.Forget(key);
            p.Lookup(want(false)); Ok(server.Calls == 0, "1.17 media server off in Settings: not asked");
            s.PicturesServer = true; s.PicturesLocal = false; p.Cache.Forget(key);
            Ok(p.Lookup(want(true)) == null && !p.Cache.Find(key).LocalTried, "1.17 the files' own pictures off: the folder isn't read");
            s.PicturesLocal = true; s.PicturesOn = false; server.Calls = 0; p.Cache.Forget(key);
            Ok(p.Lookup(want(true)) == null && server.Calls == 0 && p.Cache.Find(key) == null, "1.17 Pictures off: nothing asked, nothing stored");
            s.PicturesOn = true;
            // your own picture: kept over look-ups and misses
            var own = Path.Combine(folder, "mine.png"); File.WriteAllText(own, "MINE");
            Ok(p.SetOwn(g, own) == null && p.Cache.Find(key).Manual && p.Cache.Find(key).Source == "You", "1.17 Change picture > a file of your own");
            p.Cache.Miss(key, clock.AddDays(1), true);
            Ok(!p.Cache.Find(key).Miss && p.Cache.Find(key).Manual, "1.17 ...a later miss doesn't replace it");
            Ok(p.SetOwn(g, Path.Combine(folder, "not-there.jpg")) != null && p.SetOwn(ReleaseName.Of("made-up-image.iso"), own) != null, "1.17 ...a missing file / a torrent without a picture slot: says so");
            p.Dispose();
        }

        // ---------------- the cache: 50 MB at most, least recently shown first, your own last
        static void V117Cache()
        {
            var dir = Path.Combine(Dir, "cache117");
            var clock = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
            var c = new PosterCache(dir, 1000) { Now = () => clock };
            Ok(new PosterCache(Path.Combine(Dir, "cache117-new")).MaxBytes == 50L * 1024 * 1024, "1.17 the cache holds 50 MB");
            Func<int, byte[]> b = n => new byte[n];
            for (int i = 0; i < 4; i++) { clock = clock.AddMinutes(5); c.Put("movie:film " + i + "|2000", "Jellyfin", b(200), b(100), null, i == 0); }
            Ok(c.TotalBytes <= 1000 && c.Find("movie:film 0|2000") != null && c.Find("movie:film 1|2000") == null && c.Find("movie:film 3|2000") != null, "1.17 over the limit: the least recently shown go first, your own last: " + string.Join(",", c.All().Select(e => e.Key)));
            clock = clock.AddMinutes(5); c.Touch("movie:film 2|2000"); clock = clock.AddMinutes(5);
            c.Put("movie:film 4|2000", "Jellyfin", b(300), null, null, false);
            Ok(c.Find("movie:film 2|2000") != null && c.Find("movie:film 3|2000") == null && c.TotalBytes <= 1000, "1.17 shown again: it stays, the next oldest goes: " + string.Join(",", c.All().Select(e => e.Key)));
            c.Put("movie:big|2000", "Jellyfin", b(1500), null, null, false);
            Ok(c.Find("movie:big|2000") != null, "1.17 the one just added is never the one dropped");
            var files = Directory.GetFiles(dir, "*.jpg").Select(Path.GetFileName).ToList();
            Ok(files.All(x => System.Text.RegularExpressions.Regex.IsMatch(x, "^[0-9a-f]{20}(-w|-s)?\\.jpg$")) && files.Count == c.All().Sum(e => (e.HasPoster ? 1 : 0) + (e.HasWide ? 1 : 0) + (e.HasSmall ? 1 : 0)), "1.17 files are named by a hash of the key (no titles on disk), none left over: " + files.Count);
            var again = new PosterCache(dir, 1000);
            Ok(again.All().Count == c.All().Count && again.PathOf("movie:big|2000", "") != null, "1.17 the cache's list is saved and read back");
            TorSettings.Frozen = true;   // (no index file written 5,100 times)
            try { for (int i = 0; i < 5100; i++) c.Miss("movie:miss " + i + "|1999", clock.AddDays(1), false); } finally { TorSettings.Frozen = false; }
            Ok(c.All().Count(e => e.Miss) == 5000, "1.17 misses: 5,000 at most");
            c.Clear();
            Ok(c.All().Count == 0 && Directory.GetFiles(dir, "*.jpg").Length == 0, "1.17 Clear pictures empties it");
            var bad = Path.Combine(Dir, "cache117-bad"); Directory.CreateDirectory(bad); File.WriteAllText(Path.Combine(bad, "index.json"), "{not json");
            Ok(new PosterCache(bad).All().Count == 0, "1.17 a broken cache list starts empty (no crash)");
        }

        // ---------------- the pipe: new fields (added only), poster <hash>, old and new Hallow Remotes
        static readonly string[] Pipe116Keys = { "hash", "name", "progress", "downBps", "upBps", "state", "status", "category", "size", "done", "eta", "seeds", "peers", "ratio", "paused", "complete", "flagged", "vpnLocked" };
        static void V117Pipe()
        {
            var root = Path.Combine(Dir, "core117"); Directory.CreateDirectory(root);
            var s = TestSettings(FreePort(), Path.Combine(root, "dl"));
            var core = new Core(Path.Combine(root, "core"), () => s);
            try
            {
                var views = Made117List();
                var l = RemoteApi.List(core, null, views); var list = ((List<object>)l["torrents"]).Cast<Dictionary<string, object>>().ToList();
                Ok(list.All(d => Pipe116Keys.All(d.ContainsKey)) && list.All(d => d["name"] is string), "1.17 list: every 1.16 field is still there, unchanged (an older Hallow Remote reads it as before)");
                var g = list.First(d => (string)d["hash"] == "g3");
                Ok((string)g["kind"] == "episode" && (string)g["kindLabel"] == "Show" && (string)g["title"] == "The Gilded Age" && (int)g["season"] == 4 && (int)g["episode"] == 3 && (string)g["episodeTitle"] == "Aint That Good News" && (string)g["line"] == "The Gilded Age · S4 E3 · Aint That Good News" && (string)g["groupKey"] == "show:the gilded age" && string.Join(",", ((List<object>)g["chips"]).Cast<string>()) == "1080p,x265" && g["year"] == null && (bool)g["poster"] == false, "1.17 list: kind, title, season, episode, episode title, line, chips, groupKey added: " + Family.Json(g));
                var w = list.First(d => (string)d["hash"] == "w1");
                Ok((string)w["kind"] == "movie" && (int)w["year"] == 2026 && w["groupKey"] == null && w["season"] == null && (string)w["line"] == "Wildwood (2026)", "1.17 list: a film - its year, no groupKey");
                var u = list.First(d => (string)d["hash"] == "u1");
                Ok((string)u["kind"] == "other" && (string)u["kindLabel"] == "Other" && ((List<object>)u["chips"]).Count == 0, "1.17 list: an ISO is other");
                var json = Family.Json(l);
                Ok(json.Contains("\"name\":\"The.Gilded.Age.S04E03") && json.Contains("\"line\":\"The Gilded Age · S4 E3 · Aint That Good News\""), "1.17 ...the raw name stays in 'name'; the clean one is 'line'");
                // poster <hash>: torrents added for real (made-up .torrent files), a cache with a small poster for one show
                var gt = MadeUpTorrent(root, "The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta", 2).Result;
                var it = MadeUpTorrent(root, "made-up-linux-image", 2).Result;
                RemoteApi.Pipe("add-file", Convert.ToBase64String(gt.Item1), core, null); RemoteApi.Pipe("add-file", Convert.ToBase64String(it.Item1), core, null);
                Ok(RemoteApi.Pipe("poster", "", core, null).StartsWith("error usage") && RemoteApi.Pipe("poster", "ffffffffffff", core, null).StartsWith("error"), "1.17 poster: usage without a hash; an unknown hash is an error");
                var r = RemoteApi.Pipe("poster", gt.Item2.Substring(0, 12), core, null);
                Ok(r == "ok {\"hash\":\"" + gt.Item2 + "\",\"poster\":false}", "1.17 poster: no picture service (pictures not set up): poster false: " + r);
                var pics = new Pictures(Path.Combine(root, "posters"), () => s); core.Pictures = pics;
                Ok(RemoteApi.Pipe("poster", gt.Item2, core, null) == "ok {\"hash\":\"" + gt.Item2 + "\",\"poster\":false}", "1.17 poster: nothing in the cache yet: poster false");
                var small = Enumerable.Range(0, 5000).Select(i => (byte)(i % 251)).ToArray();
                pics.Cache.Put("show:the gilded age", "Jellyfin", new byte[9000], null, small, false);
                r = RemoteApi.Pipe("poster", gt.Item2, core, null); var j = J(r);
                Ok((bool)j["poster"] && (string)j["type"] == "image/jpeg" && (int)j["bytes"] == 5000 && Convert.FromBase64String((string)j["jpeg"]).SequenceEqual(small) && (string)j["posterKey"] == PosterCache.IdOf("show:the gilded age"), "1.17 poster: the small JPEG from the cache, base64, with its key: " + (r.Length > 120 ? r.Substring(0, 120) : r));
                Ok(!r.Contains("the gilded age") && !r.Contains("Jellyfin"), "1.17 ...the key is a hash (no title in it), no source named");
                Ok(J(RemoteApi.Pipe("poster", it.Item2, core, null))["poster"].Equals(false), "1.17 poster: a torrent that isn't a film or show: poster false");
                var lr = J(RemoteApi.Pipe("list", "", core, null)); var row = ((ArrayList)lr["torrents"]).Cast<Dictionary<string, object>>().First(d => (string)d["hash"] == gt.Item2);
                Ok((bool)row["poster"] && (string)row["posterKey"] == PosterCache.IdOf("show:the gilded age"), "1.17 list says which torrents have a poster waiting (and its key, the same for every episode)");
                var dt = J(RemoteApi.Pipe("details", gt.Item2, core, null));
                Ok((string)dt["kind"] == "episode" && (string)dt["title"] == "The Gilded Age" && dt.ContainsKey("files") && dt.ContainsKey("folder"), "1.17 details: the same fields added (1.16's still there)");
                pics.Cache.Put("show:the gilded age", "Jellyfin", new byte[9000], null, new byte[RemoteApi.MaxPosterBytes + 1], false);
                Ok(J(RemoteApi.Pipe("poster", gt.Item2, core, null))["poster"].Equals(false), "1.17 poster: never more than 30 KB");
                pics.Cache.Put("show:the gilded age", "Jellyfin", new byte[9000], null, small, false);
                s.PicturesOn = false;
                Ok(J(RemoteApi.Pipe("poster", gt.Item2, core, null))["poster"].Equals(false) && !(bool)((ArrayList)J(RemoteApi.Pipe("list", "", core, null))["torrents"]).Cast<Dictionary<string, object>>().First(d => (string)d["hash"] == gt.Item2)["poster"], "1.17 Pictures off: no posters for the phone either");
                s.PicturesOn = true; pics.Dispose();
            }
            finally { core.Dispose(); }
        }

        // ---------------- the window's pure parts
        static void V117Ui()
        {
            Ok(MainWindow.ExpandKey(Key.F11, ModifierKeys.None, "transfers") && MainWindow.ExpandKey(Key.E, ModifierKeys.Control, "transfers"), "1.17 F11 and Ctrl+E expand the list on Transfers");
            Ok(!MainWindow.ExpandKey(Key.F11, ModifierKeys.None, "settings") && !MainWindow.ExpandKey(Key.E, ModifierKeys.None, "transfers") && !MainWindow.ExpandKey(Key.E, ModifierKeys.Control | ModifierKeys.Shift, "transfers") && !MainWindow.ExpandKey(Key.F11, ModifierKeys.Alt, "transfers"), "1.17 ...not on other pages, not E alone, not with Shift / Alt");
            Ok(MainWindow.RowHeight("compact") == 38 && MainWindow.RowHeight("comfortable") > 38 && MainWindow.RowHeight("large") > MainWindow.RowHeight("comfortable") && MainWindow.ChildHeight("large") < MainWindow.RowHeight("large"), "1.17 three row heights; an episode under its show is lower");
            Ok(MainWindow.ColsFor("compact").Length == 10 && MainWindow.ColsFor("compact")[0] == 34 && MainWindow.ColsFor("large")[0] > MainWindow.ColsFor("comfortable")[0], "1.17 Compact keeps 1.16's ten columns; Large has the widest picture column");
            Ok(MainWindow.RowHost.KindColors("Movie")[0] == "Lilac" && MainWindow.RowHost.KindColors("Show")[0] == "Green" && MainWindow.RowHost.KindColors("Pack")[0] == "Amber" && MainWindow.RowHost.KindColors("Other")[0] == "Muted", "1.17 kind chips: Movie lilac, Show green, Pack amber, Other muted");
            // the headless copy still has no window parts
            var bin = Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location));
            var refs = Assembly.ReflectionOnlyLoadFrom(Path.Combine(bin, "HallowTorrentsHeadless.exe")).GetReferencedAssemblies().Select(x => x.Name).ToList();
            Ok(!refs.Any(x => x == "PresentationFramework" || x == "PresentationCore" || x == "WindowsBase" || x == "System.Drawing" || x == "System.Windows.Forms"), "1.17 the headless exe references no WPF / WinForms / System.Drawing: " + string.Join(",", refs));
            foreach (var exe in new[] { "HallowTorrents.exe", "HallowTorrentsHeadless.exe" })
            {
                var fv = FileVersionInfo.GetVersionInfo(Path.Combine(bin, exe));
                Ok(fv.FileVersion == BuildInfo.FileVersion && fv.FileVersion == string.Join(".", (BuildInfo.Version + ".0.0.0").Split('.').Take(4)) && fv.ProductVersion == BuildInfo.FileVersion, "1.17 " + exe + " file version " + fv.FileVersion);
            }
        }

        // ---------------- a windowed and a headless test copy: start with a 1.16 settings file, the new list fields and poster over the pipe
        static void AppCopy117()
        {
            var bin = Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location));
            var exe = Path.Combine(bin, "HallowTorrents.exe"); var hexe = Path.Combine(bin, "HallowTorrentsHeadless.exe");
            var made = Path.Combine(Dir, "made117"); Directory.CreateDirectory(made);
            var t = MadeUpTorrent(made, "The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta", 2).Result;
            var t2 = MadeUpTorrent(made, "Wildwood.2026.1080p.WEBRip.x264", 2).Result;
            var small = Enumerable.Range(0, 3000).Select(i => (byte)(i * 7 % 256)).ToArray();
            foreach (var headless in new[] { false, true })
            {
                var label = headless ? "1.17 headless copy" : "1.17 app copy";
                var dir = Path.Combine(Dir, headless ? "headless117" : "app117"); Directory.CreateDirectory(dir);
                var save = Path.Combine(dir, "made-up downloads"); Directory.CreateDirectory(save);
                // a 1.16 settings file: every field 1.16 wrote, none of 1.17's (the DataContract lesson: it must load)
                var d = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(Settings116Json());
                d["SaveFolder"] = save; d["Dht"] = false; d["Pex"] = false; d["Lpd"] = false; d["AddPublicTrackers"] = false; d["VpnAuto"] = false; d["Port"] = FreePort();
                File.WriteAllText(Path.Combine(dir, "settings.json"), new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(d));
                File.WriteAllText(Path.Combine(dir, "fake-adapters.txt"), "eth|Ethernet|Realtek PCIe GbE|up|192.168.50.20|\n");
                WriteVpn19(dir, false, null, false, false);
                new PosterCache(Path.Combine(dir, "posters")).Put("show:the gilded age", "Jellyfin", new byte[4000], null, small, false);
                var psi = headless ? new ProcessStartInfo(hexe) : new ProcessStartInfo(exe, "--tray"); psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.EnvironmentVariables["HALLOW_TORRENTS_TESTDIR"] = dir; psi.EnvironmentVariables["HALLOW_TORRENTS_FAKE"] = "1"; psi.EnvironmentVariables["HALLOW_TORRENTS_LOOPBACK_PUBLIC"] = "1";
                if (!headless) psi.EnvironmentVariables["HALLOW_TORRENTS_HEADLESS"] = "1";
                var app = Process.Start(psi);
                try
                {
                    string r = null; for (int i = 0; i < 60 && (r == null || !r.StartsWith("ok")); i++) { Thread.Sleep(250); r = Cmd(exe, dir, "ping"); }
                    Ok(r != null && r.Contains("\"version\":\"" + BuildInfo.Version + "\""), label + ": starts with 1.16 settings, ping " + r);
                    PipeLine(dir, "add-file " + Convert.ToBase64String(t.Item1), 10000); PipeLine(dir, "add-file " + Convert.ToBase64String(t2.Item1), 10000);
                    r = PipeLine(dir, "list", 10000); var l = ((ArrayList)J(r)["torrents"]).Cast<Dictionary<string, object>>().ToList();
                    var g = l.FirstOrDefault(x => (string)x["hash"] == t.Item2); var w = l.FirstOrDefault(x => (string)x["hash"] == t2.Item2);
                    Ok(g != null && (string)g["line"] == "The Gilded Age · S4 E3 · Aint That Good News" && (string)g["kind"] == "episode" && (bool)g["poster"] && Pipe116Keys.All(g.ContainsKey), label + ": list has the clean line, kind and the poster flag (and every 1.16 field)");
                    Ok(w != null && (string)w["line"] == "Wildwood (2026)" && (int)w["year"] == 2026 && !(bool)w["poster"], label + ": a film without a picture: poster false");
                    var pj = J(PipeLine(dir, "poster " + t.Item2, 10000));
                    Ok(pj.ContainsKey("jpeg") && Convert.FromBase64String((string)pj["jpeg"]).SequenceEqual(small), label + ": poster <hash> returns the cached small picture");
                    string sj = File.ReadAllText(Path.Combine(dir, "settings.json"));
                    Ok(!sj.Contains("\"PicturesOnline\":true"), label + ": online look-ups stay off");
                }
                finally { try { if (!app.HasExited) { Cmd(exe, dir, "quit"); if (!app.WaitForExit(8000)) app.Kill(); } } catch { } }
            }
        }
    }
}
