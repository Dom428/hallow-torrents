// Hallow Torrents 1.16 tests: Torrents on the phone (Hallow Remote 1.27) - "details <hash>", "remove <hash> [--files]" and
// "add-file <base64>". In-process with made-up torrents in the test folder (the Recycle Bin step goes to a stand-in, so nothing lands
// in your Recycle Bin), then over the pipe of a windowed test copy and the headless exe, both with the VPN not connected (adds wait).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonoTorrent;

namespace HallowTorrents.Tests
{
    public static partial class Run
    {
        static void V116Unit()
        {
            var files = Enumerable.Range(0, 205).Select(i => new FileView { Index = i, Path = @"Made Up Pack\part" + i + ".bin", Length = 1000 + i, Progress = i == 0 ? 50 : 0 }).ToList();
            var v = new TorrentView { Id = "ab12", Name = "Made Up Pack", State = "Downloading", Progress = 12.346, Size = 300000, Done = 37000, DownRate = 4096, UpRate = 512, Down = 37000, Up = 900,
                Ratio = 0.02432, Eta = TimeSpan.FromSeconds(64.4), Seeds = 3, Leechs = 7, AddedAt = "2026-11-30T09:15:00", Category = "Other", SavePath = @"C:\Made\Up\Downloads\", Files = files };
            var d = RemoteApi.DetailsOf(v, false, false);
            Ok((string)d["hash"] == "ab12" && (string)d["status"] == "downloading" && (double)d["progress"] == 0.1235 && (long)d["eta"] == 64, "1.16 details: hash, status code, progress 0..1, eta in seconds");
            Ok((long)d["size"] == 300000 && (long)d["done"] == 37000 && (long)d["down"] == 4096 && (long)d["up"] == 512 && (double)d["ratio"] == 0.024 && (int)d["peers"] == 7 && (int)d["seeds"] == 3, "...size, done, speeds, ratio, peers and seeds");
            Ok((string)d["added"] == "2026-11-30T09:15:00" && (string)d["category"] == "Other", "...added (local time) and category");
            Ok((string)d["folder"] == "Downloads" && !Family.Json(d).Contains(@"Made\\Up"), "...the save folder's last name only, never the full path: " + d["folder"]);
            var fl = ((List<object>)d["files"]).Cast<Dictionary<string, object>>().ToList();
            Ok(fl.Count == 200 && (int)d["moreFiles"] == 5, "...the first 200 files, plus moreFiles: " + fl.Count + " + " + d["moreFiles"]);
            Ok((string)fl[0]["name"] == "Made Up Pack/part0.bin" && (long)fl[0]["size"] == 1000 && (double)fl[0]["progress"] == 0.5, "...each file: its path inside the torrent, size, progress 0..1");
            var done = RemoteApi.DetailsOf(new TorrentView { Id = "cd34", Name = "Done one", State = "Seeding", Progress = 100, Complete = true, Size = 10, SavePath = @"D:\", Eta = TimeSpan.FromSeconds(5),
                Files = new List<FileView> { new FileView { Path = "a.bin", Length = 10, Progress = 0 } } }, false, false);
            Ok(done["eta"] == null && (double)done["progress"] == 1.0 && (long)done["done"] == 10 && !done.ContainsKey("moreFiles") && (double)((Dictionary<string, object>)((List<object>)done["files"])[0])["progress"] == 1.0, "...finished: no eta, everything done, no moreFiles");
            Ok((string)done["folder"] == "D", "...a drive root's folder is just its letter: " + done["folder"]);
            var p = RemoteApi.DetailsOf(new TorrentView { Id = "ef56", Name = "P", State = "Paused" }, true, true);
            Ok((bool)p["paused"] && !(bool)p["vpnLocked"] && ((List<object>)p["files"]).Count == 0 && p["folder"] == null, "...paused by you (not VPN-locked), no files yet (a magnet), no folder");
            // what counts as a .torrent
            Ok(!RemoteApi.IsTorrent(null) && !RemoteApi.IsTorrent(new byte[0]) && !RemoteApi.IsTorrent(Encoding.ASCII.GetBytes("i42e")) && !RemoteApi.IsTorrent(Encoding.ASCII.GetBytes("d3:foo3:bare"))
                && !RemoteApi.IsTorrent(Encoding.ASCII.GetBytes("<html>not a torrent</html>")) && !RemoteApi.IsTorrent(Encoding.ASCII.GetBytes("d4:infod")), "IsTorrent: empty, an integer, a dictionary without info, HTML and a cut-off file are not .torrent files");
            // argument parsing before anything is decoded
            Ok(RemoteApi.AddFile(null, "", null) == "error usage: add-file <base64 of the .torrent file> [--category <name>]", "add-file without data: usage");
            Ok(RemoteApi.AddFile(null, "ZGU= --category", null) == "error --category needs a name", "add-file --category without a name");
            Ok(RemoteApi.AddFile(null, "ZGU= --direct", null).StartsWith("error usage"), "add-file with an unknown option: usage");
            Ok(RemoteApi.AddFile(null, "not*base64!", null) == "error that isn't a .torrent file", "add-file with something that isn't base64: not a .torrent");
            Ok(RemoteApi.AddFile(null, Convert.ToBase64String(Encoding.ASCII.GetBytes("d3:foo3:bare")), null) == "error that isn't a .torrent file", "add-file with bencode that isn't a torrent: not a .torrent");
            Ok(RemoteApi.AddFile(null, new string('A', (RemoteApi.MaxTorrentFile / 3 + 2) * 4), null) == "error that .torrent file is too big (4 MB at most)", "add-file over 4 MB: too big (before decoding)");
            Ok(RemoteApi.Remove(null, "") == "error usage: remove <hash> [--files] (files go to the Recycle Bin)" && RemoteApi.Remove(null, "--files").StartsWith("error usage"), "remove without a hash: usage");
        }

        // a made-up torrent of made-up files: (its bytes, its id)
        static async Task<Tuple<byte[], string>> MadeUpTorrent(string root, string name, int files)
        {
            var src = Path.Combine(root, "src", name); Directory.CreateDirectory(src);
            for (int i = 0; i < files; i++) File.WriteAllBytes(Path.Combine(src, "part" + i + ".bin"), Enumerable.Range(0, 40000 + i).Select(b => (byte)(b * 13 + i + name.Length)).ToArray());
            var tf = Path.Combine(root, name + ".torrent"); var cr = new TorrentCreator(TorrentType.V1Only) { PieceLength = 32 * 1024 }; cr.Announces.Add(new List<string> { "http://127.0.0.1:9/announce" });
            if (files == 1) await cr.CreateAsync(new TorrentFileSource(Path.Combine(src, "part0.bin")), tf); else await cr.CreateAsync(new TorrentFileSource(src), tf);
            var bytes = File.ReadAllBytes(tf); var t = Torrent.Load(tf);
            return Tuple.Create(bytes, Core.IdOf(t.InfoHashes));
        }

        static async Task Core116()
        {
            var root = Path.Combine(Dir, "core116"); Directory.CreateDirectory(root);
            var dl = Path.Combine(root, "made-up downloads");
            var s = TestSettings(FreePort(), dl); s.Categories.Add(new Category { Name = "Made Up Cat" });
            var core = new Core(Path.Combine(root, "core"), () => s);
            var recycled = new List<string>(); Core.RecycleStandIn = path => { lock (recycled) recycled.Add(path); };
            try
            {
                var a = await MadeUpTorrent(root, "Made Up Pack", 3); var b = await MadeUpTorrent(root, "made-up-single", 1);
                var added = new List<Entry>();
                var r = RemoteApi.Pipe("add-file", Convert.ToBase64String(a.Item1) + " --category made up cat", core, null, x => added.Add(x));
                var j = J(r);
                Ok(r.StartsWith("ok ") && (string)j["id"] == a.Item2 && (bool)j["asking"] == false && (string)j["category"] == "Made Up Cat" && (bool)j["vpnLocked"], "add-file: added straight in, the category's own spelling, waits for the VPN: " + r);
                Ok(added.Count == 1 && added[0].Id == a.Item2 && core.Get(a.Item2) != null && core.Get(a.Item2).Name == "Made Up Pack", "...in the list, and the app was told (its notice / log)");
                Ok(!Directory.GetFiles(Path.Combine(root, "core"), "incoming-*", SearchOption.AllDirectories).Any(), "...no temporary incoming file left behind");
                Ok(RemoteApi.Pipe("add-file", Convert.ToBase64String(a.Item1), core, null) == "error That torrent is already in the list.", "add-file twice: already in the list");
                Ok(RemoteApi.Pipe("add-file", Convert.ToBase64String(b.Item1) + " --category Nope", core, null).StartsWith("error no category called Nope"), "add-file with an unknown category: says so, nothing added");
                Ok(core.Get(b.Item2) == null, "...really nothing added");
                var bad = a.Item1.Take(a.Item1.Length / 2).ToArray();
                Ok(RemoteApi.Pipe("add-file", Convert.ToBase64String(bad), core, null) == "error that isn't a .torrent file", "a cut-off .torrent: not a .torrent");
                r = RemoteApi.Pipe("add-file", Convert.ToBase64String(b.Item1), core, null);
                Ok(J(r).ContainsKey("id") && (string)J(r)["id"] == b.Item2, "a second (single-file) torrent, no category: " + r);

                // details
                r = RemoteApi.Pipe("details", a.Item2.Substring(0, 10).ToUpperInvariant(), core, null); j = J(r);
                Ok(r.StartsWith("ok ") && (string)j["hash"] == a.Item2 && (string)j["name"] == "Made Up Pack" && (string)j["category"] == "Made Up Cat", "details by the start of the hash (any case): " + (r.Length > 160 ? r.Substring(0, 160) : r));
                Ok((string)j["folder"] == "made-up downloads" && !r.Contains(root.Replace("\\", "\\\\")) && !r.Contains("savePath"), "...the save folder's last name only, no full path anywhere");
                var jf = ((ArrayList)j["files"]).Cast<Dictionary<string, object>>().ToList();
                Ok(jf.Count == 3 && jf.All(f => ((string)f["name"]).StartsWith("part")) && jf.All(f => f.ContainsKey("size") && f.ContainsKey("progress")), "...its 3 files with paths inside the torrent: " + string.Join(", ", jf.Select(f => f["name"])));
                Ok(j.ContainsKey("eta") && j["eta"] == null && j.ContainsKey("peers") && j.ContainsKey("seeds") && j.ContainsKey("ratio") && j.ContainsKey("added") && j.ContainsKey("state") && j.ContainsKey("status") && j.ContainsKey("up") && j.ContainsKey("down") && j.ContainsKey("done") && j.ContainsKey("size"), "...every field the contract names");
                Ok(j.ContainsKey("engine") && j.ContainsKey("trackers") && j.ContainsKey("dht"), "...1.10's engine fields are still there (trackers, dht)");
                Ok(RemoteApi.Pipe("details", "0123456789abcdef", core, null) == "error no torrent with that hash" && RemoteApi.Pipe("details", "xyz", core, null) == "error give the torrent's info hash (from list)" && RemoteApi.Pipe("details", "", core, null).StartsWith("error usage"), "details: unknown, not a hash, none");

                // remove: from the list only, then with --files to the (stand-in) Recycle Bin
                var bFile = Path.Combine(dl, "part0.bin"); Directory.CreateDirectory(dl); File.WriteAllText(bFile, "made up");
                var packDir = Path.Combine(dl, "Made Up Pack"); Directory.CreateDirectory(packDir); File.WriteAllText(Path.Combine(packDir, "part0.bin"), "made up");
                r = RemoteApi.Pipe("remove", b.Item2, core, null);
                Ok(r == "ok {\"hash\":\"" + b.Item2 + "\",\"removed\":true,\"files\":false}" && core.Get(b.Item2) == null && File.Exists(bFile) && recycled.Count == 0, "remove: out of the list, its file stays where it is: " + r);
                Ok(RemoteApi.Pipe("remove", b.Item2, core, null) == "error no torrent with that hash", "remove again: no torrent with that hash");
                r = RemoteApi.Pipe("remove", a.Item2.Substring(0, 12) + " --files", core, null);
                Ok(r == "ok {\"hash\":\"" + a.Item2 + "\",\"removed\":true,\"files\":true}" && core.Get(a.Item2) == null, "remove --files: out of the list: " + r);
                Ok(recycled.Count == 1 && string.Equals(recycled[0], packDir, StringComparison.OrdinalIgnoreCase) && Directory.Exists(packDir), "...its folder went to the Recycle Bin (the stand-in here - nothing is deleted for good): " + string.Join(", ", recycled));
                Ok(new Core(Path.Combine(root, "core"), () => s).Entries.Count == 0, "...the list is saved");
            }
            finally { Core.RecycleStandIn = null; core.Dispose(); }
        }

        // the pipe line itself, sent like Hallow Remote does (not through --cmd, which can't carry megabytes)
        static string PipeLine(string dir, string line, int ms)
        {
            var name = "HallowFamily.Torrents." + Environment.UserName + ".test-" + Path.GetFileName(dir.TrimEnd('\\'));
            try
            {
                using (var c = new NamedPipeClientStream(".", name, PipeDirection.InOut))
                {
                    c.Connect(3000); var b = new UTF8Encoding(false).GetBytes(line + "\n"); c.Write(b, 0, b.Length); c.Flush();
                    using (var rd = new StreamReader(c, new UTF8Encoding(false))) { var t = rd.ReadLineAsync(); return t.Wait(ms) ? t.Result : null; }
                }
            }
            catch (Exception e) { return "exception " + e.Message; }
        }

        static void AppCopy116()
        {
            var bin = Path.GetDirectoryName(Path.GetDirectoryName(typeof(Run).Assembly.Location));
            var exe = Path.Combine(bin, "HallowTorrents.exe"); var hexe = Path.Combine(bin, "HallowTorrentsHeadless.exe");
            var made = Path.Combine(Dir, "made116"); Directory.CreateDirectory(made);
            var t = MadeUpTorrent(made, "Made Up Phone Pack", 2).Result; var t2 = MadeUpTorrent(made, "Made Up Second", 1).Result;
            // a valid .torrent padded to about 3 MB (an extra top-level key - the info hash is the same), and one over 4 MB
            Func<int, byte[]> padded = n => { var pre = t2.Item1.Take(t2.Item1.Length - 1).ToArray(); var pad = Encoding.ASCII.GetBytes("5:x-pad" + n + ":"); return pre.Concat(pad).Concat(Enumerable.Repeat((byte)'a', n)).Concat(new[] { (byte)'e' }).ToArray(); };
            var big = padded(3 * 1024 * 1024); var tooBig = padded(4 * 1024 * 1024 + 10);
            Ok(RemoteApi.IsTorrent(big) && !RemoteApi.IsTorrent(tooBig), "a 3 MB made-up .torrent still reads, one over 4 MB doesn't");
            foreach (var headless in new[] { false, true })
            {
                var label = headless ? "1.16 headless copy" : "1.16 app copy";
                var dir = Path.Combine(Dir, headless ? "headless116" : "app116"); Directory.CreateDirectory(dir);
                var save = Path.Combine(dir, "made-up downloads"); Directory.CreateDirectory(save);
                File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"Dht\":false,\"Pex\":false,\"Lpd\":false,\"LegalSeen\":true,\"AddPublicTrackers\":false,\"VpnAuto\":false,\"SaveFolder\":" + Family.Json(save) + ",\"Categories\":[{\"Name\":\"Made Up Cat\"}]}");
                File.WriteAllText(Path.Combine(dir, "fake-adapters.txt"), "eth|Ethernet|Realtek PCIe GbE|up|192.168.50.20|\n");
                WriteVpn19(dir, false, null, false, false);
                var psi = headless ? new ProcessStartInfo(hexe) : new ProcessStartInfo(exe, "--tray"); psi.UseShellExecute = false; psi.CreateNoWindow = true;
                psi.EnvironmentVariables["HALLOW_TORRENTS_TESTDIR"] = dir; psi.EnvironmentVariables["HALLOW_TORRENTS_FAKE"] = "1"; psi.EnvironmentVariables["HALLOW_TORRENTS_LOOPBACK_PUBLIC"] = "1";
                if (!headless) psi.EnvironmentVariables["HALLOW_TORRENTS_HEADLESS"] = "1";
                var app = Process.Start(psi);
                try
                {
                    string r = null; for (int i = 0; i < 60 && (r == null || !r.StartsWith("ok")); i++) { Thread.Sleep(250); r = Cmd(exe, dir, "ping"); }
                    Ok(r != null && r.Contains("\"version\":\"" + BuildInfo.Version + "\""), label + ": ping " + r);
                    r = PipeLine(dir, "add-file " + Convert.ToBase64String(t.Item1) + " --category Made Up Cat", 10000); var j = J(r);
                    Ok(j.ContainsKey("id") && (string)j["id"] == t.Item2 && (string)j["category"] == "Made Up Cat" && (bool)j["vpnLocked"] && (bool)j["asking"] == false, label + ": add-file over the pipe, waits for the VPN: " + r);
                    Ok(PipeLine(dir, "add-file " + Convert.ToBase64String(Encoding.UTF8.GetBytes("<html>nope</html>")), 10000) == "error that isn't a .torrent file", label + ": add-file of something else: not a .torrent");
                    var sw = Stopwatch.StartNew(); r = PipeLine(dir, "add-file " + Convert.ToBase64String(big), 15000);
                    Ok(J(r).ContainsKey("id") && (string)J(r)["id"] == t2.Item2, label + ": a 3 MB .torrent over the pipe (" + sw.ElapsedMilliseconds + " ms): " + r);
                    Ok(PipeLine(dir, "add-file " + Convert.ToBase64String(tooBig), 15000) == "error that .torrent file is too big (4 MB at most)", label + ": over 4 MB: too big");
                    r = Cmd(exe, dir, "list"); Ok(r.Contains("\"count\":2") && r.Contains("\"eta\":"), label + ": list has both, with eta");
                    r = Cmd(exe, dir, "details " + t.Item2.Substring(0, 8)); j = J(r);
                    Ok(j.ContainsKey("files") && ((ArrayList)j["files"]).Count == 2 && (string)j["folder"] == "made-up downloads" && (string)j["status"] == "waiting-vpn" && (string)j["state"] == "Waiting for VPN" && !r.Contains(dir.Replace("\\", "\\\\")), label + ": details - its files, the folder's name only, waiting for the VPN: " + (r.Length > 200 ? r.Substring(0, 200) : r));
                    var packDir = Path.Combine(save, "Made Up Phone Pack"); Directory.CreateDirectory(packDir); File.WriteAllText(Path.Combine(packDir, "part0.bin"), "made up");
                    r = Cmd(exe, dir, "remove " + t.Item2);
                    Ok(r == "ok {\"hash\":\"" + t.Item2 + "\",\"removed\":true,\"files\":false}" && File.Exists(Path.Combine(packDir, "part0.bin")), label + ": remove (from the list only - its files stay): " + r);
                    Ok(Cmd(exe, dir, "remove " + t.Item2) == "error no torrent with that hash" && Cmd(exe, dir, "remove").StartsWith("error usage"), label + ": remove again / without a hash");
                    // (remove --files over the pipe would use the real Recycle Bin - it's the same Core.Remove the in-process test covers with a stand-in)
                    r = Cmd(exe, dir, "list"); Ok(r.Contains("\"count\":1") && r.Contains(t2.Item2), label + ": one left in the list");
                    var st = J(Cmd(exe, dir, "status")); Ok(st.ContainsKey("total") && Convert.ToInt32(st["total"]) == 1, label + ": status counts it");
                }
                finally { try { if (!app.HasExited) { Cmd(exe, dir, "quit"); if (!app.WaitForExit(8000)) app.Kill(); } } catch { } }
            }
        }
    }
}
