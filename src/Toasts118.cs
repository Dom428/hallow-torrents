// Hallow Torrents 1.18 - "Download finished" as a real Windows notification with the torrent's poster (and its wide banner on top
// when there is one), the same way as Hallow Clock / Hallow Gear: the AppUserModelID "Hallow.Torrents" goes on Hallow Torrents' own
// Start menu shortcut (only when it points at this exe). Without it, or with notifications off for the app, the old balloon is used.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security;
using System.Text;

namespace HallowTorrents
{
    public enum ToastState { On, Off, Unavailable }
    public static class Toasts
    {
        public const string Aumid = "Hallow.Torrents";
        public static string StartMenuShortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Hallow Torrents.lnk"); } }
        static string Esc(string s) { return SecurityElement.Escape(s ?? "") ?? ""; }
        static string FileUri(string p) { return new Uri(p).AbsoluteUri; }
        public static string Xml(string title, string text, string detail, string logo, string hero)
        {
            var sb = new StringBuilder("<toast launch=\"torrents\" activationType=\"foreground\"><visual><binding template=\"ToastGeneric\">");
            sb.Append("<text hint-maxLines=\"1\">").Append(Esc(title)).Append("</text><text>").Append(Esc(text)).Append("</text>");
            if (!string.IsNullOrEmpty(detail)) sb.Append("<text>").Append(Esc(detail)).Append("</text>");
            if (logo != null) sb.Append("<image placement=\"appLogoOverride\" src=\"").Append(Esc(FileUri(logo))).Append("\"/>");
            if (hero != null) sb.Append("<image placement=\"hero\" src=\"").Append(Esc(FileUri(hero))).Append("\"/>");
            return sb.Append("</binding></visual></toast>").ToString();
        }
        public static ToastState State()
        {
            try
            {
                var lnk = StartMenuShortcut;
                if (!File.Exists(lnk) || ShellLink.GetAumid(lnk) != Aumid) return ToastState.Unavailable;
                string s; try { s = WinToast.Setting(Aumid); } catch (Exception e) { if (NotYetKnown(e)) return ToastState.On; throw; }
                if (s == "Enabled") return ToastState.On;
                if (s.StartsWith("Disabled")) return ToastState.Off;
                return ToastState.Unavailable;
            }
            catch { return ToastState.Unavailable; }
        }
        static bool NotYetKnown(Exception e) { return e != null && (e.HResult == unchecked((int)0x80070490) || NotYetKnown(e.InnerException)); }
        // at start: put the ID on Hallow Torrents' own Start menu shortcut (only if it points at this exe and doesn't have it yet)
        public static string EnsureShortcutId(string exe)
        {
            var lnk = StartMenuShortcut;
            try
            {
                if (!File.Exists(lnk)) return "no shortcut";
                if (!string.Equals(Path.GetFullPath(ShellLink.GetTarget(lnk) ?? ""), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase)) return "shortcut points elsewhere";
                if (ShellLink.GetAumid(lnk) == Aumid) return "ok";
                ShellLink.SetAumid(lnk, Aumid); return ShellLink.GetAumid(lnk) == Aumid ? "set" : "not set";
            }
            catch (Exception e) { return "error " + e.Message; }
        }
        static string ToastDir()
        {
            var dir = Path.Combine(TorSettings.Dir, "toast"); Directory.CreateDirectory(dir);
            try { foreach (var f in Directory.GetFiles(dir)) if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-2)) File.Delete(f); } catch { }
            return dir;
        }
        // the poster, whole, centred on a dark square (Windows crops the app logo to a square otherwise)
        public static string SquarePoster(string poster, string name)
        {
            if (poster == null || !File.Exists(poster)) return null;
            var outp = Path.Combine(ToastDir(), name + ".png");
            using (var src = Image.FromFile(poster))
            using (var bmp = new Bitmap(192, 192))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(20, 20, 24)); g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.SmoothingMode = SmoothingMode.HighQuality;
                var sc = Math.Min(192.0 / src.Width, 192.0 / src.Height); int w = (int)Math.Round(src.Width * sc), h = (int)Math.Round(src.Height * sc);
                g.DrawImage(src, (192 - w) / 2, (192 - h) / 2, w, h);
                bmp.Save(outp, ImageFormat.Png);
            }
            return outp;
        }
        // the wide banner, copied so a cache clean-up can't pull it out from under a notification still on screen
        public static string CopyWide(string wide, string name)
        {
            if (wide == null || !File.Exists(wide)) return null;
            var outp = Path.Combine(ToastDir(), name + "-w.jpg"); File.Copy(wide, outp, true); return outp;
        }
    }

    public static class WinToast
    {
        static readonly List<object> alive = new List<object>();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string Setting(string aumid) { return Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(aumid).Setting.ToString(); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Show(string aumid, string xml, Action clicked)
        {
            var doc = new Windows.Data.Xml.Dom.XmlDocument(); doc.LoadXml(xml);
            var t = new Windows.UI.Notifications.ToastNotification(doc) { Group = "torrents" };
            if (clicked != null) t.Activated += (s, e) => { try { clicked(); } catch { } };
            Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(aumid).Show(t);
            lock (alive) { alive.Add(t); if (alive.Count > 12) alive.RemoveAt(0); }
        }
    }

    // the System.AppUserModel.ID of a .lnk (IShellLinkW + IPropertyStore), per user, no admin (from Hallow Gear)
    public static class ShellLink
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW { void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int cch, IntPtr fd, uint flags); }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
        interface IPropertyStore
        {
            void GetCount(out uint count); void GetAt(uint i, out PropertyKey key);
            void GetValue([In] ref PropertyKey key, out PropVariant v); void SetValue([In] ref PropertyKey key, [In] ref PropVariant v); void Commit();
        }
        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropertyKey { public Guid fmtid; public uint pid; }
        [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort vt; ushort r1, r2, r3; public IntPtr p; IntPtr p2; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);
        static PropertyKey AumidKey = new PropertyKey { fmtid = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), pid = 5 };
        const ushort VT_LPWSTR = 31; const int STGM_READ = 0, STGM_READWRITE = 2;
        public static string GetTarget(string lnk)
        {
            var o = new CShellLink();
            try { ((IPersistFile)o).Load(lnk, STGM_READ); var sb = new StringBuilder(1024); ((IShellLinkW)o).GetPath(sb, sb.Capacity, IntPtr.Zero, 0); return sb.ToString(); }
            finally { Marshal.ReleaseComObject(o); }
        }
        public static string GetAumid(string lnk)
        {
            var o = new CShellLink();
            try
            {
                ((IPersistFile)o).Load(lnk, STGM_READ);
                PropVariant v; ((IPropertyStore)o).GetValue(ref AumidKey, out v);
                try { return v.vt == VT_LPWSTR ? Marshal.PtrToStringUni(v.p) : null; } finally { PropVariantClear(ref v); }
            }
            finally { Marshal.ReleaseComObject(o); }
        }
        public static void SetAumid(string lnk, string aumid)
        {
            var o = new CShellLink();
            try
            {
                ((IPersistFile)o).Load(lnk, STGM_READWRITE);
                var v = new PropVariant { vt = VT_LPWSTR, p = Marshal.StringToCoTaskMemUni(aumid) };
                try { var ps = (IPropertyStore)o; ps.SetValue(ref AumidKey, ref v); ps.Commit(); } finally { PropVariantClear(ref v); }
                ((IPersistFile)o).Save(lnk, true);
            }
            finally { Marshal.ReleaseComObject(o); }
        }
    }
}
