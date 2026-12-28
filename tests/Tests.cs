using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Arcade;

/// Runs the store against a small local web server.
static class Tests
{
    static string tmp, baseUrl; static int failed, number;
    static readonly Dictionary<string, byte[]> files = new Dictionary<string, byte[]>();
    static bool cutShort; static long lastRange = -1;

    static void Serve(HttpListener l)
    {
        while (true)
        {
            HttpListenerContext c; try { c = l.GetContext(); } catch { return; }
            try
            {
                byte[] d;
                if (!files.TryGetValue(c.Request.Url.AbsolutePath, out d)) { c.Response.StatusCode = 404; c.Response.Close(); continue; }
                int from = 0; string range = c.Request.Headers["Range"];
                if (range != null) { from = int.Parse(range.Substring(6).TrimEnd('-')); lastRange = from; c.Response.StatusCode = 206; }
                int n = d.Length - from;
                if (cutShort && c.Request.Url.AbsolutePath.EndsWith(".zip")) n /= 2;
                c.Response.ContentLength64 = n; c.Response.OutputStream.Write(d, from, n); c.Response.Close();
            }
            catch (Exception) { }
        }
    }

    static byte[] Zip(params object[] pairs)
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            for (int i = 0; i < pairs.Length; i += 2)
                using (var s = z.CreateEntry((string)pairs[i]).Open())
                { var b = pairs[i + 1] as byte[] ?? Encoding.UTF8.GetBytes((string)pairs[i + 1]); s.Write(b, 0, b.Length); }
        return m.ToArray();
    }

    static string Sha(byte[] b) { using (var s = SHA256.Create()) return BitConverter.ToString(s.ComputeHash(b)).Replace("-", "").ToLower(); }

    static void Offer(string version, byte[] zip, string sha = null, string exe = "My Game/game.exe", string url = null)
    {
        files["/game.zip"] = zip;
        files["/catalog.json"] = Encoding.UTF8.GetBytes("{\"games\":[{\"id\":\"demo\",\"title\":\"Demo\",\"tagline\":\"t\",\"version\":\"" + version
            + "\",\"url\":\"" + (url ?? baseUrl + "game.zip") + "\",\"sha256\":\"" + (sha ?? Sha(zip)) + "\",\"size\":" + zip.Length
            + ",\"exe\":\"" + exe + "\",\"cover\":\"" + baseUrl + "c.jpg\"}]}");
    }

    static Store New() { return new Store(Path.Combine(tmp, "s" + ++number), baseUrl + "catalog.json", baseUrl); }
    static void Get(Store s) { s.Install(s.Load()[0], (a, b) => { }); }
    static void Is(bool ok, string what) { if (!ok) throw new Exception(what); }
    static T Throws<T>(Action a) where T : Exception
    { try { a(); } catch (T e) { return e; } throw new Exception("expected " + typeof(T).Name); }
    static void Test(string name, Action a)
    {
        cutShort = false; lastRange = -1;
        try { a(); Console.WriteLine("PASS  " + name); } catch (Exception e) { failed++; Console.WriteLine("FAIL  " + name + ": " + e.Message); }
    }

    static int Main(string[] args)
    {
        tmp = Path.Combine(args[0], "t" + Process.GetCurrentProcess().Id); Directory.CreateDirectory(tmp);
        baseUrl = "http://localhost:" + (20000 + Process.GetCurrentProcess().Id % 20000) + "/";
        var l = new HttpListener(); l.Prefixes.Add(baseUrl); l.Start(); new Thread(() => Serve(l)) { IsBackground = true }.Start();
        var one = Zip("My Game\\game.exe", "one", "My Game\\data\\a.txt", "a");
        var two = Zip("My Game/game.exe", "two");

        Test("installs a game, including zips with backslash paths", () => {
            Offer("1", one); var s = New(); Get(s); var g = s.Load()[0];
            Is(s.Current(g), "current"); Is(File.ReadAllText(Path.Combine(s.Dir(g), "My Game", "data", "a.txt")) == "a", "file"); });
        Test("updates and drops the old files", () => {
            Offer("1", one); var s = New(); Get(s); Offer("2", two); var g = s.Load()[0]; Is(!s.Current(g), "sees update");
            Get(s); Is(File.ReadAllText(Path.Combine(s.Dir(g), "My Game", "game.exe")) == "two", "new exe");
            Is(!Directory.Exists(Path.Combine(s.Dir(g), "My Game", "data")), "old file gone"); });
        Test("a wrong hash keeps the installed version", () => {
            Offer("1", one); var s = New(); Get(s); Offer("2", two, new string('0', 64));
            Throws<InvalidDataException>(() => Get(s)); var g = s.Load()[0];
            Is(s.Installed(g).StartsWith("1 "), "still 1"); Is(File.ReadAllText(Path.Combine(s.Dir(g), "My Game", "game.exe")) == "one", "old exe"); });
        Test("an interrupted download resumes", () => {
            Offer("1", one); var s = New(); cutShort = true; Throws<IOException>(() => Get(s));
            cutShort = false; Get(s); Is(lastRange == one.Length / 2, "resumed at " + lastRange); Is(s.Current(s.Load()[0]), "installed"); });
        Test("works offline after the first start", () => {
            Offer("1", one); var s = New(); Get(s); files.Remove("/catalog.json");
            var g = s.Load()[0]; Is(s.Offline, "offline"); Is(s.Current(g), "playable"); });
        Test("first start without internet reports an error", () => { files.Remove("/catalog.json"); Throws<WebException>(() => New().Load()); });
        Test("a zip cannot write outside its folder", () => {
            Offer("1", Zip("My Game/game.exe", "x", "..\\..\\evil.txt", "x")); var s = New(); Throws<InvalidDataException>(() => Get(s));
            Is(!Directory.GetFiles(tmp, "evil.txt", SearchOption.AllDirectories).Any(), "escaped"); Is(s.Installed(s.Load()[0]) == null, "not installed"); });
        Test("rejects downloads from other sites and unsafe programs", () => {
            Offer("1", one, null, "My Game/game.exe", "https://example.com/game.zip"); Throws<InvalidDataException>(() => New().Load().ToString());
            Offer("1", one, null, "../../cmd.exe"); Throws<InvalidDataException>(() => New().Load().ToString()); });
        Test("a running game is not replaced", () => {
            var ping = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "ping.exe"));
            Offer("1", Zip("My Game/game.exe", ping)); var s = New(); Get(s); var g = s.Load()[0];
            var p = Process.Start(new ProcessStartInfo(Path.Combine(s.Dir(g), "My Game", "game.exe"), "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true });
            try { Thread.Sleep(300); Is(s.Running(g), "seen running"); Offer("2", two); Throws<GameRunningException>(() => Get(s)); Is(s.Installed(g).StartsWith("1 "), "kept"); }
            finally { p.Kill(); p.WaitForExit(); }
            Get(s); Is(s.Current(s.Load()[0]), "updates after closing"); });

        l.Stop(); Directory.Delete(tmp, true);
        Console.WriteLine(failed == 0 ? "All passed" : failed + " failed"); return failed;
    }
}
