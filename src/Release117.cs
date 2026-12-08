// Hallow Torrents 1.17 - what a release name means, for the list: "The.Gilded.Age.S04E03.Aint.That.Good.News.1080p.HEVC.x265-MeGusta[EZTVx.to].mkv"
// -> an episode of "The Gilded Age", season 4 episode 3 "Aint That Good News", 1080p / HEVC / x265, group MeGusta, site tag EZTVx.to.
// Pure (no window, no network) so the headless copy and the pipe use it too, and the tests check it with a big table of names.
//   Kind: movie / episode / season (a season pack) / series (several seasons) / collection (several titles) / other (software, music...)
// The older Media.Parse (library names for the hand-off) is left exactly as it was - this one is only for showing names.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HallowTorrents
{
    public class ReleaseInfo
    {
        public string Raw = "", Kind = "other", Title = "", EpisodeTitle, Quality, Source, Codec, Audio, Hdr, Group, Site, AirDate;
        public int Year, Season = -1, SeasonEnd = -1, Episode = -1, EpisodeEnd = -1;
        public List<string> Titles = new List<string>();   // a collection: "Yogi's First Christmas (1980)", ...
        public bool IsShow { get { return Kind == "episode" || Kind == "season" || Kind == "series"; } }
        // the small coloured label: Movie / Show / Pack / Collection / Other
        public string KindLabel { get { return Kind == "movie" ? "Movie" : Kind == "episode" ? "Show" : Kind == "season" || Kind == "series" ? "Pack" : Kind == "collection" ? "Collection" : "Other"; } }
        // the filter bar's group: movies / shows / other (a collection of films counts as movies)
        public string FilterKind { get { return IsShow ? "shows" : Kind == "movie" || Kind == "collection" ? "movies" : "other"; } }
        // quality chips, in a fixed order: 1080p, x265, 5.1 (+ HDR / DV)
        public List<string> Chips
        {
            get { var l = new List<string>(); foreach (var c in new[] { Quality, Codec, Audio, Hdr }) if (!string.IsNullOrEmpty(c) && !l.Contains(c)) l.Add(c); return l; }
        }
        // shows: one key per show (episodes and packs of it group under one row); films: title + year (the picture cache's key); else null
        public string GroupKey
        {
            get
            {
                if (IsShow && Title.Length > 0) return "show:" + ReleaseName.Norm(Title);
                if ((Kind == "movie" || Kind == "collection") && Title.Length > 0) return "movie:" + ReleaseName.Norm(Title) + (Year > 0 ? "|" + Year : "");
                return null;
            }
        }
        // "S4 E3", "S1 E1-E3", "Season 4", "Seasons 1-4", "E7", "5 Nov 2026"
        public string Code
        {
            get
            {
                if (Kind == "episode")
                {
                    if (AirDate != null) { DateTime d; return DateTime.TryParseExact(AirDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : AirDate; }
                    var e = Episode >= 0 ? "E" + Episode + (EpisodeEnd > Episode ? "-E" + EpisodeEnd : "") : "";
                    return Season >= 0 ? "S" + Season + (e.Length > 0 ? " " + e : "") : e;
                }
                if (Kind == "season") return "Season " + Season;
                if (Kind == "series") return Season >= 0 && SeasonEnd > Season ? "Seasons " + Season + "-" + SeasonEnd : "Complete series";
                return null;
            }
        }
        // the title line: "The Gilded Age · S4 E3 · Aint That Good News", "Wildwood (2026)", "Yogi's First Christmas (1980) · A Scooby-Doo Christmas (2002)"
        public string Line
        {
            get
            {
                if (IsShow)
                {
                    var parts = new List<string> { Title };
                    var code = Code; if (!string.IsNullOrEmpty(code)) parts.Add(code);
                    if (!string.IsNullOrEmpty(EpisodeTitle)) parts.Add(EpisodeTitle);
                    return string.Join(" · ", parts);
                }
                if (Kind == "movie") return Year > 0 ? Title + " (" + Year + ")" : Title;
                if (Kind == "collection")
                {
                    if (Titles.Count >= 2) return string.Join(" · ", Titles.Take(3)) + (Titles.Count > 3 ? " · +" + (Titles.Count - 3) + " more" : "");
                    return Year > 0 ? Title + " (" + Year + ")" : Title;
                }
                return Title;
            }
        }
        // two letters for the picture tile while there's no picture ("GA" for The Gilded Age, "W" for Wildwood)
        public string Initials
        {
            get
            {
                var words = Regex.Matches((Title ?? "").Replace("'", "").Replace("’", ""), @"[\p{L}\p{N}]+").Cast<Match>().Select(m => m.Value).ToList();
                var skip = new HashSet<string>(new[] { "the", "a", "an", "of", "and" }, StringComparer.OrdinalIgnoreCase);
                var main = words.Where(w => !skip.Contains(w)).ToList(); if (main.Count == 0) main = words;
                if (main.Count == 0) return "?";
                var s = main.Take(2).Select(w => char.ToUpperInvariant(w[0]).ToString()).ToArray();
                return string.Join("", s);
            }
        }
    }

    public static class ReleaseName
    {
        static readonly RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        // the newest year a release can carry (2049 in "Blade Runner 2049" is part of the title); tests pin it
        public static int MaxYear = DateTime.Now.Year + 1;

        // ---- site tags and well-known release groups / sites (stripped from the title, kept in Site / Group)
        static readonly string[] Sites = { "eztv", "eztvx", "eztv.re", "ettv", "rarbg", "yts", "yify", "tgx", "torrentgalaxy", "1337x", "rartv", "psa", "pahe", "qxr", "galaxyrg", "galaxytv",
            "megusta", "torrenting", "limetorrents", "kickass", "kat", "tpb", "piratebay", "glodls", "mkvcage", "shaanig", "ion10", "rmteam", "lama", "tigole", "joy", "nahom", "bone", "afg" };
        static readonly HashSet<string> SiteSet = new HashSet<string>(Sites, StringComparer.OrdinalIgnoreCase);
        static readonly Regex domain = new Regex(@"(?:www\.)?[a-z0-9][a-z0-9-]*\.(?:to|re|mx|lt|gg|bz|am|ag|ch|com|org|net|in|se|is|me|cc|io|tv|ws|pw|nz|eu|xyz|club|site|li|ms|one|vip|top|info|biz|cd|ru|nl|de|co|us|ca|fr|pl|cx|su|unblockit\.[a-z]+)\b", I);
        static readonly Regex videoExt = new Regex(@"\.(mkv|mp4|avi|m4v|mov|wmv|ts|m2ts|webm|mpg|mpeg|flv|ogv|vob|torrent)$", I);

        // ---- technical words. Strong ones end a title wherever they are; weak ones (also ordinary words: Web, Cam, Max...) only count
        // after the title has ended.
        static readonly Regex resRx = new Regex(@"^(480p|480i|540p|576p|576i|720p|720i|1080p|1080i|1440p|2160p|4320p|4k|uhd|8k)$", I);
        static readonly Regex srcStrong = new Regex(@"^(web-?dl|webdl|web-?rip|webrip|web-?dlrip|blu-?ray|bluray|bdrip|brrip|bdremux|bd-?rip|remux|hdtv|hdtvrip|pdtv|sdtv|dvdrip|dvd-?r|dvd5|dvd9|dvdscr|hdrip|hdcam|camrip|telesync|hdts|hdtc|ppvrip|vodrip|tvrip|satrip|webhd|uhdrip)$", I);
        static readonly Regex srcWeak = new Regex(@"^(web|dvd|cam|ts|tc|bd|hd|vhs)$", I);
        static readonly Regex codecRx = new Regex(@"^(x264|x265|h264|h265|h·264|h·265|hevc|avc|av1|xvid|divx|vc-?1|mpeg-?2|vp9|10bit|10-bit|8bit|hi10p|hi10)$", I);
        static readonly Regex audioRx = new Regex(@"^(aac(?:[1-9]·[0-2])?|ac3|eac3|e-ac-3|ddp?(?:[1-9]·[0-2])?|dts(?:-?hd)?(?:-?ma)?(?:[1-9]·[0-2])?|dts-x|truehd(?:[1-9]·[0-2])?|atmos|flac[1-9]·[0-2]|opus[1-9]·[0-2]|[1-9]·[0-2](?:ch)?|2ch|6ch|8ch|dual-?audio)$", I);
        static readonly Regex hdrRx = new Regex(@"^(hdr|hdr10|hdr10\+|hdr10plus|dv|dovi|dolby-?vision|sdr|hlg)$", I);
        static readonly Regex flagStrong = new Regex(@"^(proper|repack|rerip|extended|unrated|uncut|remastered|imax|internal|multisub|subbed|dubbed|hardsub|readnfo|nfofix|dirfix|amzn|dsnp|hmax|atvp|pcok|pmtp|esub|esubs|60fps|50fps|hfr|hsbs)$", I);
        static readonly Regex flagWeak = new Regex(@"^(dual|audio|real|complete|limited|multi|nf|hulu|stan|crav|cr|hc|3d|sbs|ou|eng|ita|fre|french|ger|german|spa|spanish|rus|hindi|kor|jpn|subs|flac|mp3|opus|lpcm|pcm|max|ip|it|dc|directors|cut|edition|special|theatrical|criterion|final|version)$", I);
        // music / software / games: never a film or a show
        static readonly Regex musicRx = new Regex(@"^(flac|mp3|320kbps|320|v0|v2|256kbps|24bit|24-bit|16bit|16-bit|44khz|48khz|96khz|192khz|discography|album|albums|ost|soundtrack|vinyl|lossless|single|ep|cd|cd1|cd2|web-?flac|alac|aiff|m4a|ogg)$", I);
        static readonly Regex softRx = new Regex(@"^(x64|x86|x86_64|amd64|arm64|aarch64|i386|win|win64|win32|windows|macos|osx|mac|linux|ubuntu|debian|fedora|android|apk|setup|installer|portable|multilingual|keygen|patch|iso|dmg|exe|msi|zip|rar|7z|appimage|deb|rpm|desktop|server|live|netinst|dvd-1|plugin|vst|vst3|fitgirl|dodi|elamigos|gog|codex|rune|tenoke|skidrow|plaza|empress|razor1911|flt|hoodlum|cpy|kaos|xatab)$", I);
        static readonly Regex versionRx = new Regex(@"^v?\d+(?:[·.]\d+){1,3}[a-z]?$", I);

        static readonly Regex epRx = new Regex(@"\bS(?<s>\d{1,2})[ ]?E(?<e>\d{1,4})(?:(?:[ ]?-[ ]?|[ ]?)E(?<e2>\d{1,4})|-(?<e3>\d{1,4})(?!\d|p\b))*(?![\dp])", I);
        static readonly Regex epX = new Regex(@"\b(?<s>\d{1,2})x(?<e>\d{2,3})(?:-(?:\d{1,2}x)?(?<e2>\d{2,3}))?\b", I);
        static readonly Regex epWords = new Regex(@"\bSeason[ ]?(?<s>\d{1,2})[ ]?(?:-[ ]?)?Episode[ ]?(?<e>\d{1,3})\b", I);
        static readonly Regex epDate = new Regex(@"\b(?<y>(?:19|20)\d\d)[ -](?<m>0[1-9]|1[0-2])[ -](?<d>0[1-9]|[12]\d|3[01])\b(?![ -]\d{1,2}\b)", I);
        static readonly Regex epAnime = new Regex(@"^(?<t>.+?) - (?<e>\d{1,4})(?:v\d)?(?= |$)", I);
        static readonly Regex seriesRange = new Regex(@"\bS(?<s>\d{1,2})[ ]?(?:-|to|&)[ ]?S?(?<s2>\d{1,2})\b(?![ ]?E\d)|\bSeasons?[ ]?(?<s>\d{1,2})[ ]?(?:-|to|&|and)[ ]?(?<s2>\d{1,2})\b", I);
        static readonly Regex seriesWords = new Regex(@"\b(?:the[ ])?complete[ ](?:series|seasons|show)\b|\bcomplete[ ]tv[ ]series\b|\ball[ ]seasons\b", I);
        static readonly Regex seasonRx = new Regex(@"\bS(?<s>\d{1,2})\b(?![ ]?E\d)|\bSeason[ ]?(?<s>\d{1,2})\b(?![ ]?(?:-[ ]?)?Episode)", I);
        static readonly Regex collWords = new Regex(@"\b(trilogy|duology|quadrilogy|pentalogy|hexalogy|anthology|collection|box[ ]?set|boxset|saga|\d{1,2}[ -](?:film|films|movie|movies)|movie[ ]pack|film[ ]pack|double[ ]feature)\b", I);

        // "Yogi's First Christmas" -> "yogis first christmas" (keys and matching only)
        public static string Norm(string t)
        {
            var s = (t ?? "").ToLowerInvariant().Replace("&", " and ").Replace("'", "").Replace("’", "");
            s = Regex.Replace(s, @"[^\p{L}\p{N}]+", " ").Trim();
            return Regex.Replace(s, @"\s+", " ");
        }

        // the list asks every second: names are parsed once (the cache is emptied past 5,000 names)
        static readonly Dictionary<string, ReleaseInfo> cache = new Dictionary<string, ReleaseInfo>();
        public static ReleaseInfo Of(string raw)
        {
            raw = raw ?? ""; ReleaseInfo r;
            lock (cache) { if (cache.TryGetValue(raw, out r)) return r; }
            r = Parse(raw);
            lock (cache) { if (cache.Count > 5000) cache.Clear(); cache[raw] = r; }
            return r;
        }

        public static ReleaseInfo Parse(string raw)
        {
            var r = new ReleaseInfo { Raw = raw ?? "" };
            var s = (raw ?? "").Trim(); if (s.Length == 0) { r.Title = ""; return r; }
            s = videoExt.Replace(s, "");
            var sites = new List<string>();
            // "www.site.org - Title..." in front
            var lead = Regex.Match(s, @"^\s*(?:[\[(]\s*(?:www\.)?[a-z0-9-]+\.(?:org|com|net|to|re|mx|cc|ch|me|in|lt|gg)\s*[\])]|www\.[a-z0-9-]+\.[a-z]{2,4}|[a-z0-9-]+\.(?:org|com|net|to|re|mx|cc|ch|me|in|lt|gg)\s+-)\s*(?:-\s*)?", I);
            if (lead.Success && lead.Length < s.Length) { sites.Add(lead.Value.Trim(' ', '-', '[', ']', '(', ')')); s = s.Substring(lead.Length); }
            // brackets: a site tag ([EZTVx.to], [YTS.GG - YTS.BZ], [rarbg]) goes; "[1080p]" / "[WEBRip]" stay as words; a leading "[Group]" is the group
            var lg = Regex.Match(s, @"^\s*\[(?<g>[^\]]{1,40})\]\s*");
            if (lg.Success && !IsTechBracket(lg.Groups["g"].Value)) { if (IsSiteTag(lg.Groups["g"].Value)) sites.Add(lg.Groups["g"].Value.Trim()); else r.Group = lg.Groups["g"].Value.Trim(); s = s.Substring(lg.Length); }
            s = Regex.Replace(s, @"[\[({](?<c>[^\])}]{1,60})[\])}]", m => { var c = m.Groups["c"].Value; if (IsSiteTag(c)) { sites.Add(c.Trim()); return " "; } if (Regex.IsMatch(c, @"^[0-9A-F]{8}$")) return " "; return " " + c + " "; });
            if (sites.Count > 0) r.Site = string.Join(", ", sites);
            // protect what dots belong to: 5.1 / 7.1 / 2.0 (also DDP5.1), H.264, version numbers; then dots and underscores are spaces
            var n = Regex.Replace(s, @"(?<!\d)(?<!\d\.)([1-9])\.([0-2])(?!\d|\.\d)", "$1·$2");
            n = Regex.Replace(n, @"\b(H)\.(26[45])\b", "$1$2", I);
            n = Regex.Replace(n, @"\bDD\+", "DDP", I);
            n = Regex.Replace(n, @"[._]+", " ");
            n = Regex.Replace(n, @"\s+-\s+(?=-)", " ");
            n = Regex.Replace(n, @"\s+", " ").Trim(' ', '-');
            // the release group: "-MeGusta" at the very end (after something technical), or a known group / site as the last word
            var tail = Regex.Match(n, @"-(?<g>[A-Za-z0-9][A-Za-z0-9@&+]{1,24})$");
            if (tail.Success && Regex.IsMatch(n.Substring(0, tail.Index), @"(?i)(\b(?:\d{3,4}p|x26[45]|h26[45]|hevc|web-?dl|webrip|bluray|hdtv|dvdrip|xvid|aac|ac3|ddp?\S*|atmos|10bit|remux|brrip|bdrip|s\d{1,2}e\d{1,4}|s\d{1,2}|(?:19|20)\d\d)|[1-9]·[0-2])$"))
            { if (r.Group == null) r.Group = tail.Groups["g"].Value; n = n.Substring(0, tail.Index).Trim(' ', '-'); }
            for (int guard = 0; guard < 3; guard++)
            {
                var lw = Regex.Match(n, @"(?:^|\s)(?<w>\S+)$"); if (!lw.Success || lw.Index == 0) break;
                var w = lw.Groups["w"].Value.Trim('-');
                if (SiteSet.Contains(w) || domain.IsMatch(w)) { if (r.Group == null && !domain.IsMatch(w)) r.Group = w; else if (domain.IsMatch(w)) r.Site = r.Site == null ? w : r.Site + ", " + w; n = n.Substring(0, lw.Index).Trim(' ', '-'); }
                else break;
            }
            // tokens of the spaced name, each with where it starts
            var toks = Regex.Matches(n, @"\S+").Cast<Match>().ToList();
            Func<int, int> tokAt = pos => { for (int i = 0; i < toks.Count; i++) if (toks[i].Index + toks[i].Length > pos) return i; return toks.Count; };
            // ---- where the title ends: an episode / season marker, a (real) year, or a strong technical word
            int strong = toks.Count;
            for (int i = 1; i < toks.Count; i++) if (Strong(toks[i].Value)) { strong = i; break; }
            int strongPos = strong < toks.Count ? toks[strong].Index : n.Length;
            Match ep = null; string epKind = null;
            foreach (var rx in new[] { epRx, epWords, epX })
            {
                var m = rx.Match(n); while (m.Success && m.Index == 0 && rx == epX) m = m.NextMatch();
                if (m.Success && m.Index > 0 && (ep == null || m.Index < ep.Index)) { ep = m; epKind = "episode"; }
            }
            var dm = epDate.Match(n);
            if (ep == null && dm.Success && dm.Index > 0 && dm.Index <= strongPos) { ep = dm; epKind = "date"; }
            Match range = seriesRange.Match(n); if (range.Success && range.Index == 0) range = Match.Empty;
            Match seasonM = seasonRx.Match(n); while (seasonM.Success && seasonM.Index == 0) seasonM = seasonM.NextMatch();
            Match seriesW = seriesWords.Match(n); if (seriesW.Success && seriesW.Index == 0) seriesW = Match.Empty;
            // years: 1900..MaxYear, not the first word ("1917", "2001 A Space Odyssey")
            var years = new List<Match>();
            foreach (Match y in Regex.Matches(n, @"(?<![\w·-])(?:19\d\d|20\d\d)(?![\w·])")) { int v = int.Parse(y.Value); if (v >= 1900 && v <= MaxYear && y.Index > 0) years.Add(y); }

            // ---- shows
            if (ep != null && (ep.Index <= strongPos || epKind == "episode"))
            {
                r.Kind = "episode";
                if (epKind == "date") { r.AirDate = dm.Groups["y"].Value + "-" + dm.Groups["m"].Value + "-" + dm.Groups["d"].Value; }
                else
                {
                    r.Season = int.Parse(ep.Groups["s"].Value); r.Episode = int.Parse(ep.Groups["e"].Value);
                    int last = -1;
                    foreach (Capture c in ep.Groups["e2"].Captures) last = Math.Max(last, int.Parse(c.Value));
                    if (ep.Groups["e3"] != null) foreach (Capture c in ep.Groups["e3"].Captures) last = Math.Max(last, int.Parse(c.Value));
                    if (last > r.Episode && last - r.Episode < 50) r.EpisodeEnd = last;
                }
                ShowTitle(r, n.Substring(0, ep.Index), years);
                // the episode's own name: the words after the marker, up to the first technical word
                r.EpisodeTitle = EpisodeName(n.Substring(ep.Index + ep.Length));
                Tech(r, toks, tokAt(ep.Index));
                return r;
            }
            var anime = r.Group != null ? epAnime.Match(n) : Match.Empty;
            if (anime.Success && !Regex.IsMatch(anime.Groups["t"].Value, @"\b(?:19|20)\d\d$"))
            {
                r.Kind = "episode"; r.Episode = int.Parse(anime.Groups["e"].Value); r.Title = Clean(anime.Groups["t"].Value);
                Tech(r, toks, tokAt(anime.Index + anime.Length)); return r;
            }
            Match pack = null;
            if (range.Success && range.Index <= strongPos) { pack = range; r.Kind = "series"; r.Season = int.Parse(range.Groups["s"].Value); r.SeasonEnd = int.Parse(range.Groups["s2"].Value); if (r.SeasonEnd <= r.Season) { r.Kind = "season"; r.SeasonEnd = -1; } }
            else if (seasonM.Success && seasonM.Index <= strongPos) { pack = seasonM; r.Kind = "season"; r.Season = int.Parse(seasonM.Groups["s"].Value); }
            else if (seriesW.Success && seriesW.Index <= strongPos) { pack = seriesW; r.Kind = "series"; }
            if (pack != null)
            {
                var before = n.Substring(0, pack.Index);
                if (r.Kind == "season" && seriesW.Success && seriesW.Index < pack.Index) before = n.Substring(0, seriesW.Index);
                ShowTitle(r, before, years);
                if (r.Title.Length > 0) { Tech(r, toks, tokAt(pack.Index)); return r; }
                r.Kind = "other"; r.Season = -1; r.SeasonEnd = -1;
            }

            // ---- music, software, games: no video words, but music / software ones
            bool video = toks.Any(t => resRx.IsMatch(t.Value) || srcStrong.IsMatch(t.Value) || codecRx.IsMatch(t.Value) && !Regex.IsMatch(t.Value, "^(10|8)-?bit$", I));
            bool music = toks.Skip(1).Any(t => musicRx.IsMatch(t.Value));
            bool soft = toks.Skip(1).Any(t => softRx.IsMatch(t.Value) || versionRx.IsMatch(t.Value)) || Regex.IsMatch(raw ?? "", @"\.(iso|exe|msi|dmg|zip|rar|7z|apk|appimage|deb|rpm|flac|mp3|m4a|pdf|epub|cbz|cbr)$", I);
            if (!video && (music || soft)) { r.Kind = "other"; r.Title = OtherTitle(raw, sites); Tech(r, toks, 0); r.Quality = null; r.Codec = null; return r; }

            // ---- collections: by their words (Trilogy, Collection, 8-Film...) or several titles each with its year
            var yearsBefore = years.Where(y => y.Index < strongPos).ToList();
            var segs = new List<string[]>(); int from = 0;
            foreach (var y in yearsBefore) { segs.Add(new[] { n.Substring(from, y.Index - from), y.Value }); from = y.Index + y.Length; }
            var titled = segs.Where(sg => Clean(sg[0]).Length > 0 && Regex.IsMatch(sg[0], @"\p{L}{2,}") && !OnlyTech(sg[0])).ToList();
            var cws = collWords.Matches(n).Cast<Match>().Where(m => m.Index > 0 && m.Index <= strongPos).ToList();
            if (titled.Count >= 2 && segs.Count >= 2 && segs.Skip(1).All(sg => !OnlyTech(sg[0]) && Regex.IsMatch(sg[0], @"\p{L}{2,}")))
            {
                r.Kind = "collection";
                foreach (var sg in titled) r.Titles.Add(Clean(sg[0]) + " (" + sg[1] + ")");
                r.Title = Clean(titled[0][0]); r.Year = int.Parse(titled[0][1]);
                Tech(r, toks, tokAt(yearsBefore.Last().Index)); return r;
            }
            if (cws.Count > 0)
            {
                var cw = cws.Last();
                r.Kind = "collection"; r.Title = Clean(n.Substring(0, cw.Index + cw.Length));
                var y0 = years.FirstOrDefault(y => y.Index > cw.Index && y.Index <= strongPos); if (y0 != null) r.Year = int.Parse(y0.Value);
                var yr = Regex.Match(n.Substring(cw.Index), @"\b(?:19|20)\d\d[ ]?-[ ]?(?:19|20)\d\d\b"); if (yr.Success) r.Year = 0;
                Tech(r, toks, tokAt(cw.Index + cw.Length)); return r;
            }
            // ---- a film: the last year before the technical words (with words before it)
            var year = yearsBefore.LastOrDefault();
            if (year != null)
            {
                var t = Clean(n.Substring(0, year.Index));
                if (t.Length > 0) { r.Kind = "movie"; r.Title = t; r.Year = int.Parse(year.Value); Tech(r, toks, tokAt(year.Index)); return r; }
            }
            if (video && strong < toks.Count)
            {
                r.Kind = "movie"; r.Title = TrimWeak(Clean(n.Substring(0, strongPos))); Tech(r, toks, strong);
                if (r.Title.Length > 0) return r;
            }
            r.Kind = "other"; r.Title = OtherTitle(raw, sites); Tech(r, toks, 0); return r;
        }

        static bool IsTechBracket(string c) { var t = c.Trim(); return Strong(t) || Regex.IsMatch(t, @"^(?:19|20)\d\d$"); }
        static bool IsSiteTag(string c)
        {
            var t = c.Trim(); if (t.Length == 0) return false;
            if (domain.IsMatch(t) && !Regex.IsMatch(t, @"^\d")) return true;
            var words = Regex.Split(t, @"[\s\-|,+]+").Where(w => w.Length > 0).ToList();
            return words.Count > 0 && words.All(w => SiteSet.Contains(w) || domain.IsMatch(w));
        }
        static bool Strong(string w)
        {
            return resRx.IsMatch(w) || srcStrong.IsMatch(w) || codecRx.IsMatch(w) || audioRx.IsMatch(w) || hdrRx.IsMatch(w) && !Regex.IsMatch(w, "^(dv|sdr|hlg)$", RegexOptions.IgnoreCase) || flagStrong.IsMatch(w);
        }
        static bool Weak(string w) { return srcWeak.IsMatch(w) || flagWeak.IsMatch(w) || Regex.IsMatch(w, "^(dv|sdr|hlg)$", RegexOptions.IgnoreCase); }
        static bool OnlyTech(string seg)
        {
            var ws = Regex.Matches(seg, @"\S+").Cast<Match>().Select(m => m.Value.Trim('-')).Where(w => w.Length > 0).ToList();
            return ws.Count > 0 && ws.All(w => Strong(w) || Weak(w));
        }
        static string TrimWeak(string t)
        {
            var ws = t.Split(' ').ToList();
            while (ws.Count > 1 && Weak(ws[ws.Count - 1])) ws.RemoveAt(ws.Count - 1);
            return string.Join(" ", ws);
        }
        // a show's name, maybe with its year ("Doctor Who 2005 S13E01" -> Doctor Who, 2005); "(US)" style country tags stay
        static void ShowTitle(ReleaseInfo r, string before, List<Match> years)
        {
            var b = before.TrimEnd(' ', '-');
            var y = Regex.Match(b, @"(?<=\S)[ ](?<y>(?:19|20)\d\d)$");
            if (y.Success) { int v = int.Parse(y.Groups["y"].Value); if (v >= 1900 && v <= MaxYear) { r.Year = v; b = b.Substring(0, y.Index); } }
            r.Title = TrimWeak(Clean(b));
        }
        static string EpisodeName(string after)
        {
            var ws = Regex.Matches(after, @"\S+").Cast<Match>().Select(m => m.Value).ToList();
            var keep = new List<string>();
            foreach (var w in ws)
            {
                var bare = w.Trim('-');
                if (bare.Length == 0) { if (keep.Count > 0) break; continue; }
                if (Strong(bare) || hdrRx.IsMatch(bare) || Regex.IsMatch(bare, @"^(?:19|20)\d\d$") || Regex.IsMatch(bare, @"^[1-9]·[0-2]$")) break;
                keep.Add(w);
            }
            while (keep.Count > 0 && Weak(keep[keep.Count - 1].Trim('-'))) keep.RemoveAt(keep.Count - 1);
            var t = Clean(string.Join(" ", keep));
            if (t.Length < 2 || !Regex.IsMatch(t, @"\p{L}{2,}")) return null;
            return t;
        }
        // the technical words after the title: quality, source, codec, audio, HDR
        static void Tech(ReleaseInfo r, List<Match> toks, int fromTok)
        {
            for (int i = Math.Max(0, fromTok); i < toks.Count; i++)
            {
                var w = toks[i].Value.Trim('-'); var lw = w.ToLowerInvariant();
                if (r.Quality == null && resRx.IsMatch(w)) r.Quality = lw == "4k" || lw == "uhd" ? "2160p" : lw == "8k" ? "4320p" : lw;
                else if (r.Source == null && (srcStrong.IsMatch(w) || srcWeak.IsMatch(w) && i > fromTok)) r.Source = SourceName(lw);
                else if (codecRx.IsMatch(w) && !Regex.IsMatch(lw, "^(10|8)-?bit$|^hi10p?$")) { var cn = CodecName(lw); if (r.Codec == null || cn.StartsWith("x")) r.Codec = cn; }
                else if (hdrRx.IsMatch(w) && (i > fromTok || !Weak(w))) { var h = lw == "dv" || lw == "dovi" || lw.StartsWith("dolby") ? "DV" : lw == "sdr" ? null : lw == "hlg" ? "HLG" : "HDR"; if (h != null && (r.Hdr == null || r.Hdr == "HDR" && h == "DV")) r.Hdr = r.Hdr == null ? h : r.Hdr; }
                else if (audioRx.IsMatch(w))
                {
                    var ch = Regex.Match(lw, @"([1-9])·([0-2])");
                    if (lw == "atmos") r.Audio = "Atmos";
                    else if (ch.Success && r.Audio != "Atmos") r.Audio = ch.Groups[1].Value + "." + ch.Groups[2].Value;
                    else if (lw == "6ch" && r.Audio == null) r.Audio = "5.1";
                    else if (lw == "8ch" && r.Audio == null) r.Audio = "7.1";
                }
            }
            if (r.Hdr == null && toks.Any(t => Regex.IsMatch(t.Value, "^(hdr10\\+?|hdr10plus)$", RegexOptions.IgnoreCase))) r.Hdr = "HDR";
        }
        static string SourceName(string w)
        {
            w = w.Replace("-", "");
            switch (w)
            {
                case "webdl": case "webhd": return "WEB-DL";
                case "webrip": case "webdlrip": return "WEBRip";
                case "web": return "WEB";
                case "bluray": case "bd": return "BluRay";
                case "bdrip": return "BDRip";
                case "brrip": return "BRRip";
                case "remux": case "bdremux": return "REMUX";
                case "hdtv": case "hdtvrip": case "pdtv": case "sdtv": return "HDTV";
                case "dvdrip": return "DVDRip";
                case "dvd": case "dvdr": case "dvd5": case "dvd9": return "DVD";
                case "hdrip": return "HDRip";
                case "cam": case "camrip": case "hdcam": return "CAM";
                case "ts": case "telesync": case "hdts": return "TS";
                default: return w.ToUpperInvariant();
            }
        }
        static string CodecName(string w)
        {
            switch (w.Replace("·", "").Replace(".", ""))
            {
                case "x264": return "x264";
                case "x265": return "x265";
                case "h264": case "avc": return "H.264";
                case "h265": case "hevc": return "HEVC";
                case "av1": return "AV1";
                case "xvid": return "XviD";
                case "divx": return "DivX";
                case "vp9": return "VP9";
                default: return w.ToUpperInvariant();
            }
        }
        // words for people: spaces, no stray brackets or dashes; all-lowercase names get capitals
        public static string Clean(string t)
        {
            t = (t ?? "").Replace('·', '.');
            t = Regex.Replace(t, @"[\[\](){}]", " ");
            t = Regex.Replace(t, @"\s+", " ").Trim(' ', '-', '.', ',', ':', '+', '|');
            t = Regex.Replace(t, @"\s+-$", "").Trim();
            if (t.Length > 0 && t == t.ToLowerInvariant() && Regex.IsMatch(t, @"\p{L}")) t = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(t);
            return t;
        }
        // other things keep their own name (versions, dashes), minus the file ending and site tags
        static string OtherTitle(string raw, List<string> sites)
        {
            var s = videoExt.Replace((raw ?? "").Trim(), "");
            s = Regex.Replace(s, @"[\[({](?<c>[^\])}]{1,60})[\])}]", m => IsSiteTag(m.Groups["c"].Value) ? " " : m.Value);
            s = Regex.Replace(s, @"^\s*(?:www\.)?[a-z0-9-]+\.(?:org|com|net|to|re|mx|cc|ch|me|in)\s*-\s*", "", I);
            s = Regex.Replace(s, @"(?<!x86)_", " ");
            if (!s.Contains(" ") && Regex.Matches(s, @"\.").Count >= 3 && !Regex.IsMatch(s, @"\d\.\d")) s = s.Replace('.', ' ');
            s = Regex.Replace(s, @"\s+", " ").Trim(' ', '-');
            return s.Length == 0 ? (raw ?? "").Trim() : s;
        }
    }
}
