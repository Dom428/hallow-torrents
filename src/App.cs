// Hallow Torrents - a game-aware torrent client on MonoTorrent that only ever runs over your VPN.
//   * VPN required: torrents run only while Hallow VPN says connected (or the VPN adapter you picked is up), and every socket is bound
//     to the VPN's IP. If the VPN drops or its IP changes, the engine is stopped within a second. There is no way to turn this off.
//   * Game-aware: while a game runs (Delta Force, Discovery, Hallow Hub's playing state, your own list) it pauses everything or
//     limits the speed, and goes back afterwards.
//   * Safety: finished downloads are scanned by Microsoft Defender (Idle priority), suspicious files are flagged, nothing is ever
//     opened by itself. Optional media library hand-off with Jellyfin-friendly names.
//   * The family link: pipe (ping, status, add, pause-all, resume-all, menu, open, invoke, quit), status.json, Hub's Hallow icon.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("Hallow Torrents")]
[assembly: AssemblyProduct("Hallow Torrents")]
[assembly: AssemblyDescription("A game-aware torrent client that only runs over your VPN")]
[assembly: AssemblyVersion(HallowTorrents.BuildInfo.FileVersion)]
[assembly: AssemblyFileVersion(HallowTorrents.BuildInfo.FileVersion)]

namespace HallowTorrents
{
    public static class Program
    {
        public const string Version = BuildInfo.Version;
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);

        [STAThread]
        public static void Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) { Environment.Exit(Family.RunCmd(ci + 1 < args.Length ? args[ci + 1] : "")); return; }
            // v1.4: NAS / headless mode - the engine, the pipe and the Web API / web interface with no window or tray (HeadlessHost.cs;
            // HallowTorrentsHeadless.exe is the same thing without WPF)
            if (args.Contains("--headless")) { Environment.Exit(HeadlessHost.Run(args)); return; }
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && si + 1 < args.Length)
            {
                Snap.On = true; TorSettings.Frozen = true;
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                SnapShots.All(sa, args[si + 1]); return;
            }
            // a .torrent path or magnet link (double-click / the browser): hand it to the running copy, or open with it
            var item = args.FirstOrDefault(a => !a.StartsWith("--") && (a.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase) || a.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase)));
            var leaf = TorSettings.TestDir != null ? "Test" + Path.GetFileName(TorSettings.TestDir.TrimEnd('\\')) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowTorrents" + leaf, out created);
            var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\HallowTorrentsShow" + leaf);
            if (!created)
            {
                if (item != null) { for (int i = 0; i < 20; i++) { var r = Family.Send("Torrents", "add " + item, 5000); if (r != null) break; Thread.Sleep(250); } }
                else showEvent.Set();
                return;
            }
            Crash.Install();
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception); e.Handled = true; Environment.Exit(1); };
            var c = new Controller(args.Contains("--tray") || item != null && args.Contains("--tray"));
            new Thread(() => { while (showEvent.WaitOne()) app.Dispatcher.BeginInvoke(new Action(() => c.ShowMain(null))); }) { IsBackground = true }.Start();
            if (item != null) app.Dispatcher.BeginInvoke(new Action(() => c.AddFromOutside(item)), DispatcherPriority.ApplicationIdle);
            app.Run();
            GC.KeepAlive(mutex);
        }

        public static string AccentHex = Accent.Default;
        // the family console look; light = from settings + theme.json + Windows (Mode.Resolve), or forced (--snap)
        public static void LoadTheme(Application app, bool? light = null)
        {
            var st = TorSettings.Load();
            AccentHex = Accent.Current(st.UseHallowAccent);
            Mode.IsLight = light ?? Mode.Resolve(st.Mode, Accent.ReadMode(), Mode.Sys);
            var x = Res("HallowTorrents.Theme.xaml");
            if (Mode.IsLight) x = Mode.LightTheme(x, AccentHex);
            app.Resources.MergedDictionaries.Clear();
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Accent.ApplyTo(x, Mode.IsLight ? AccentHex : Ui.Readable(AccentHex))));
        }
        static string Res(string name) { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)) using (var r = new StreamReader(s)) return r.ReadToEnd(); }
    }

    public partial class Controller
    {
        public TorSettings S = TorSettings.Load();
        public readonly bool SnapMode;
        readonly Dispatcher ui;
        public Core Core; public VpnWatch Watch;
        MainWindow main; WF.NotifyIcon tray; bool hubHosts, hubLists, quitting, balloonOwn;
        readonly List<string> log = new List<string>();
        public string Game; public VpnState Vpn = new VpnState { Message = "Checking the VPN..." };
        public event Action Ticked;
        FileSystemWatcher accentWatch; DispatcherTimer modePoll;
        public IReg Reg = TorSettings.TestDir != null ? (IReg)new FakeReg() : new RealReg();
        public List<TorrentView> SnapViews;   // --snap: made-up torrents
        public Rss Rss;                       // v1.1: RSS auto-download (over the VPN only)
        public SearchEngine Search;           // v1.3: search through your Prowlarr / Jackett / Torznab feeds (over the VPN only)
        public SearchOutcome SnapSearch;      // --snap: made-up results
        public Stats SnapStats; public int SnapRanges;   // --snap: made-up statistics
        public SpeedReport SnapSpeed; public DrillReport SnapDrill; public string SnapTripped;   // --snap: a made-up speed test / leak drill / watchdog alert
        public Stats StatsNow { get { return SnapMode ? SnapStats : Core.Stats; } }

        public Controller(bool trayOnly, bool snapMode = false)
        {
            SnapMode = snapMode; ui = Dispatcher.CurrentDispatcher;
            if (snapMode) return;
            S.Save();
            Core = new Core(TorSettings.Dir, () => S); Core.Log += Log; Core.Completed += x => Task.Run(() => Finished(x));
            Rss = new Rss(Core, TorSettings.Dir); Rss.Log += Log; Rss.Notify += (t, m) => ui.BeginInvoke(new Action(() => { Notify(t, m); var h = Ticked; if (h != null) h(); }));
            Search = new SearchEngine(Core, Rss, TorSettings.Dir); Search.Log += Log; CleanSearchTemp();
            var rt = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; rt.Tick += (s, e) => KickRss(); rt.Start();
            var bt = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) }; bt.Tick += (s, e) => CheckBlocklist(); bt.Start();
            INetworks nets = TorSettings.Fake ? (INetworks)new FakeNetworks(Path.Combine(TorSettings.Dir, "fake-adapters.txt")) : new RealNetworks();
            Watch = new VpnWatch(() => S, nets, !TorSettings.Fake);
            Watch.Changed += (o, n) => VpnChanged(n);
            Auto.Log += Log;   // v1.9: VPN on demand
            Family.Serve("Torrents", Command);
            // v1.2: the qBittorrent-compatible Web API (off unless you turned it on, with a username and password)
            Api = new QbitApi(Core, () => S, a => RunOnUi(() => { a(); S.Fix(); S.Save(); }));
            Api.Log += Log; Api.Search = Search;
            // v1.4: the web interface on the same server (off unless you switch it on, and only while the Web API runs)
            Api.Ui = new WebUi(Api, () => S) { ConnectVpn = ConnectVpn, Game = () => Game, VpnText = () => Vpn.Ok ? "Connected (" + (Vpn.Server ?? Vpn.Adapter) + ")" : Vpn.Message };
            WebApi = new ApiServer(Api); ApplyApi();
            // v1.5: the socket watchdog, the speed test and the leak drill (Proof.cs)
            Proof = new Proof(Core, () => S, () => Vpn, () => ApiRunning, Log);
            Proof.Alert += reason => ui.BeginInvoke(new Action(() =>
            {
                Notify("Torrents stopped by the socket watchdog", "A socket outside the VPN was found, so everything was stopped at once. Open Hallow Torrents to see it.");
                WriteStatus(); var h = Ticked; if (h != null) h();
            }));
            Proof.Start();
            // v1.6: Send to Jellyfin (finished downloads to the NAS folder, Jellyfin told)
            Nas = new Nas(Core, () => S, Log); Nas.Start();
            SetupPictures();   // v1.17: posters and banners for the list (Pictures117.cs, List117.cs)
            Watch.Start();
            var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tick.Tick += (s, e) => Tick(); tick.Start();
            var gt = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; gt.Tick += (s, e) => CheckGame(); gt.Start();
            var wf = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; wf.Tick += (s, e) => CheckWatchFolder(); wf.Start();
            if (!TorSettings.Headless)
            {
                SetupTray();
                var ht = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; ht.Tick += (s, e) => CheckHost(); ht.Start(); CheckHost();
                accentWatch = Accent.Watch(() => ui.BeginInvoke(new Action(() => ApplyTheme(false))));
                modePoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; modePoll.Tick += (s, e) => ApplyTheme(false); modePoll.Start();
                if (TorSettings.TestDir == null || Environment.GetEnvironmentVariable("HALLOW_TORRENTS_API") != null)
                {
                    var upd = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
                    upd.Tick += (s, e) => { upd.Interval = TimeSpan.FromHours(6); DateTime last; if (!DateTime.TryParse(S.LastUpdateCheck, out last) || (DateTime.Now - last).TotalHours >= 24) CheckForUpdate(false); };
                    upd.Start();
                }
                ui.BeginInvoke(new Action(ShowCrashNotice), DispatcherPriority.ApplicationIdle);
            }
            // anything that finished while we weren't looking (scan / hand-off interrupted) - pick it up again
            foreach (var x in Core.Entries.Where(e => e.CompletedAt != null && (e.Scan == "waiting" || e.Scan == "scanning"))) { var xx = x; Task.Run(() => Finished(xx)); }
            CheckGame(); WriteStatus();
            var st = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; st.Tick += (s, e) => WriteStatus(); st.Start();
            if (!trayOnly && !TorSettings.Headless) ShowMain(null);
        }
        void Log(string s) { lock (log) { log.Add(DateTime.Now.ToString("HH:mm:ss") + " " + s); if (log.Count > 120) log.RemoveAt(0); } }
        void RunOnUi(Action a) { if (ui.CheckAccess()) a(); else ui.Invoke(a, TimeSpan.FromSeconds(5)); }

        // ---------------- v1.5: proof (the socket watchdog, the speed test, the leak drill)
        public Proof Proof;
        public Nas Nas;   // v1.6
        public Nas SnapNas;   // --snap: made-up queue
        public Nas NasNow { get { return SnapMode ? SnapNas : Nas; } }
        // the watchdog's red alert: "Resume" after you checked - the engine is built again on the VPN (if it's up)
        public void ResumeAfterWatchdog()
        {
            if (SnapMode || Core.Tripped == null) return;
            Core.ClearTrip(); var v = Vpn; Task.Run(() => { try { Core.SetVpn(v).Wait(10000); } catch (Exception e) { Log("engine: " + e.Message); } ui.BeginInvoke(new Action(() => { WriteStatus(); var h = Ticked; if (h != null) h(); })); });
        }

        // ---------------- v1.2: the Web API for Radarr / Sonarr / Prowlarr
        public QbitApi Api; public ApiServer WebApi;
        public string ApiStatus = "Off.";   // what Settings shows
        public bool ApiRunning { get { return SnapMode ? S.ApiOn : WebApi != null && WebApi.Running; } }
        public string ApplyApi()
        {
            if (SnapMode || WebApi == null) return null;
            WebApi.Stop();
            string err = null;
            if (!S.ApiOn) ApiStatus = "Off.";
            else if (string.IsNullOrWhiteSpace(S.ApiUser) || string.IsNullOrEmpty(S.ApiPassHash)) { err = "Set a username and password first - it stays off without them."; ApiStatus = err; }
            else { err = WebApi.Start(S.ApiBind, S.ApiPort); ApiStatus = err == null ? "Running on http://" + S.ApiBind + ":" + S.ApiPort + " - sign-in required." + (S.WebUiOn ? " Web interface: http://" + S.ApiBind + ":" + S.ApiPort + "/ui/" : "") : "Not running: " + err; }
            Log("webapi: " + ApiStatus); WriteStatus();
            return err;
        }

        // ---------------- the VPN (on the watch thread: the engine is stopped right here, not on the UI thread)
        void VpnChanged(VpnState n)
        {
            var was = Vpn; Vpn = n;
            Log("vpn: " + (n.Ok ? "up " + n.Ip + " (" + n.Adapter + ")" : "down - " + n.Message));
            try { Core.SetVpn(n).Wait(5000); } catch (Exception e) { Log("engine: " + e.GetBaseException().Message); }
            ui.BeginInvoke(new Action(() =>
            {
                if (was.Ok && !n.Ok && n.NotP2p && Core.Entries.Any(x => !x.UserPaused)) Notify("Torrents paused: not a P2P server", "Hallow VPN moved to a server that isn't for P2P. Torrents wait for a P2P server (\"P2P servers only\" is on).");
                else if (was.Ok && !n.Ok && Core.Entries.Any(x => !x.UserPaused)) Notify("Torrents stopped: the VPN dropped", "Everything is stopped until your VPN is back. Nothing went out over your normal connection.");
                if (n.Ok && Core.EngineUp) { KickRss(); CheckBlocklist(); }
                if (n.Ok && !was.Ok && Core.EngineUp && PicSources.OnlineUsable(S)) PicturesSourceChanged();   // 1.17.1: posters online again
                WriteStatus(); var h = Ticked; if (h != null) h();
            }));
        }
        public bool Locked { get { return SnapMode ? SnapLocked : !Core.EngineUp; } }
        public bool SnapLocked;
        // ---------------- v1.9: VPN on demand (VpnAuto.cs) - before the requirement, never instead of it
        public VpnAuto Auto = new VpnAuto();
        public string SnapAuto; public bool SnapNotP2p, SnapKillOff;   // --snap: a made-up auto-connect line / P2P hold / kill switch tip
        public Dictionary<string, object> HallowStatus { get { return Watch == null ? null : Watch.Hallow; } }
        int autoBusy; string autoKey;
        void AutoTick()
        {
            if (SnapMode || Watch == null || Interlocked.Exchange(ref autoBusy, 1) == 1) return;
            var inp = new VpnAuto.Inputs { On = VpnAuto.On(S), InGames = S.VpnAutoInGames, Source = S.VpnSource, VpnOk = Vpn.Ok, NotP2p = Vpn.NotP2p, Work = VpnAuto.Work(Core), Game = Game, Drill = Proof != null && Proof.Drill.Running };
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    inp.Hallow = Watch.Hallow; inp.HallowRunning = inp.On && inp.Source == "hallow" && !inp.VpnOk && Watch.HallowRunning;
                    Auto.Step(DateTime.Now, inp);
                    var k = Auto.State + "|" + Auto.Text;
                    if (k != autoKey) { autoKey = k; ui.BeginInvoke(new Action(() => { WriteStatus(); var h = Ticked; if (h != null) h(); })); }
                }
                catch (Exception e) { Log("vpn auto: " + e.Message); }
                finally { Interlocked.Exchange(ref autoBusy, 0); }
            });
        }
        public string SwitchP2p() { if (SnapMode) return null; Auto.Reset(); return Auto.SwitchP2p(HallowStatus, Watch.HallowRunning); }
        public string ConnectVpn()
        {
            if (SnapMode) return null;
            Auto.Reset();   // 1.9: you acted - auto-connect starts again from try 1
            var r = Family.Send("VPN", VpnAuto.P2pOnly(S) ? VpnAuto.Command : "connect fastest", 5000);
            if (r == null) return "Hallow VPN isn't running. Start it (or connect your own VPN app) and torrents start by themselves.";
            var e = Family.Error(r, null); return e == null ? null : "Hallow VPN: " + e;
        }

        // ---------------- every second: totals, limits (settings + schedule + game), the queue, finished downloads
        bool ticking;
        void Tick()
        {
            if (quitting || ticking) return;
            var gameLimit = Game != null && S.GameMode == "limit" ? S.GameKBps : 0;
            var rule = S.ScheduleOn ? Scheduler.Active(S.Schedule, DateTime.Now) : null;
            Core.LimitDown = Scheduler.Min(S.DownKBps, rule == null ? 0 : rule.DownKBps, gameLimit, SlowModes.Down(S));   // 1.19: + slow mode
            Core.LimitUp = Scheduler.Min(S.UpKBps, rule == null ? 0 : rule.UpKBps, gameLimit, SlowModes.Up(S));
            Core.GameHold = Game != null && S.GameMode == "pause";
            Core.Gaming = Game != null && S.GameMode == "limit";   // v1.5: the light "while gaming" profile
            ticking = true;
            Task.Run(async () => { try { await Core.Tick().ConfigureAwait(false); } catch (Exception e) { Log("tick: " + e.Message); } })
                .ContinueWith(t => ui.BeginInvoke(new Action(() => { ticking = false; var h = Ticked; if (h != null) h(); })));
            if (++saveCount % 15 == 0) Task.Run(() => Core.Save());
            AutoTick();   // v1.9
        }
        int saveCount;
        void CheckGame()
        {
            if (quitting) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string g = null; try { g = Games.Running(S.ExtraGames); } catch { }
                ui.BeginInvoke(new Action(() =>
                {
                    if (g == Game) return;
                    var was = Game; Game = g; Log("game: " + (g ?? "none"));
                    if (S.GameMode != "off" && (g == null) != (was == null)) { Core.GameHold = g != null && S.GameMode == "pause"; Core.Kick(); WriteStatus(); var h = Ticked; if (h != null) h(); }
                }));
            });
        }
        void CheckWatchFolder()
        {
            var d = S.WatchFolder; if (string.IsNullOrWhiteSpace(d) || !Directory.Exists(d)) return;
            try
            {
                foreach (var f in Directory.GetFiles(d, "*.torrent"))
                {
                    if ((DateTime.Now - File.GetLastWriteTime(f)).TotalSeconds < 2) continue;   // still being written
                    string err; var x = Core.AddTorrentFile(f, null, null, null, true, out err);
                    var done = f + (x != null ? ".added" : ".failed"); try { if (File.Exists(done)) done = f + "." + DateTime.Now.Ticks + (x != null ? ".added" : ".failed"); File.Move(f, done); } catch { }
                    Log("watch folder: " + Path.GetFileName(f) + " " + (x != null ? "added" : err));
                    if (x != null) Notify("Added from your watch folder", x.Name);
                }
            }
            catch (Exception e) { Log("watch folder: " + e.Message); }
        }
        async Task Finished(Entry x)
        {
            try { await Finish.Run(Core, x, S, (t, m) => ui.BeginInvoke(new Action(() => Notify(t, m)))).ConfigureAwait(false); }
            catch (Exception e) { Log("finish: " + e.Message); }
            try { if (Nas != null) Nas.Consider(x); } catch (Exception e) { Log("nas: " + e.Message); }   // v1.6: after Defender's scan
            ui.BeginInvoke(new Action(() => { var h = Ticked; if (h != null) h(); }));
            if (x.Scan != "threats" && (x.Flags == null || x.Flags.Count == 0)) ui.BeginInvoke(new Action(() => NotifyFinished(x)));   // 1.18: with its poster (FinishToast118.cs)
        }
        public Task SendToLibrary(string id)
        {
            var x = Core.Get(id); var c = x == null ? null : S.Cat(x.Category);
            if (x == null || c == null || string.IsNullOrWhiteSpace(c.LibraryFolder)) { Say("Set a library folder for its category in Settings first."); return Task.FromResult(0); }
            return Task.Run(async () => { x.Handoff = await Finish.Send(Core, x, c).ConfigureAwait(false); Core.Save(); ui.BeginInvoke(new Action(() => { Say(x.Handoff); var h = Ticked; if (h != null) h(); })); });
        }
        public void ScanAgain(string id)
        {
            var x = Core.Get(id); if (x == null) return;
            Task.Run(() => { x.Scan = "scanning"; var r = DefenderScan.Run(Core.RootOf(id)); x.Scan = r[0]; x.ScanText = r[1]; Core.Save(); ui.BeginInvoke(new Action(() => { Say(r[1]); var h = Ticked; if (h != null) h(); })); });
        }

        // ---------------- v1.1: RSS (only while the VPN is up) and the blocklist from a URL (downloaded over the VPN every N days)
        public void KickRss() { if (SnapMode || quitting || Rss == null || !Core.EngineUp || Rss.Busy) return; Task.Run(async () => { try { await Rss.Tick(DateTime.Now).ConfigureAwait(false); } catch (Exception e) { Log("rss: " + e.Message); } ui.BeginInvoke(new Action(() => { var h = Ticked; if (h != null) h(); })); }); }
        bool blocklistBusy;
        public void CheckBlocklist()
        {
            if (SnapMode || string.IsNullOrWhiteSpace(S.BlocklistUrl) || !Core.EngineUp) return;
            DateTime last; if (DateTime.TryParse(S.BlocklistUpdated, out last) && (DateTime.Now - last).TotalDays < S.BlocklistDays && File.Exists(Core.BlocklistUrlFile)) return;
            UpdateBlocklist(null);
        }
        public void UpdateBlocklist(Action<string> done)
        {
            if (SnapMode) { if (done != null) done("Updated."); return; }
            if (string.IsNullOrWhiteSpace(S.BlocklistUrl)) { Core.ReloadBlocklist(); if (done != null) done("No blocklist address set."); return; }
            if (!Core.EngineUp) { if (done != null) done("The blocklist is downloaded over the VPN only - connect it first."); return; }
            if (blocklistBusy) return; blocklistBusy = true;
            var url = S.BlocklistUrl;
            Task.Run(() =>
            {
                int n; var err = Blocklist.Update(url, Core.BoundIp, Core.BoundDns, Core.BlocklistUrlFile, out n);
                ui.BeginInvoke(new Action(() =>
                {
                    blocklistBusy = false;
                    if (err == null) { S.BlocklistUpdated = DateTime.Now.ToString("o"); S.BlocklistNote = "Downloaded " + n.ToString("N0") + " ranges over the VPN."; }
                    else S.BlocklistNote = "Couldn't update it: " + err;
                    S.Save(); Core.ReloadBlocklist(); Log("blocklist url: " + (err ?? n + " ranges"));
                    if (done != null) done(S.BlocklistNote);
                    var h = Ticked; if (h != null) h();
                }));
            });
        }

        // ---------------- v1.3: search over the pipe ("search <words> [--n 10] [--cat tv]"), then "search-add <id> [--category <c>]"
        public static string[] SplitSearch(string arg, out int n, out string cat)
        {
            n = 10; cat = "";
            var m = System.Text.RegularExpressions.Regex.Match(arg, @"\s--n\s+(\d+)"); if (m.Success) { n = Math.Max(1, Math.Min(100, int.Parse(m.Groups[1].Value))); arg = arg.Remove(m.Index, m.Length); }
            m = System.Text.RegularExpressions.Regex.Match(arg, @"\s--cat\s+(\S+)"); if (m.Success) { cat = m.Groups[1].Value.ToLowerInvariant(); arg = arg.Remove(m.Index, m.Length); }
            return new[] { arg.Trim() };
        }
        string PipeSearch(string arg)
        {
            string cerr; var client = RemoteApi.TakeClient(ref arg, out cerr); if (cerr != null) return "error " + cerr;   // 1.8
            int n; string cat; var text = SplitSearch(" " + arg, out n, out cat)[0];
            if (text.Length == 0) return "error search <words> [--n 10] [--cat movies|tv|music|games|software|books|other] [--client <id>]";
            if (cat.Length > 0 && Torznab.CatParam(cat) == null) return "error no search category called " + cat;
            var o = Search.Run(SearchQuery.From(text, cat), DateTime.UtcNow, client).Result;
            if (o.Locked) return "error waiting for the VPN - searches only go out over it (nothing was sent)";
            if (o.Error != null) return "error " + o.Error;
            var d = SearchEngine.Json(o, n); d["client"] = client; return "ok " + Family.Json(d);
        }
        string PipeSearchAdd(string arg)
        {
            string cerr; var client = RemoteApi.TakeClient(ref arg, out cerr); if (cerr != null) return "error " + cerr;   // 1.8
            var p = SplitAdd(arg); var r = Search.ByToken(p[0], client);
            if (r == null) return "error no search result called " + p[0] + " (search again)";
            byte[] t; string m; var err = Search.Fetch(r, out t, out m);
            if (err != null) return "error " + err;
            var item = m;
            if (t != null) { var dir = Path.Combine(TorSettings.Dir, "search-tmp"); Directory.CreateDirectory(dir); item = Path.Combine(dir, (r.InfoHash ?? Guid.NewGuid().ToString("N")) + ".torrent"); File.WriteAllBytes(item, t); }
            var cat = p[1] ?? (S.Cat(r.Category) != null ? r.Category : null); return OnUi(() => AddFromOutside(item, cat));
        }
        // the .torrent files a search fetched for the Add window: gone on the next start
        void CleanSearchTemp() { try { var d = Path.Combine(TorSettings.Dir, "search-tmp"); if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d, "*.torrent")) if ((DateTime.Now - File.GetLastWriteTime(f)).TotalMinutes > 30) File.Delete(f); } catch { } }

        // ---------------- adding
        // from outside (double-click, the browser, the pipe): the Add window when it can be shown, otherwise straight in.
        // category (v1.1, "add <magnet> --category <c>"): one of your categories - its folder is used, and the Add window has it picked.
        public string AddFromOutside(string item, string category = null, bool direct = false)
        {
            item = (item ?? "").Trim().Trim('"');
            bool magnet = item.StartsWith("magnet:", StringComparison.OrdinalIgnoreCase);
            if (!magnet && !(item.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase) && File.Exists(item))) return "error only magnet links and .torrent files can be added";
            if (category != null) { var cat = S.Cat(category.Trim()); if (cat == null) return "error no category called " + category.Trim() + " (" + string.Join(", ", S.Categories.Select(c => c.Name)) + ")"; category = cat.Name; }
            if (S.AskOnAdd && !direct && !TorSettings.Headless && !SnapMode) { ShowMain(null); if (main != null) main.AskAdd(item, category); return "ok " + Family.Json(new Dictionary<string, object> { { "asking", true }, { "category", category } }); }
            string err; var x = magnet ? Core.AddMagnet(item, null, category, true, out err) : Core.AddTorrentFile(item, null, category, null, true, out err);
            if (x == null) return "error " + err;
            Notify("Torrent added", x.Name + (Locked ? " - it starts when your VPN is connected." : ""));
            return "ok " + Family.Json(new Dictionary<string, object> { { "id", x.Id }, { "asking", false }, { "category", x.Category } });
        }
        // "add <magnet or path> [--category <name>]" -> (item, category or null)
        public static string[] SplitAdd(string arg)
        {
            var i = arg.LastIndexOf(" --category ", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return new[] { arg.Trim(), null };
            var cat = arg.Substring(i + 12).Trim().Trim('"');
            return new[] { arg.Substring(0, i).Trim(), cat.Length == 0 ? null : cat };
        }

        // ---------------- window
        public void ShowMain(string page)
        {
            if (TorSettings.Headless || SnapMode) return;
            if (main == null) main = new MainWindow(this);
            if (page != null) main.Show(page);
            main.Show(); if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal; main.Activate();
        }
        public void MainClosed()
        {
            main = null;
            if (!S.TrayHintShown && !quitting) { S.TrayHintShown = true; S.Save(); Notify("Hallow Torrents is still here", "It keeps your torrents going in the tray (only while your VPN is on). Right-click the icon to quit."); }
        }
        public void Quit()
        {
            if (quitting) return; quitting = true;
            Log("quit");
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            if (Watch != null) Watch.Dispose();
            if (Proof != null) Proof.Dispose();
            if (Nas != null) Nas.Dispose();
            if (WebApi != null) try { WebApi.Dispose(); } catch { }
            try { Core.Dispose(); } catch { }
            WriteStatus(false);
            if (main != null) main.Exiting = true;
            Application.Current.Shutdown();
        }
        public void Say(string text) { if (main != null) main.Say(text); }
        public List<TorrentView> Views(bool files) { return SnapMode ? SnapViews : Core.Snapshot(files); }
        public long DownRate { get { return SnapMode ? SnapViews.Sum(v => v.DownRate) : Core.TotalDown; } }
        public long UpRate { get { return SnapMode ? SnapViews.Sum(v => v.UpRate) : Core.TotalUp; } }

        // ---------------- settings with side effects
        const string RunName = "HallowTorrents";
        string RunFile { get { return Path.Combine(TorSettings.Dir, "test-autostart.txt"); } }
        public bool StartsWithWindows()
        {
            if (TorSettings.TestDir != null || SnapMode) return File.Exists(RunFile);
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) return k != null && k.GetValue(RunName) != null; } catch { return false; }
        }
        public void SetStartWithWindows(bool on)
        {
            if (SnapMode) return;
            if (TorSettings.TestDir != null) { if (on) File.WriteAllText(RunFile, "\"HallowTorrents.exe\" --tray"); else if (File.Exists(RunFile)) File.Delete(RunFile); return; }
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) { if (on) k.SetValue(RunName, "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"); else k.DeleteValue(RunName, false); } } catch { }
        }
        public string ExePath { get { return Assembly.GetExecutingAssembly().Location; } }
        public bool HandlerOn { get { return !SnapMode && Handler.IsRegistered(Reg, ExePath); } }
        public void SetHandler(bool on)
        {
            if (SnapMode) return;
            try { if (on) Handler.Register(Reg, ExePath); else Handler.Unregister(Reg, ExePath); if (!(Reg is FakeReg)) SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch (Exception e) { Say("Couldn't change it: " + e.Message); }
            S.HandlerAsked = true; S.Save(); Log("handler " + (on ? "on" : "off"));
        }
        [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b);
        public Task RestartEngine() { return SnapMode ? Task.FromResult(0) : Task.Run(() => Core.Restart()); }
        public void OpenFolder(string path)
        {
            if (SnapMode || TorSettings.TestDir != null || string.IsNullOrEmpty(path)) return;
            // the folder only - files are never opened by Hallow Torrents
            try { if (File.Exists(path)) Process.Start("explorer.exe", "/select,\"" + path + "\""); else if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\""); else Say("It isn't there (yet)."); } catch { }
        }
        public void OpenUrl(string url) { if (SnapMode || TorSettings.TestDir != null) return; try { Process.Start(url); } catch { } }

        // ---------------- tray, Hub's Hallow icon, notifications, theme, updates, crash notice
        void SetupTray()
        {
            tray = new WF.NotifyIcon { Text = "Hallow Torrents", Visible = true };
            try { tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(ExePath); } catch { tray.Icon = System.Drawing.SystemIcons.Application; }
            var menu = new WF.ContextMenuStrip();
            var open = new WF.ToolStripMenuItem("Open Hallow Torrents"); open.Font = new System.Drawing.Font(open.Font, System.Drawing.FontStyle.Bold); open.Click += (s, e) => ShowMain("transfers"); menu.Items.Add(open);
            foreach (var it in MenuItems().Cast<Dictionary<string, object>>())
            {
                var id = (string)it["id"]; if (id == "-") { menu.Items.Add(new WF.ToolStripSeparator()); continue; }
                var mi = new WF.ToolStripMenuItem((string)it["label"]); mi.Click += (s, e) => Invoke(id); menu.Items.Add(mi);
            }
            menu.Items.Add(new WF.ToolStripSeparator());
            var quit = new WF.ToolStripMenuItem("Quit"); quit.Click += (s, e) => Quit(); menu.Items.Add(quit);
            tray.ContextMenuStrip = menu; StyleTray();
            tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowMain(null); };
        }
        void StyleTray()
        {
            if (tray == null) return; var p = TrayColors.For(Mode.IsLight);
            tray.ContextMenuStrip.Renderer = new WF.ToolStripProfessionalRenderer(p); tray.ContextMenuStrip.BackColor = p.Back; tray.ContextMenuStrip.ForeColor = p.Fore;
            foreach (WF.ToolStripItem i in tray.ContextMenuStrip.Items) i.ForeColor = p.Fore;
        }
        public void CheckHost()
        {
            if (tray == null) return;
            if (!S.UseHallowIcon) { SetHosted(false, false); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool on = false, lists = false;
                try { var r = Family.Send("Hub", "tray-host", 1500); if (r != null && r.StartsWith("ok {")) HubHosting(r.Substring(3), out on, out lists); } catch { }
                ui.BeginInvoke(new Action(() => SetHosted(on && S.UseHallowIcon, lists)));
            });
        }
        public static void HubHosting(string json, out bool on, out bool lists)
        {
            on = false; lists = false;
            try
            {
                var d = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json); object v;
                on = d != null && d.TryGetValue("on", out v) && v is bool && (bool)v;
                if (!on) return;
                if (d.TryGetValue("generic", out v) && v is bool && (bool)v) { lists = true; return; }
                if (d.TryGetValue("apps", out v) && v is System.Collections.IEnumerable && !(v is string))
                    foreach (var a in (System.Collections.IEnumerable)v) if (a is string && string.Equals((string)a, "Torrents", StringComparison.OrdinalIgnoreCase)) lists = true;
            }
            catch { on = false; lists = false; }
        }
        void SetHosted(bool on, bool lists) { hubHosts = on; hubLists = on && lists; if (tray != null && !balloonOwn) tray.Visible = !hubLists; }
        public int Notifications;
        public void Notify(string title, string text)
        {
            Notifications++; Log("notify: " + title);
            if (tray == null || TorSettings.TestDir != null) return;
            if (!hubHosts) { tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); return; }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (Family.Error(Family.Send("Hub", "notify Torrents\t" + title + "\t" + text, 2000), "no answer") == null) return;
                ui.BeginInvoke(new Action(() => { balloonOwn = true; tray.Visible = true; tray.ShowBalloonTip(5000, title, text, WF.ToolTipIcon.None); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) }; t.Tick += (s, e) => { t.Stop(); balloonOwn = false; SetHosted(hubHosts, hubLists); }; t.Start(); }));
            });
        }
        public void ApplyTheme(bool force)
        {
            var a = Accent.Current(S.UseHallowAccent); var light = Mode.Resolve(S.Mode, Accent.ReadMode(), Mode.Sys);
            if (!force && a == Program.AccentHex && light == Mode.IsLight) return;
            Program.LoadTheme(Application.Current);
            if (main != null) main.Rebuild();
            StyleTray(); Log("theme: " + Program.AccentHex + " " + (Mode.IsLight ? "light" : "dark"));
        }
        GhRelease pending; public GhRelease PendingUpdate { get { return pending; } }
        public void CheckForUpdate(bool manual)
        {
            if (manual) Say("Checking GitHub for a newer Hallow Torrents...");
            new Thread(() =>
            {
                var r = Updater.Latest();
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("o"); S.Save();
                    if (r == null) { if (manual) Say("Couldn't reach GitHub - try again later."); return; }
                    if (!Updater.IsNewer(r)) { if (manual) Say("You have the newest version (v" + Program.Version + ")."); return; }
                    pending = r; if (main != null) main.ShowUpdate("Update to v" + Updater.Ver(r.Version));
                    Say("Hallow Torrents v" + Updater.Ver(r.Version) + " is out - click Update.");
                }));
            }) { IsBackground = true }.Start();
        }
        public void InstallUpdate()
        {
            if (pending == null) return;
            if (!Dialogs.Confirm(main, "Install Hallow Torrents v" + Updater.Ver(pending.Version) + "?", "It downloads from GitHub, checks the file and puts the new version in place. Your torrents and settings stay; torrents pick up where they were.", "Update", false)) return;
            var r = pending; Say("Updating...");
            new Thread(() => { var err = Updater.Install(r); ui.BeginInvoke(new Action(() => Say(err ?? "Installing the update..."))); }) { IsBackground = true }.Start();
        }
        void ShowCrashNotice()
        {
            var f = Crash.Last(); if (f == null) return;
            var name = Path.GetFileName(f); if (name == S.LastCrashShown) return;
            S.LastCrashShown = name; S.Save();
            CrashNotice.Make(f).Show();
        }

        // ---------------- family link: status.json and the pipe. Counts and speeds only - never torrent names, files or addresses.
        public Dictionary<string, object> StatusData(bool running)
        {
            var d = new Dictionary<string, object> { { "app", "Torrents" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", running } };
            var v = Core.Snapshot(false);
            d["total"] = v.Count; d["active"] = v.Count(x => x.State == "Downloading" || x.State == "Getting info" || x.State == "Starting" || x.State == "Checking");
            d["seeding"] = v.Count(x => x.State == "Seeding"); d["paused"] = v.Count(x => x.Paused); d["queued"] = v.Count(x => x.State == "Queued");
            d["done"] = v.Count(x => x.Complete); d["flagged"] = v.Count(x => x.Flagged || x.Scan == "threats");
            d["downKBps"] = Math.Round(Core.TotalDown / 1024.0, 1); d["upKBps"] = Math.Round(Core.TotalUp / 1024.0, 1);
            d["vpnRequired"] = true; d["vpnLocked"] = !Core.EngineUp; d["vpnSource"] = S.VpnSource; d["vpnAdapter"] = Vpn.Ok ? Vpn.Adapter : null; d["vpnServer"] = Vpn.Server;
            d["game"] = Game; d["gameMode"] = S.GameMode; d["held"] = Core.Hold;
            d["limitDownKBps"] = Core.LimitDown; d["limitUpKBps"] = Core.LimitUp;
            d["slowMode"] = S.SlowMode; d["slowDownKBps"] = S.SlowDownKBps; d["slowUpKBps"] = S.SlowUpKBps;   // 1.19
            d["lastCrash"] = Crash.LastTime() == null ? null : Family.Time(Crash.LastTime().Value);
            // v1.1 (counts only)
            d["rssFeeds"] = Rss == null ? 0 : Rss.Data.Feeds.Count; d["rssRules"] = Rss == null ? 0 : Rss.Data.Rules.Count(r => r.Enabled);
            d["blocklistRanges"] = Core.BlocklistRanges;
            // v1.2: whether the Web API is on (never its address, username or anything about who's signed in)
            d["webApi"] = ApiRunning;
            // v1.3: how many indexers are switched on (never their names, addresses or keys)
            d["indexers"] = Search == null ? 0 : Search.FeedCount;
            // v1.4: whether the web interface is served (never its address) and that this is the windowed app
            d["webUi"] = ApiRunning && S.WebUiOn; d["headless"] = false;
            // v1.5: the performance profile in use, and the socket watchdog (whether it stopped torrents - never the socket's address)
            d["perf"] = Core.PerfNow.Name; d["watchdog"] = Proof != null; d["watchdogLocked"] = Core.Tripped != null;
            d["speedTest"] = Proof != null && Proof.Speed.Running; d["leakDrill"] = Proof != null && Proof.Drill.Running; d["repairedPieces"] = Core.Repaired;
            d["nas"] = Nas == null ? null : Nas.Json();   // v1.6: counts only - never file names, the folder or the key
            d["vpnAuto"] = Auto.Json(VpnAuto.On(S), S.VpnAutoInGames); d["p2pOnly"] = VpnAuto.P2pJson(S, Vpn, HallowStatus);   // v1.9
            if (TorSettings.TestDir != null) { lock (log) d["log"] = log.ToArray(); d["notifications"] = Notifications; d["boundIp"] = Core.BoundIp == null ? null : Core.BoundIp.ToString(); }
            return d;
        }
        public void WriteStatus(bool running = true) { if (!SnapMode) { var d = StatusData(running); ThreadPool.QueueUserWorkItem(_ => Family.WriteStatus(Family.Json(d))); } }
        string Command(string line)
        {
            int sp = line.IndexOf(' '); var cmd = sp < 0 ? line : line.Substring(0, sp); var arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            switch (cmd)
            {
                case "ping": return "ok " + Family.Json(new Dictionary<string, object> { { "app", "Torrents" }, { "version", Program.Version } });
                case "status": { var d = StatusData(true); Family.WriteStatus(Family.Json(d)); return "ok " + Family.Json(d); }
                case "add": { var direct = RemoteApi.TakeDirect(ref arg); if (arg.Length == 0) return "error add <magnet link or .torrent path> [--category <name>] [--direct]"; var p = SplitAdd(arg); if (arg.TrimEnd().EndsWith("--category", StringComparison.OrdinalIgnoreCase)) return "error --category needs a name"; return OnUi(() => AddFromOutside(p[0], p[1], direct)); }
                case "pause-all": Core.PauseAll(); WriteStatus(); return "ok";
                case "resume-all": Core.ResumeAll(); WriteStatus(); return "ok";
                case "remove-all": { if (!arg.Contains("--yes")) return "error usage: remove-all --yes [--finished] [--files] (files go to the Recycle Bin)"; var ra = Core.RemoveAll(arg.Contains("--finished"), arg.Contains("--files")).Result; WriteStatus(); return "ok " + Family.Json(new Dictionary<string, object> { { "removed", ra.Item1 }, { "problem", ra.Item2 } }); }   // 1.12
                case "search": return PipeSearch(arg);
                case "search-add": return PipeSearchAdd(arg);
                case "categories": return OnUi(() => RemoteApi.Categories(S.Categories.ToList()));   // 1.8
                case "open": return OnUi(() => { var p = arg.Length > 0 ? MainWindow.PageId(arg) : null; if (arg.Length > 0 && p == null) return "error no page called " + arg; ShowMain(p); return "ok"; });
                case "menu": return OnUi(() => "ok " + Family.Json(new Dictionary<string, object> { { "app", "Torrents" }, { "items", MenuItems() } }));
                case "invoke": return OnUi(() => Invoke(arg));
                case "quit": new Thread(() => { Thread.Sleep(300); ui.BeginInvoke(new Action(Quit)); }) { IsBackground = true }.Start(); return "ok";
            }
            // v1.4: list, stats, pause <hash>, resume <hash> - what a phone page needs (Hallow Remote; REMOTE-CONTRACT.md)
            // 1.16: details <hash> (1.10's "details" answers there now, its engine fields kept), remove <hash> [--files], add-file <base64>
            var remote = RemoteApi.Pipe(cmd, arg, Core, Game, x => ui.BeginInvoke(new Action(() => Notify("Torrent added", x.Name + (Locked ? " - it starts when your VPN is connected." : "")))));
            if (remote != null) { if (cmd == "pause" || cmd == "resume" || cmd == "remove" || cmd == "add-file" || cmd == "force") WriteStatus(); return remote; }
            // v1.5: speedtest, leak-drill, watchdog
            var proof = Proof == null ? null : Proof.Pipe(cmd, arg, () => ResumeAfterWatchdog()); if (proof != null) { WriteStatus(); return proof; }
            if (cmd == "nas-status") return Nas == null ? "error not ready" : "ok " + Family.Json(Nas.Json());   // v1.6
            var auto = VpnAuto.Pipe(cmd, arg, S, a => RunOnUi(() => { a(); S.Fix(); S.Save(); }), Auto, SwitchP2p, Vpn, HallowStatus); if (auto != null) { WriteStatus(); return auto; }   // v1.9
            var slow = SlowModes.Pipe(cmd, arg, S, a => RunOnUi(() => { a(); S.Fix(); S.Save(); })); if (slow != null) { WriteStatus(); return slow; }   // 1.19: slow mode
            if (TorSettings.TestDir != null && cmd.StartsWith("test-")) return OnUi(() => TestCommand(cmd, arg));
            return "error unknown command";
        }
        string OnUi(Func<string> f)
        {
            string r = "error no answer in time";
            var op = ui.BeginInvoke(new Action(() => { try { r = f(); } catch (Exception e) { r = "error " + Family.OneLine(e.Message); } }));
            return op.Wait(TimeSpan.FromSeconds(5)) == DispatcherOperationStatus.Completed ? r : "error no answer in time";
        }
        public List<object> MenuItems()
        {
            return new List<object> {
                new Dictionary<string, object> { { "id", "pause-all" }, { "label", "Pause all" } },
                new Dictionary<string, object> { { "id", "resume-all" }, { "label", "Resume all" } },
                new Dictionary<string, object> { { "id", "-" } },
                new Dictionary<string, object> { { "id", "slow-mode" }, { "label", S.SlowMode ? "Turn slow mode off" : "Turn slow mode on" } },   // 1.19
                new Dictionary<string, object> { { "id", "add-magnet" }, { "label", "Add magnet link..." } },
                new Dictionary<string, object> { { "id", "connect-vpn" }, { "label", "Connect Hallow VPN" }, { "enabled", Locked } },
                new Dictionary<string, object> { { "id", "switch-p2p" }, { "label", "Switch to a P2P server" }, { "enabled", Vpn.NotP2p } },   // 1.9
                new Dictionary<string, object> { { "id", "settings" }, { "label", "Settings" } } };
        }
        string Invoke(string id)
        {
            switch (id)
            {
                case "pause-all": Core.PauseAll(); WriteStatus(); return "ok";
                case "resume-all": Core.ResumeAll(); WriteStatus(); return "ok";
                case "slow-mode": S.SlowMode = !S.SlowMode; S.Save(); WriteStatus(); { var h = Ticked; if (h != null) h(); } return "ok";   // 1.19
                case "add-magnet": ShowMain("transfers"); if (main != null) main.AskMagnet(); return "ok";
                case "connect-vpn": { var e = ConnectVpn(); return e == null ? "ok" : "error " + e; }
                case "switch-p2p": { var e = SwitchP2p(); return e == null ? "ok" : "error " + e; }   // 1.9
                case "settings": ShowMain("settings"); return "ok";
                case "transfers": ShowMain("transfers"); return "ok";
            }
            return "error unknown item";
        }
        // developer tests only (HALLOW_TORRENTS_TESTDIR)
        string TestCommand(string cmd, string arg)
        {
            switch (cmd)
            {
                case "test-list": return "ok " + Family.Json(Core.Snapshot(false).Select(v => v.Name + "|" + v.State + "|" + v.Category).ToList());
                case "test-vpn": return "ok " + Family.Json(new Dictionary<string, object> { { "ok", Vpn.Ok }, { "ip", Vpn.Ip == null ? null : Vpn.Ip.ToString() }, { "engine", Core.EngineUp }, { "message", Vpn.Message } });
                case "test-handler": SetHandler(arg == "on"); return "ok " + HandlerOn;
                case "test-autostart": SetStartWithWindows(arg == "on"); return "ok " + StartsWithWindows();
                case "test-set": { var p = arg.Split(new[] { ' ' }, 2); if (p[0] == "gamemode") S.GameMode = p[1]; else if (p[0] == "vpnsource") S.VpnSource = p[1]; else if (p[0] == "vpnadapter") S.VpnAdapter = p[1]; else if (p[0] == "p2ponly") S.P2pOnly = p[1] == "on"; else return "error unknown setting"; S.Fix(); S.Save(); return "ok"; }
                case "test-game": CheckGame(); return "ok";
            }
            return "error unknown test command";
        }
    }
}
