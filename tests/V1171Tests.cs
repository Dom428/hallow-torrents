// Hallow Torrents 1.17.1 tests: whether anything can find a poster (and why not), the "Posters need a source." strip's states, why a
// miss is a miss and which misses are dropped when a source changes (the rows on screen looked up first), Wikipedia's three pages
// and what counts as a film article (FAKE replies - nothing goes on the network), a collection's first title, the placeholder tile's
// colours, the collection line, and settings / picture caches from 1.17 loading.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        static void V1171Unit()
        {
            ReleaseName.MaxYear = 2027;
            V1171Sources(); V1171Misses(); V1171Retry(); V1171Wikipedia(); V1171Collection(); V1171Tile(); V1171Settings();
        }

        // the user's case: pictures on (server + files), online off, a media server picked but no address saved
        static TorSettings NoSourceSettings()
        {
            var s = new TorSettings(); s.Fix();
            s.PicturesOn = true; s.PicturesServer = true; s.PicturesLocal = true; s.PicturesOnline = false; s.PicturesOnlineOk = false;
            s.MediaServer = "emby"; s.EmbyUrl = null; s.JellyfinUrl = null; s.PlexUrl = null;
            return s;
        }

        // ---------------- can anything find a poster?
        static void V1171Sources()
        {
            var s = NoSourceSettings();
            Ok(!PicSources.ServerUsable(s, true) && !PicSources.OnlineUsable(s) && !PicSources.Any(s, true), "1.17.1 no address saved and online off: no source (even with a key saved)");
            var why = PicSources.Reason(s, false);
            Ok(why != null && why.StartsWith("No Emby address is saved and online look-ups are off") && why.Contains("initials") && why.Contains("poster.jpg"), "1.17.1 ...the reason in plain words: " + why);
            Ok(PicSources.Strip(s, false, "comfortable") == "show" && PicSources.Strip(s, false, "large") == "show", "1.17.1 ...the strip shows (Comfortable and Large)");
            Ok(PicSources.Strip(s, false, "compact") == "compact", "1.17.1 ...not in Compact (no pictures there)");
            s.PicturesHintDismissed = true;
            Ok(PicSources.Strip(s, false, "comfortable") == "dismissed" && PicSources.Reason(s, false) != null, "1.17.1 Not now: the strip stays hidden, Settings > Pictures still says why");
            s.PicturesHintDismissed = false;
            s.PicturesOnline = true;
            Ok(!PicSources.Any(s, false) && PicSources.Reason(s, false).Contains("online look-ups are waiting for your OK"), "1.17.1 online on but the note not agreed to: still no source");
            s.PicturesOnlineOk = true;
            Ok(PicSources.Any(s, false) && PicSources.Reason(s, false) == null && PicSources.Strip(s, false, "comfortable") == "ok", "1.17.1 online on and agreed to: a source (the strip hides; the VPN being off doesn't bring it back)");
            s = NoSourceSettings(); s.EmbyUrl = "http://192.168.50.11:8096";
            Ok(!PicSources.Any(s, false) && PicSources.Reason(s, false).StartsWith("No Emby API key is saved"), "1.17.1 an address but no key: " + PicSources.Reason(s, false));
            Ok(PicSources.Any(s, true) && PicSources.Strip(s, true, "large") == "ok", "1.17.1 an address and a key: the media server is a source");
            s.PicturesServer = false;
            Ok(!PicSources.Any(s, true) && PicSources.Reason(s, true).StartsWith("Your media server is turned off for pictures"), "1.17.1 media server switched off for pictures: not a source");
            s = NoSourceSettings(); s.MediaServer = "plex"; s.PlexUrl = "http://192.168.50.12:32400";
            Ok(PicSources.Reason(s, false).StartsWith("No Plex token is saved"), "1.17.1 Plex: 'token', not 'API key'");
            s.MediaServer = "none";
            Ok(!PicSources.ServerUsable(s, true) && PicSources.Reason(s, true).StartsWith("No media server is picked"), "1.17.1 None picked: not a source");
            s = NoSourceSettings(); s.PicturesLocal = false;
            Ok(!PicSources.Reason(s, false).Contains("poster.jpg"), "1.17.1 the files' own pictures off: not mentioned");
            s.PicturesOn = false;
            Ok(PicSources.Strip(s, false, "comfortable") == "off" && PicSources.Reason(s, false) == null, "1.17.1 pictures off: no strip, no reason");
        }

        // ---------------- why a miss is a miss
        static void V1171Misses()
        {
            Ok(PicWhy.Of(true, false) == PicWhy.NotFound && PicWhy.Of(false, false) == PicWhy.NoSource && PicWhy.Of(false, true) == PicWhy.Couldnt && PicWhy.Of(true, true) == PicWhy.Couldnt, "1.17.1 a miss's reason: asked = not found; nothing asked = no source; couldn't ask one = couldn't");
            var dir = Path.Combine(Dir, "pics1171"); var s = NoSourceSettings();
            var p = new Pictures(dir, () => s) { Shrink = new FakeShrink(), NoWorker = true };
            var clock = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc); p.Now = () => clock; p.Cache.Now = () => clock;
            var server = new FakeSource { Name = "Emby", Ready = false }; var online = new FakeSource { Name = "online", Ready = false };
            p.Server = server; p.Online = online;
            var g = ReleaseName.Of("The.Gilded.Age.S04E03.1080p.WEB.x264"); var key = Pictures.KeyOf(g);
            Func<Pictures.Want> want = () => new Pictures.Want { Key = key, R = g, Complete = false };
            p.Lookup(want()); var e = p.Cache.Find(key);
            Ok(e.Miss && e.Why == PicWhy.NoSource && e.RetryAt == clock.AddHours(24).ToString("s") && server.Calls == 0 && online.Calls == 0, "1.17.1 nothing could be asked (no address, online off): a 'no source' miss, nobody asked");
            server.Ready = true; p.Cache.Forget(key);
            p.Lookup(want()); e = p.Cache.Find(key);
            Ok(e.Why == PicWhy.NotFound && e.RetryAt == clock.AddHours(24).ToString("s") && server.Calls == 1, "1.17.1 the media server asked, nothing there: 'not found', a day");
            s.PicturesOnline = true; s.PicturesOnlineOk = true; p.Cache.Forget(key);
            p.Lookup(want()); e = p.Cache.Find(key);
            Ok(e.Why == PicWhy.Couldnt && e.RetryAt == clock.AddHours(1).ToString("s"), "1.17.1 online on but the VPN off: 'couldn't', an hour");
            online.Ready = true; online.F = r => { throw new Exception("made-up network error"); }; p.Cache.Forget(key);
            p.Lookup(want()); e = p.Cache.Find(key);
            Ok(e.Why == PicWhy.Couldnt, "1.17.1 a source that failed: 'couldn't'");
            online.F = r => null; p.Cache.Forget(key);
            p.Lookup(want()); e = p.Cache.Find(key);
            Ok(e.Why == PicWhy.NotFound && online.Calls == 2, "1.17.1 both asked, nothing found: 'not found'");
            var again = new PosterCache(dir);
            Ok(again.Find(key).Why == PicWhy.NotFound, "1.17.1 the reason is saved with the cache");
            p.Dispose();
            // a 1.17 cache (misses without a reason) still loads
            var old = Path.Combine(Dir, "pics1171-old"); Directory.CreateDirectory(old);
            File.WriteAllText(Path.Combine(old, "index.json"), "{\"Items\":[{\"Key\":\"movie:wildwood|2026\",\"Id\":\"" + PosterCache.IdOf("movie:wildwood|2026") + "\",\"Miss\":true,\"RetryAt\":\"2026-12-08T12:00:00\",\"LocalTried\":false,\"Used\":1,\"Bytes\":0,\"HasPoster\":false,\"HasWide\":false,\"HasSmall\":false,\"Manual\":false,\"SmallW\":0,\"SmallH\":0,\"Source\":null}]}");
            var oc = new PosterCache(old);
            Ok(oc.All().Count == 1 && oc.Find("movie:wildwood|2026").Miss && oc.Find("movie:wildwood|2026").Why == null, "1.17.1 a 1.17 cache loads (its misses have no reason)");
            Ok(oc.ClearWaiting().SequenceEqual(new[] { "movie:wildwood|2026" }) && oc.All().Count == 0, "1.17.1 ...and they're looked at again when a source changes (they were made before anything could be asked)");
        }

        // ---------------- a source changed: the "couldn't ask" misses go, the rows on screen first
        static void V1171Retry()
        {
            var dir = Path.Combine(Dir, "pics1171-retry"); var s = NoSourceSettings(); s.PicturesOnline = true; s.PicturesOnlineOk = true;
            var p = new Pictures(dir, () => s) { Shrink = new FakeShrink(), NoWorker = true };
            var clock = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc); p.Now = () => clock; p.Cache.Now = () => clock;
            Func<string, ReleaseInfo> rel = n => ReleaseName.Of(n);
            var a = rel("Film Alpha (2001) 1080p"); var b = rel("Film Bravo (2002) 1080p"); var cc = rel("Film Charlie (2003) 1080p");
            var d = rel("Film Delta (2004) 1080p"); var e = rel("Film Echo (2005) 1080p"); var f = rel("Film Foxtrot (2006) 1080p");
            p.Cache.Miss(Pictures.KeyOf(a), clock.AddHours(24), false, PicWhy.NoSource);
            p.Cache.Miss(Pictures.KeyOf(b), clock.AddHours(1), false, PicWhy.Couldnt);
            p.Cache.Miss(Pictures.KeyOf(cc), clock.AddHours(24), false, PicWhy.NotFound);
            p.Cache.Miss(Pictures.KeyOf(d), clock.AddHours(24), false, null);   // from 1.17
            p.Cache.Put(Pictures.KeyOf(e), "Emby", new byte[10], null, null, false);
            p.Ask(f, null, false);   // already waiting before the change
            Ok(p.PendingKeys.SequenceEqual(new[] { Pictures.KeyOf(f) }), "1.17.1 (a row already waiting to be looked up)");
            p.Ask(a, null, false); p.Ask(cc, null, false);
            Ok(p.PendingKeys.Count == 1, "1.17.1 misses not due yet aren't asked again on their own");
            Func<ReleaseInfo, Pictures.Want> w = r => new Pictures.Want { R = r };
            var dropped = p.SourceChanged(new[] { w(d), w(cc), w(e), w(a), w(b), w(a) });
            Ok(dropped == 3 && p.Cache.Find(Pictures.KeyOf(a)) == null && p.Cache.Find(Pictures.KeyOf(b)) == null && p.Cache.Find(Pictures.KeyOf(d)) == null, "1.17.1 a source changed: the 'no source', 'couldn't' and 1.17 misses are dropped (" + dropped + ")");
            Ok(p.Cache.Find(Pictures.KeyOf(cc)).Miss && p.Cache.Find(Pictures.KeyOf(cc)).Why == PicWhy.NotFound && p.Cache.Find(Pictures.KeyOf(e)) != null && !p.Cache.Find(Pictures.KeyOf(e)).Miss, "1.17.1 ...a real 'not found' keeps its day; pictures stay");
            var order = p.PendingKeys;
            Ok(order.SequenceEqual(new[] { Pictures.KeyOf(d), Pictures.KeyOf(a), Pictures.KeyOf(b), Pictures.KeyOf(f) }), "1.17.1 ...the visible rows go first, in their order (not 'not found', not the ones with a picture, no doubles), then what was waiting: " + string.Join(", ", order));
            Ok(p.SourceChanged(null) == 0 && p.PendingKeys.Count == 4, "1.17.1 ...nothing on screen: only the misses are dropped");
            s.PicturesOn = false;
            p.SourceChanged(new[] { w(rel("Film Golf (2007) 1080p")) }); Ok(p.PendingKeys.Count == 4, "1.17.1 pictures off: nothing new is asked");
            p.Dispose();
        }

        // ---------------- Wikipedia: three pages, a film article only (fakes)
        static void V1171Wikipedia()
        {
            var wild = ReleaseName.Of("Wildwood (2026) [1080p] [WEBRip] [5.1] [YTS.GG - YTS.BZ]");
            Ok(OnlineArt.FilmPages(wild).SequenceEqual(new[] { "Wildwood (2026 film)", "Wildwood (film)", "Wildwood" }), "1.17.1 Wikipedia pages: '<Title> (<year> film)', '<Title> (film)', '<Title>': " + string.Join(" | ", OnlineArt.FilmPages(wild)));
            var noYear = new ReleaseInfo { Kind = "movie", Title = "Made Up Film" };
            Ok(OnlineArt.FilmPages(noYear).SequenceEqual(new[] { "Made Up Film (film)", "Made Up Film" }), "1.17.1 ...without a year: '(film)', then the title");
            Func<string, Dictionary<string, object>> J0 = t => ArtMatch.Json(t);
            Ok(OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"2026 American drama film\"}"), 2026), "1.17.1 a page described as a film: used");
            Ok(OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"Animated TV movie\"}"), 0), "1.17.1 ...or as a movie");
            Ok(OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"2026 thriller directed by A. Person\"}"), 2026), "1.17.1 ...or with the film's year");
            Ok(!OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"2019 thriller directed by A. Person\"}"), 2026) && !OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"Borough in New Jersey, 20260 people\"}"), 2026), "1.17.1 another year, or the year inside a bigger number: not used");
            Ok(!OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"Borough in New Jersey\",\"extract\":\"Wildwood was the setting of a film.\"}"), 2026), "1.17.1 a place (the film only in the text, not the description): not used");
            Ok(!OnlineArt.FilmPageOk(J0("{\"type\":\"disambiguation\",\"description\":\"film\"}"), 2026) && !OnlineArt.FilmPageOk(null, 2026), "1.17.1 a disambiguation page / nothing: not used");
            Ok(OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"extract\":\"Wildwood is a 2026 film by A. Person. It was shot in made-up places.\"}"), 2026), "1.17.1 no description: the extract's first sentence stands in");
            Ok(!OnlineArt.FilmPageOk(J0("{\"type\":\"standard\",\"description\":\"British filmmaker\"}"), 0), "1.17.1 'filmmaker' isn't 'film'");
            // the bare title found it
            var s = new TorSettings(); s.Fix(); s.PicturesOnline = true; s.PicturesOnlineOk = true;
            var f = new FakeFetch();
            f.Answer = u => u.EndsWith("/Wildwood") ? Text("{\"type\":\"standard\",\"title\":\"Wildwood\",\"description\":\"2026 thriller directed by A. Person\",\"thumbnail\":{\"source\":\"https://upload.wikimedia.example/bare.jpg\"}}")
                : u == "https://upload.wikimedia.example/bare.jpg" ? Bytes("POSTER-BARE") : new ArtReply { Status = 404 };
            var clock = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
            var on = new OnlineArt(() => s, () => true, f) { Now = () => clock, Sleep = ms => clock = clock.AddMilliseconds(ms) };
            var a = on.Find(wild);
            Ok(a != null && a.Source == "Wikipedia" && Str(a.Poster) == "POSTER-BARE" && on.Sent.Count == 4 && on.Sent[0].EndsWith("/Wildwood_(2026_film)") && on.Sent[1].EndsWith("/Wildwood_(film)") && on.Sent[2].EndsWith("/Wildwood"), "1.17.1 Wikipedia: not at '(2026 film)' or '(film)', found at 'Wildwood' (its description has the year): " + string.Join(" ", on.Sent));
            Ok(on.Sent.All(x => x.StartsWith("https://")) && f.Heads.All(h => h["User-Agent"] == OnlineArt.UserAgent), "1.17.1 ...https only, the plain user agent");
            f.Answer = u => u.Contains("/page/summary/") ? Text("{\"type\":\"standard\",\"description\":\"Borough in New Jersey\",\"thumbnail\":{\"source\":\"https://upload.wikimedia.example/town.jpg\"}}") : Bytes("X");
            on.Sent.Clear();
            Ok(on.Find(wild) == null && on.Sent.Count == 3 && !on.Sent.Any(x => x.Contains("upload.wikimedia")), "1.17.1 ...three pages about a town: no picture fetched");
            var off = new OnlineArt(() => s, () => false, f);
            Ok(off.Find(wild) == null && off.Sent.Count == 0, "1.17.1 ...no VPN: nothing sent");
        }

        // ---------------- a collection: its first title's picture; two titles in the list, all in the tooltip
        static void V1171Collection()
        {
            var raw = "Yogi's First Christmas 1980 A Scooby-Doo Christmas 2002 A Flintstones Christmas Carol 1994 DVDRip x264";
            var r = ReleaseName.Of(raw);
            var x = Pictures.ArtInfo(r);
            Ok(r.Kind == "collection" && x.Kind == "movie" && x.Title == "Yogi's First Christmas" && x.Year == 1980, "1.17.1 a collection is looked up as its first film: " + x.Title + " (" + x.Year + ")");
            var single = ReleaseName.Of("Wildwood (2026) 1080p"); var named = ReleaseName.Of("The Made Up Trilogy 1080p BluRay x264");
            Ok(Pictures.ArtInfo(single) == single && Pictures.ArtInfo(named) == named, "1.17.1 ...a film, or a collection known by its name: asked as it is");
            var dir = Path.Combine(Dir, "pics1171-coll"); var s = new TorSettings(); s.Fix(); s.PicturesOnline = true; s.PicturesOnlineOk = true;
            var p = new Pictures(dir, () => s) { Shrink = new FakeShrink(), NoWorker = true };
            ReleaseInfo asked = null; var server = new FakeSource { Name = "Emby", Ready = true, F = q => { asked = q; return null; } };
            var f = new FakeFetch(); f.Answer = u => u.Contains("First_Christmas_(1980_film)") ? Text("{\"type\":\"standard\",\"description\":\"1980 animated television film\",\"thumbnail\":{\"source\":\"https://upload.wikimedia.example/yogi.jpg\"}}") : u.EndsWith("yogi.jpg") ? Bytes("YOGI") : new ArtReply { Status = 404 };
            var on = new OnlineArt(() => s, () => true, f) { Sleep = ms => { } };
            p.Server = server; p.Online = on;
            var src = p.Lookup(new Pictures.Want { Key = Pictures.KeyOf(r), R = r });
            Ok(asked != null && asked.Title == "Yogi's First Christmas" && asked.Kind == "movie", "1.17.1 ...your media server is asked for the first title, as a film");
            Ok(src == "Wikipedia" && on.Sent[0].Contains("First_Christmas_(1980_film)") && !on.Sent.Any(x2 => x2.Contains("Scooby") || x2.Contains("Flintstones")), "1.17.1 ...Wikipedia for the first title's '(1980 film)': " + string.Join(" ", on.Sent));
            Ok(p.Cache.PathOf(Pictures.KeyOf(r), "") != null && Pictures.KeyOf(r) == "movie:yogis first christmas|1980", "1.17.1 ...kept under the collection's row: " + Pictures.KeyOf(r));
            p.Dispose();
            var line = ListText.Line(r);
            Ok(line == "Yogi's First Christmas (1980) · A Scooby-Doo Christmas (2002) · +1 more", "1.17.1 the list shows two titles, then '+N more': " + line);
            var tip = ListText.Tip(r, raw);
            Ok(tip.Contains("Yogi's First Christmas (1980)\nA Scooby-Doo Christmas (2002)\nA Flintstones Christmas Carol (1994)") && tip.EndsWith(raw), "1.17.1 ...every title in the tooltip, then the raw name");
            var two = ReleaseName.Of("Made Up Film 1999 Another Made Up Film 2001 1080p BluRay x264");
            Ok(two.Kind != "collection" || ListText.Line(two) == two.Line, "1.17.1 two titles: shown as they are: " + ListText.Line(two));
            Ok(ListText.Line(single) == "Wildwood (2026)" && ListText.Tip(single, "raw") == "raw" && ListText.Line(ReleaseName.Of("made-up-image.iso")) == "made-up-image.iso", "1.17.1 a film / an ISO: the same line as 1.17");
        }

        // ---------------- the placeholder tile's colours
        static void V1171Tile()
        {
            var a = TileTint.Colors("The Gilded Age"); var a2 = TileTint.Colors("the gilded age"); var b = TileTint.Colors("Wildwood");
            Ok(a[0].SequenceEqual(a2[0]) && a[1].SequenceEqual(a2[1]) && TileTint.Hue("The Gilded Age") == TileTint.Hue("The.Gilded.Age"), "1.17.1 the tile's tint comes from the title: the same title, the same colour");
            var hues = new[] { "The Gilded Age", "Wildwood", "Night Sky", "Paper Lanterns", "Yogi's First Christmas", "Field Recordings", "Sintel", "Big Buck Bunny" }.Select(TileTint.Hue).Distinct().Count();
            Ok(hues >= 6 && !a[0].SequenceEqual(b[0]), "1.17.1 ...different titles, different tints (" + hues + " of 8)");
            Func<byte[], double> lum = c => { Func<double, double> ch = v => { v /= 255; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }; return 0.2126 * ch(c[0]) + 0.7152 * ch(c[1]) + 0.0722 * ch(c[2]); };
            double worst = 99; int grey = 0;
            for (int h = 0; h < 360; h++)
            {
                foreach (var c in new[] { TileTint.Hsl(h, 0.40, 0.40), TileTint.Hsl((h + 32) % 360, 0.44, 0.26) }) { worst = Math.Min(worst, 1.05 / (lum(c) + 0.05)); if (c.Max() - c.Min() < 40) grey++; }
            }
            var t0 = TileTint.Colors("x");
            Ok(t0[0].SequenceEqual(TileTint.Hsl(TileTint.Hue("x"), 0.40, 0.40)), "1.17.1 (the tile uses the checked lightness)");
            Ok(grey == 0, "1.17.1 ...never grey: every hue has colour");
            Ok(worst >= 3.0, "1.17.1 ...white initials stay readable on every tint (contrast at least 3:1, worst " + worst.ToString("0.00") + ")");
        }

        // ---------------- settings: 1.17 files load; Not now round-trips
        static void V1171Settings()
        {
            var j16 = Settings116Json(); var s17 = FromJson("{\"PicturesOn\":true,\"PicturesServer\":true,\"PicturesLocal\":true,\"PicturesOnline\":false,\"PicturesOnlineOk\":false,\"MediaServer\":\"emby\"," + j16.Substring(1).Replace("\"MediaServer\":\"jellyfin\",", ""));
            Ok(s17.PicturesOn && s17.PicturesServer && !s17.PicturesOnline && !s17.PicturesHintDismissed && s17.MediaServer == "emby", "1.17.1 a 1.17 settings file (no PicturesHintDismissed) loads: the strip isn't dismissed");
            Ok(PicSources.Strip(s17, false, s17.ListDensity) == "show", "1.17.1 ...and with no address saved and online off, the strip shows");
            var n = new TorSettings(); n.Fix();
            Ok(!n.PicturesHintDismissed, "1.17.1 a new install: not dismissed");
            Ok(FromJson("{\"PicturesHintDismissed\":true}").PicturesHintDismissed && FromJson("{\"PicturesHintDismissed\":true}").PicturesOn, "1.17.1 Not now is saved and read back (other defaults unchanged)");
            Ok(BuildInfo.FileVersion == string.Join(".", (BuildInfo.Version + ".0.0.0").Split('.').Take(4)), "version " + BuildInfo.Version + " and file version " + BuildInfo.FileVersion + " in step");   // 1.19: was pinned to 1.17.1
        }
    }
}
