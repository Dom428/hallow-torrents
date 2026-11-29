// Hallow Torrents - updates from GitHub releases, the same way Hallow Hub does it: asks first, checks the download's
// SHA-256 against the one GitHub reports, then runs the release's own installer (which puts the new version in place; settings stay).
// HALLOW_TORRENTS_API (developer tests only) points at a local stand-in for api.github.com; in a test folder the installer isn't run.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;

namespace HallowTorrents
{
    [DataContract] public class GhAsset
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "browser_download_url")] public string Url;
        [DataMember(Name = "digest")] public string Digest;   // "sha256:..."
    }
    [DataContract] public class GhRelease
    {
        [DataMember(Name = "tag_name")] public string Tag;
        [DataMember(Name = "body")] public string Notes;
        [DataMember(Name = "assets")] public GhAsset[] Assets;
        // numeric compare: "v1.10" > "v1.9"
        public Version Version { get { Version v; return Version.TryParse((Tag ?? "").TrimStart('v', 'V'), out v) ? v : new Version(0, 0); } }
        public GhAsset Zip { get { return Assets == null ? null : Assets.FirstOrDefault(a => a.Name != null && a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)); } }
    }

    public static class Updater
    {
        public const string Repo = "Dom428/hallow-torrents";
        public static Version Current { get { return typeof(Updater).Assembly.GetName().Version; } }
        static string Api { get { var a = Environment.GetEnvironmentVariable("HALLOW_TORRENTS_API"); return string.IsNullOrEmpty(a) || TorSettings.TestDir == null ? "https://api.github.com" : a.TrimEnd('/'); } }

        // v1.5: through Net.DirectHttp, so the socket watchdog knows the update check's own sockets (they aren't torrent traffic and
        // don't go over the VPN - the same as before, now registered)
        static System.Net.Http.HttpClient Client()
        {
            var c = Net.DirectHttp("update check");
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "HallowTorrents");
            return c;
        }

        // Newest release on GitHub, or null if it can't be reached.
        public static GhRelease Latest()
        {
            try
            {
                using (var wc = Client())
                {
                    wc.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    var json = wc.GetByteArrayAsync(Api + "/repos/" + Repo + "/releases/latest").GetAwaiter().GetResult();
                    using (var ms = new MemoryStream(json)) return (GhRelease)new DataContractJsonSerializer(typeof(GhRelease)).ReadObject(ms);
                }
            }
            catch { return null; }
        }
        public static string Ver(Version v) { return v.Build > 0 ? v.ToString(3) : v.ToString(2); }   // what people see: "1.4.1" for a patch release, "1.4" for 1.4 or 1.4.0 (ToString(3) throws when Build is -1)
        public static bool IsNewer(GhRelease r) { return r != null && r.Zip != null && r.Version > new Version(Current.Major, Current.Minor, Math.Max(0, Current.Build)); }

        // Downloads the release zip, checks its SHA-256 against GitHub's, unpacks it and runs its installer
        // (which closes this copy, installs the new one and opens it). Returns an error message, or null when it started.
        public static string Install(GhRelease r)
        {
            var a = r.Zip; if (a == null) return "That release has no zip.";
            if (string.IsNullOrEmpty(a.Digest) || !a.Digest.StartsWith("sha256:") || a.Digest.Length != 71) return "GitHub didn't give a checksum for the download, so it wasn't installed.";
            var dir = Path.Combine(Path.GetTempPath(), TorSettings.TestDir != null ? "HallowTorrentsUpdateTest" : "HallowTorrentsUpdate");
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                var zip = Path.Combine(dir, "update.zip");
                using (var wc = Client())
                using (var resp = wc.GetAsync(a.Url, System.Net.Http.HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    resp.EnsureSuccessStatusCode();
                    using (var s = resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()) using (var f = File.Create(zip)) s.CopyTo(f);
                }
                string hash;
                using (var f = File.OpenRead(zip)) using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
                if (hash != a.Digest.Substring(7).ToLowerInvariant()) return "The download didn't match GitHub's checksum, so it wasn't installed.";
                var x = Path.Combine(dir, "files");
                ZipFile.ExtractToDirectory(zip, x);
                var script = Directory.GetFiles(x, "Install.ps1", SearchOption.AllDirectories).FirstOrDefault();
                if (script == null) return "The update is missing its installer.";
                if (TorSettings.TestDir != null) return "TEST: checked and unpacked v" + Updater.Ver(r.Version) + " - the installer wasn't run.";
                Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"") { UseShellExecute = false, CreateNoWindow = true });
                return null;
            }
            catch (Exception e) { return "Update failed: " + e.Message; }
        }
    }
}
