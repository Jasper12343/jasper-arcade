using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Arcade
{
    [DataContract] public class Game
    {
        [DataMember] public string id;
        [DataMember] public string title;
        [DataMember] public string tagline;
        [DataMember] public string version;
        [DataMember] public string url;
        [DataMember] public string sha256;
        [DataMember] public long size;
        [DataMember] public string exe;
        [DataMember] public string cover;
    }

    [DataContract] public class Catalog { [DataMember] public List<Game> games; }

    public class GameRunningException : IOException
    {
        public GameRunningException() : base("Close the game to install the update.") { }
    }

    /// Finds, downloads, checks and starts games. No window code in here.
    public class Store
    {
        readonly string root, catalogUrl, allowed;
        public bool Offline { get; private set; }

        public Store(string root, string catalogUrl, string allowedPrefix)
        {
            this.root = Path.GetFullPath(root); this.catalogUrl = catalogUrl; allowed = allowedPrefix;
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            Directory.CreateDirectory(Path.Combine(this.root, "games"));
            Directory.CreateDirectory(Path.Combine(this.root, "cache"));
        }

        string CachePath(string name) { return Path.Combine(root, "cache", name); }
        public string Dir(Game g) { return Path.Combine(root, "games", g.id); }
        string Stamp(Game g) { return Path.Combine(root, "games", g.id + ".version"); }
        string ExePath(Game g) { return Inside(Dir(g), g.exe); }

        /// Newest catalog, or the last one seen when there is no internet.
        public List<Game> Load()
        {
            string cached = CachePath("catalog.json");
            try
            {
                byte[] data = Fetch(catalogUrl);
                var games = Parse(data);
                WriteSafely(cached, data);
                Offline = false;
                return games;
            }
            catch (Exception)
            {
                Offline = true;
                if (!File.Exists(cached)) throw;
                return Parse(File.ReadAllBytes(cached));
            }
        }

        List<Game> Parse(byte[] data)
        {
            var c = (Catalog)new DataContractJsonSerializer(typeof(Catalog)).ReadObject(new MemoryStream(data));
            if (c == null || c.games == null) throw new InvalidDataException("The game list is damaged.");
            foreach (var g in c.games)
            {
                if (!Regex.IsMatch(g.id ?? "", @"\A[a-z][a-z0-9-]{1,39}\z") || string.IsNullOrEmpty(g.title)
                    || string.IsNullOrEmpty(g.version) || !Regex.IsMatch(g.sha256 ?? "", @"\A[0-9a-f]{64}\z") || g.size <= 0
                    || !Trusted(g.url) || !Trusted(g.cover)) throw new InvalidDataException("The game list is damaged.");
                ExePath(g);
            }
            return c.games;
        }

        bool Trusted(string url) { return url != null && url.StartsWith(allowed, StringComparison.Ordinal) && !url.Contains(".."); }

        static HttpWebRequest Request(string url)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "JasperArcade"; r.Timeout = 15000; r.ReadWriteTimeout = 30000;
            return r;
        }

        static byte[] Fetch(string url)
        {
            var r = Request(url);
            r.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using (var res = r.GetResponse()) using (var s = res.GetResponseStream())
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static void WriteSafely(string path, byte[] data)
        {
            File.WriteAllBytes(path + ".tmp", data);
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
        }

        /// Cover picture as a local file, or null when it cannot be had.
        public string Cover(Game g)
        {
            string path = CachePath(g.id + "-" + Path.GetFileName(g.cover));
            try { if (!File.Exists(path)) WriteSafely(path, Fetch(g.cover)); return path; }
            catch (Exception) { return File.Exists(path) ? path : null; }
        }

        public string Installed(Game g)
        {
            return File.Exists(Stamp(g)) && File.Exists(ExePath(g)) ? File.ReadAllText(Stamp(g)).Trim() : null;
        }

        // The hash is part of the stamp, so a re-released build with the same version still updates.
        static string StampText(Game g) { return g.version + " " + g.sha256; }
        public bool Current(Game g) { return Installed(g) == StampText(g); }

        public bool Running(Game g)
        {
            string dir = Dir(g) + Path.DirectorySeparatorChar;
            foreach (var p in Process.GetProcesses())
                using (p)
                    try { if (p.MainModule.FileName.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return true; }
                    catch (Exception) { } // system processes cannot be inspected
            return false;
        }

        public void Install(Game g, Action<string, double> report)
        {
            if (Current(g)) return;
            if (Running(g)) throw new GameRunningException();
            string zip = CachePath(g.id + "-" + g.sha256.Substring(0, 12) + ".part");
            foreach (var stale in Directory.GetFiles(Path.Combine(root, "cache"), g.id + "-????????????.part"))
                if (!stale.Equals(zip, StringComparison.OrdinalIgnoreCase)) File.Delete(stale);

            var drive = new DriveInfo(Path.GetPathRoot(root));
            if (drive.AvailableFreeSpace < g.size * 4) throw new IOException("Not enough free disk space.");

            Download(g, zip, report);
            report("Checking", 1);
            string hash;
            using (var f = File.OpenRead(zip)) using (var sha = SHA256.Create())
                hash = BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
            if (hash != g.sha256) { File.Delete(zip); throw new InvalidDataException("The download was damaged. Try again."); }

            string dir = Dir(g), next = dir + ".new", old = dir + ".old";
            Remove(next);
            try
            {
                Extract(zip, next, p => report("Unpacking", p));
                if (!File.Exists(Inside(next, g.exe))) throw new InvalidDataException("The game file is missing its program.");
            }
            catch { Remove(next); throw; }

            if (Running(g)) { Remove(next); throw new GameRunningException(); }
            // If an earlier swap was cut off, the good copy may be in .old.
            if (Directory.Exists(dir)) { Remove(old); Directory.Move(dir, old); }
            try { Directory.Move(next, dir); }
            catch { if (!Directory.Exists(dir) && Directory.Exists(old)) Directory.Move(old, dir); throw; }
            File.WriteAllText(Stamp(g), StampText(g));
            File.Delete(zip);
            try { Remove(old); } catch (Exception) { } // cleaned up at the next update
        }

        static void Remove(string dir) { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

        static void Download(Game g, string path, Action<string, double> report)
        {
            long have = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (have > g.size) { File.Delete(path); have = 0; }
            if (have == g.size) return;
            var r = Request(g.url);
            if (have > 0) r.AddRange(have);
            using (var res = (HttpWebResponse)r.GetResponse())
            {
                if (res.StatusCode != HttpStatusCode.PartialContent) have = 0;
                using (var s = res.GetResponseStream())
                using (var f = new FileStream(path, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write))
                {
                    var buf = new byte[1 << 17]; int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0)
                    {
                        f.Write(buf, 0, n); have += n;
                        if (have > g.size) throw new InvalidDataException("The download has the wrong size.");
                        report("Downloading", (double)have / g.size);
                    }
                }
            }
            if (have != g.size) throw new IOException("The connection dropped. It will continue where it stopped.");
        }

        public static string Inside(string dir, string relative)
        {
            string full = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
            string p = Path.GetFullPath(Path.Combine(full, (relative ?? "").Replace('/', '\\')));
            if (!p.StartsWith(full, StringComparison.OrdinalIgnoreCase) || p.Length == full.Length)
                throw new InvalidDataException("Unsafe file name in the game.");
            return p;
        }

        static void Extract(string zip, string dir, Action<double> report)
        {
            Directory.CreateDirectory(dir);
            using (var z = ZipFile.OpenRead(zip))
            {
                long total = Math.Max(1, z.Entries.Sum(e => e.Length)), done = 0;
                foreach (var e in z.Entries)
                {
                    string name = e.FullName.Replace('/', '\\');
                    string to = Inside(dir, name);
                    if (name.EndsWith("\\")) { Directory.CreateDirectory(to); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    e.ExtractToFile(to, false);
                    done += e.Length; report((double)done / total);
                }
            }
        }

        public Process Launch(Game g)
        {
            string exe = ExePath(g);
            return Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false });
        }
    }
}
