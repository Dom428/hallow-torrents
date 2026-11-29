// Hallow Torrents 1.15 tests: the read-only "files-status" pipe command for Hallow Files' torrent badges - each torrent's top-level
// file / folder (savePath + name), state and progress. In-process with made-up torrents, then over the pipe of a windowed test copy
// (a magnet with a dead loopback tracker, saved into the test folder). Nothing leaves this PC.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        static void V115Unit()
        {
            var views = new List<TorrentView> {
                new TorrentView { Id = "aa01", Name = "Made.Up.Show.S01", State = "Downloading", Progress = 45.678, DownRate = 2048, UpRate = 10, Eta = TimeSpan.FromSeconds(90), Queue = 1 },
                new TorrentView { Id = "aa02", Name = "made-up-film.mkv", State = "Seeding", Progress = 100, Complete = true, Queue = 2 },
                new TorrentView { Id = "aa03", Name = "Paused one", State = "Paused", Progress = 10, Queue = 0 },
                new TorrentView { Id = "aa04", Name = "No root", State = "Queued", Queue = 3 },
                new TorrentView { Id = "aa05", Name = "Broken", State = "Error", Progress = 3, Queue = 4 } };
            var roots = new Dictionary<string, string> { { "aa01", @"C:\Test\Downloads\Made.Up.Show.S01" }, { "aa02", @"C:\Test\Downloads\made-up-film.mkv" }, { "aa03", @"D:\Other\Paused one\" }, { "aa05", @"C:\Test\Downloads\Broken" } };
            var d = RemoteApi.FilesStatus(views, id => roots.ContainsKey(id) ? roots[id] : null, id => id == "aa03");
            var t = ((List<object>)d["torrents"]).Cast<Dictionary<string, object>>().ToList();
            Ok((int)d["count"] == 4 && t.Count == 4, "files-status: torrents without a place on disk are left out (" + t.Count + ")");
            Ok((string)t[0]["hash"] == "aa03" && (string)t[3]["hash"] == "aa02", "...unfinished first in queue order, then finished ones");
            var show = t.First(x => (string)x["hash"] == "aa01");
            Ok((string)show["name"] == "Made.Up.Show.S01" && (string)show["savePath"] == @"C:\Test\Downloads", "...the top-level folder's name and the folder it's in: " + show["savePath"]);
            Ok((string)show["status"] == "downloading" && (double)show["progress"] == 0.4568 && (long)show["eta"] == 90 && (long)show["downBps"] == 2048, "...status code, progress 0..1, eta and speed");
            var film = t.First(x => (string)x["hash"] == "aa02");
            Ok((string)film["name"] == "made-up-film.mkv" && (string)film["status"] == "seeding" && (double)film["progress"] == 1.0 && film["eta"] == null && (bool)film["complete"], "...a single-file torrent: the file itself, seeding, no eta");
            var p = t.First(x => (string)x["hash"] == "aa03");
            Ok((string)p["name"] == "Paused one" && (string)p["savePath"] == @"D:\Other" && (bool)p["paused"], "...a trailing backslash is fine; paused by you counts as paused");
            Ok((string)t.First(x => (string)x["hash"] == "aa05")["status"] == "error", "...errors have their code");
            var js = Family.Json(d); Ok(js.StartsWith("{\"count\":4,\"torrents\":[{\"hash\":\"aa03\",\"name\":\"Paused one\",\"savePath\":\"D:\\\\Other\""),"...the JSON shape: " + js.Substring(0, Math.Min(120, js.Length)));
            Ok(RemoteApi.FilesStatus(null, id => null, id => false)["count"].Equals(0), "no torrents: an empty list");
        }

        static void AppCopy115()
        {
            var bin = Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location));
            var exe = Path.Combine(bin, "HallowTorrents.exe");
            var dir = Path.Combine(Dir, "app115"); Directory.CreateDirectory(dir);
            var save = Path.Combine(dir, "made-up downloads"); Directory.CreateDirectory(save);
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"Dht\":false,\"Pex\":false,\"Lpd\":false,\"LegalSeen\":true,\"AddPublicTrackers\":false,\"SaveFolder\":" + Family.Json(save) + "}");
            File.WriteAllText(Path.Combine(dir, "fake-adapters.txt"), "eth|Ethernet|Realtek PCIe GbE|up|192.168.50.20|\nnl|NordLynx|NordLynx Tunnel|up|127.0.0.5|127.0.0.1\n");
            WriteVpn19(dir, true, true, false, false);
            var fp = new FakeVpnPipe(dir, l => "ok connecting");
            var psi = new ProcessStartInfo(exe, "--tray") { UseShellExecute = false, CreateNoWindow = true };
            psi.EnvironmentVariables["HALLOW_TORRENTS_TESTDIR"] = dir; psi.EnvironmentVariables["HALLOW_TORRENTS_FAKE"] = "1"; psi.EnvironmentVariables["HALLOW_TORRENTS_HEADLESS"] = "1";
            psi.EnvironmentVariables["HALLOW_TORRENTS_LOOPBACK_PUBLIC"] = "1";
            var app = Process.Start(psi);
            try
            {
                string r = null; for (int i = 0; i < 40 && (r == null || !r.StartsWith("ok")); i++) { Thread.Sleep(250); r = Cmd(exe, dir, "ping"); }
                Ok(r != null && r.Contains("\"version\":\"" + Program.Version + "\""), "1.15 test copy: ping " + r);
                r = Cmd(exe, dir, "files-status");
                Ok(r == "ok {\"count\":0,\"torrents\":[]}", "files-status with no torrents: " + r);
                var magnet = "magnet:?xt=urn:btih:4923456789abcdef0123456789abcdef01234567&dn=Made+Up+Show+S01&tr=udp%3A%2F%2F127.0.0.1%3A9%2Fannounce";
                var add = J(Cmd(exe, dir, "add " + magnet + " --direct"));
                Ok(add.ContainsKey("id"), "a made-up magnet is added: " + Family.Json(add));
                r = Cmd(exe, dir, "files-status"); var d = J(r);
                var t = d.ContainsKey("torrents") ? ((ArrayList)d["torrents"]).Cast<Dictionary<string, object>>().ToList() : new List<Dictionary<string, object>>();
                Ok(t.Count == 1 && (string)t[0]["name"] == "Made Up Show S01" && string.Equals(((string)t[0]["savePath"]).TrimEnd('\\'), save, StringComparison.OrdinalIgnoreCase), "pipe files-status: its name and save folder: " + r);
                Ok(t.Count == 1 && t[0].ContainsKey("status") && t[0].ContainsKey("progress") && t[0].ContainsKey("state") && t[0].ContainsKey("eta"), "...with state, status, progress and eta");
                Cmd(exe, dir, "pause 4923456789abcdef"); r = Cmd(exe, dir, "files-status");
                Ok(r.Contains("\"paused\":true") && r.Contains("\"status\":\"paused\""), "...paused after pause <hash>: " + r);
                Ok(Cmd(exe, dir, "files-status extra").StartsWith("ok {\"count\":1"), "...arguments are ignored (read only)");
            }
            finally { try { if (!app.HasExited) { Cmd(exe, dir, "quit"); if (!app.WaitForExit(5000)) app.Kill(); } } catch { } fp.Dispose(); }
        }
    }
}
