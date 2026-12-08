// Hallow Torrents 1.17 - the clean names and posters for Hallow Remote (and the web interface): fields ADDED to "list" and "details"
// (nothing that was there changes, so an older Remote just ignores them), and "poster <hash>" - a small JPEG of the torrent's poster
// (30 KB at most, from the picture cache - never fetched for the phone). REMOTE-CONTRACT.md has the exact shapes.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowTorrents
{
    public partial class Core
    {
        // 1.17: the picture cache / lookups (the app and the headless copy set it; null = no pictures)
        public Pictures Pictures;
    }

    public static partial class RemoteApi
    {
        public const int MaxPosterBytes = 30 * 1024;

        // kind, title, year, season, episode(s), episode title, quality chips, the show's group key, the line to show, and whether a
        // poster is waiting in the cache (posterKey: the same for every episode of a show, so a phone can keep one copy)
        public static void AddParsed(Dictionary<string, object> d, string name, Pictures pics)
        {
            var r = ReleaseName.Of(name);
            d["kind"] = r.Kind;
            d["kindLabel"] = r.KindLabel;
            d["title"] = r.Title;
            d["line"] = r.Line;
            d["year"] = r.Year > 0 ? (object)r.Year : null;
            d["season"] = r.Season >= 0 ? (object)r.Season : null;
            d["seasonEnd"] = r.SeasonEnd >= 0 ? (object)r.SeasonEnd : null;
            d["episode"] = r.Episode >= 0 ? (object)r.Episode : null;
            d["episodeEnd"] = r.EpisodeEnd >= 0 ? (object)r.EpisodeEnd : null;
            d["episodeTitle"] = r.EpisodeTitle;
            d["airDate"] = r.AirDate;
            d["chips"] = r.Chips.Cast<object>().ToList();
            d["groupKey"] = r.IsShow ? r.GroupKey : null;
            var key = r.GroupKey;
            bool has = pics != null && pics.On && key != null && pics.Cache.PathOf(key, "s") != null;
            d["poster"] = has;
            d["posterKey"] = has ? PosterCache.IdOf(key) : null;
        }

        // poster <hash> -> ok {"hash":"<full hash>","poster":true,"posterKey":"...","type":"image/jpeg","bytes":n,"jpeg":"<base64>"}
        //               or ok {"hash":"<full hash>","poster":false} (no picture yet, or pictures are off)
        public static string Poster(Core core, string arg)
        {
            var a = (arg ?? "").Trim(); if (a.Length == 0) return "error usage: poster <hash> (from list)";
            string err; var x = Find(core, a.Split(' ')[0], out err); if (x == null) return "error " + err;
            var pics = core.Pictures; var key = ReleaseName.Of(x.Name).GroupKey;
            byte[] b = pics != null && pics.On && key != null ? pics.Cache.Small(key) : null;
            if (b == null || b.Length == 0 || b.Length > MaxPosterBytes)
                return "ok " + Family.Json(new Dictionary<string, object> { { "hash", x.Id }, { "poster", false } });
            return "ok " + Family.Json(new Dictionary<string, object> { { "hash", x.Id }, { "poster", true }, { "posterKey", PosterCache.IdOf(key) }, { "type", "image/jpeg" }, { "bytes", b.Length }, { "jpeg", Convert.ToBase64String(b) } });
        }
    }
}
