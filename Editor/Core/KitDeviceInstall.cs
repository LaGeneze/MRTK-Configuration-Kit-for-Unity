using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Remi.HoloKit.Editor
{
    /// <summary>One built app the kit found in the project (a .msix with its dependencies).</summary>
    public sealed class KitBuildEntry
    {
        public string label;
        public string msix;
        public string[] dependencies = new string[0];
        public string certificate;
        public DateTime built;
    }

    /// <summary>
    /// Installs a built .msix on a HoloLens plugged in by USB, through the headset's Device Portal REST API (the same web server the
    /// browser page of section 5.a talks to). Over USB the portal is reachable, without encryption, at http://127.0.0.1:10080.
    /// Flow: check the account, send the package and its dependencies in one multipart POST, then poll the install state.
    /// </summary>
    public static class KitDeviceInstall
    {
        public const string UsbHost = "127.0.0.1";
        public const int UsbPort = 10080;
        /// <summary>The port used; only tests change it (to talk to a fake portal).</summary>
        public static int Port = UsbPort;

        public enum State { Idle, Connecting, Uploading, Installing, Done, Failed }

        public static State Current { get; private set; } = State.Idle;
        public static string Status { get; private set; } = "";
        public static float Progress { get; private set; }
        public static bool Busy => Current == State.Connecting || Current == State.Uploading || Current == State.Installing;
        public static event Action Changed;

        private static long sent;
        private static long total;

        // ---------------------------------------------------------------- finding the builds

        /// <summary>Every .msix under the project's AppPackages folders (Builds/&lt;app&gt;/AppPackages/...), newest first.</summary>
        public static List<KitBuildEntry> FindBuilds()
        {
            var result = new List<KitBuildEntry>();
            string root = KitPaths.ProjectRoot;
            var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "Assets", "Library", "Packages", "ProjectSettings", "UserSettings", "Temp", "Logs", "obj", ".git", "Samples" };
            var packageFolders = new List<string>();

            // AppPackages sits one or two levels below a top folder (Builds/AppPackages or Builds/<app>/AppPackages): never walk the huge generated sources.
            foreach (string top in SafeDirs(root))
            {
                if (skip.Contains(Path.GetFileName(top))) continue;
                string a = Path.Combine(top, "AppPackages");
                if (Directory.Exists(a)) packageFolders.Add(a);
                foreach (string child in SafeDirs(top))
                {
                    string b = Path.Combine(child, "AppPackages");
                    if (Directory.Exists(b)) packageFolders.Add(b);
                }
            }

            foreach (string folder in packageFolders)
            {
                string[] files;
                try { files = Directory.GetFiles(folder, "*.msix*", SearchOption.AllDirectories); }
                catch (Exception) { continue; }
                foreach (string file in files)
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext != ".msix" && ext != ".msixbundle") continue;
                    string dir = Path.GetDirectoryName(file);
                    var entry = new KitBuildEntry { msix = file, built = File.GetLastWriteTime(file) };
                    string deps = Path.Combine(dir, "Dependencies");
                    var depFiles = new List<string>();
                    if (Directory.Exists(deps))
                    {
                        string arm = Path.Combine(deps, "ARM64");
                        string from = Directory.Exists(arm) ? arm : deps;
                        depFiles.AddRange(Directory.GetFiles(from, "*.appx"));
                        depFiles.AddRange(Directory.GetFiles(from, "*.msix"));
                    }
                    entry.dependencies = depFiles.ToArray();
                    entry.certificate = Directory.GetFiles(dir, "*.cer").FirstOrDefault();
                    entry.label = Path.GetFileNameWithoutExtension(file) + "   (" + entry.built.ToString("yyyy-MM-dd HH:mm") + ")";
                    result.Add(entry);
                }
            }
            return result.OrderByDescending(e => e.built).ToList();
        }

        private static IEnumerable<string> SafeDirs(string path)
        {
            try { return Directory.GetDirectories(path); }
            catch (Exception) { return new string[0]; }
        }

        // ---------------------------------------------------------------- is a headset plugged in?

        /// <summary>True when something answers on the USB tunnel's Device Portal port (the headset, in developer mode, plugged in).</summary>
        public static bool UsbHeadsetReachable()
        {
            try
            {
                using (var client = new TcpClient())
                {
                    var connect = client.ConnectAsync(UsbHost, Port);
                    return connect.Wait(700) && client.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        // ---------------------------------------------------------------- install

        public static void Install(KitBuildEntry entry, string user, string password, bool sendCertificate)
        {
            if (Busy) return;
            sent = 0;
            total = 1;
            Progress = 0f;
            Set(State.Connecting, "Connecting to the headset...");
            Task.Run(() => InstallAsync(entry, user, password, sendCertificate));
        }

        private static void Set(State state, string status)
        {
            Current = state;
            Status = status;
            Changed?.Invoke();
        }

        private static async Task InstallAsync(KitBuildEntry entry, string user, string password, bool sendCertificate)
        {
            try
            {
                var cookies = new CookieContainer();
                var handler = new HttpClientHandler { CookieContainer = cookies, UseCookies = true };
                using (var http = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(45) })
                {
                    string baseUrl = "http://" + UsbHost + ":" + Port;
                    string basic = Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password));
                    http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", basic);

                    // 1 - account check (also gives us the CSRF cookie the portal wants on every POST)
                    HttpResponseMessage hello = await http.GetAsync(baseUrl + "/api/os/info");
                    if (hello.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        Set(State.Failed, "The headset refused the user name / password (the ones created in the Device Portal, not a Windows account).");
                        return;
                    }
                    if (!hello.IsSuccessStatusCode)
                    {
                        Set(State.Failed, "The Device Portal answered " + (int)hello.StatusCode + " " + hello.ReasonPhrase + ". Is Device Portal on, and the headset awake?");
                        return;
                    }
                    string csrf = null;
                    foreach (Cookie c in cookies.GetCookies(new Uri(baseUrl)))
                    {
                        if (c.Name.Equals("CSRF-Token", StringComparison.OrdinalIgnoreCase)) csrf = Uri.UnescapeDataString(c.Value);
                    }

                    // The state call answers with the result of the LAST deployment until the new one starts: remember it, so an old
                    // failure (or success) is never mistaken for the result of this install.
                    string baseline = "";
                    try
                    {
                        HttpResponseMessage before = await http.GetAsync(baseUrl + "/api/app/packagemanager/state");
                        if (before.StatusCode == HttpStatusCode.OK) baseline = await before.Content.ReadAsStringAsync();
                    }
                    catch (Exception) { }

                    // 2 - upload: dependencies first, then the package (and, only if asked, the certificate), one multipart body
                    var files = new List<string>(entry.dependencies);
                    files.Add(entry.msix);
                    if (sendCertificate && !string.IsNullOrEmpty(entry.certificate)) files.Add(entry.certificate);
                    total = files.Sum(f => new FileInfo(f).Length);
                    Set(State.Uploading, "Sending " + files.Count + " file(s) to the headset...");
                    var watcher = Task.Run(async () =>
                    {
                        while (Current == State.Uploading)
                        {
                            Progress = Mathf.Clamp01(Interlocked.Read(ref sent) / (float)Math.Max(1, total)) * 0.8f;
                            Status = "Sending to the headset: " + (Interlocked.Read(ref sent) / (1024 * 1024)) + " / " + (total / (1024 * 1024)) + " MB";
                            Changed?.Invoke();
                            await Task.Delay(400);
                        }
                    });

                    // The portal's own page and curl / Python clients all send the package parameter as the file name; some
                    // firmware builds answer 400 to that and want the name without the extension: try both, the plain one first.
                    string fileName = Path.GetFileName(entry.msix);
                    string[] attempts = { fileName, Path.GetFileNameWithoutExtension(fileName) };
                    HttpResponseMessage post = null;
                    string refusal = "";
                    foreach (string packageParam in attempts)
                    {
                        Interlocked.Exchange(ref sent, 0);
                        var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/app/packagemanager/package?package=" + Uri.EscapeDataString(packageParam))
                        { Content = new FormUpload(files, n => Interlocked.Add(ref sent, n)) };
                        request.Headers.ExpectContinue = false;
                        if (!string.IsNullOrEmpty(csrf)) request.Headers.Add("X-CSRF-Token", csrf);
                        post = await http.SendAsync(request);
                        if (post.IsSuccessStatusCode) break;
                        string text = await post.Content.ReadAsStringAsync();
                        refusal = "(" + (int)post.StatusCode + " " + post.ReasonPhrase + ") " + Shorten(text);
                        if (post.StatusCode != HttpStatusCode.BadRequest) break; // only a 400 is worth another try with the other spelling
                    }
                    if (post == null || !post.IsSuccessStatusCode)
                    {
                        Set(State.Failed, "The headset refused the package " + refusal + "  Tried: package=" + string.Join(" and package=", attempts) + ".");
                        return;
                    }

                    // 3 - the install runs on the headset: 204 = running, 200 = finished (body says how it went), 404 = nothing to report
                    Set(State.Installing, "Installing on the headset...");
                    Progress = 0.85f;
                    var started = DateTime.UtcNow;
                    bool sawRunning = false;
                    while ((DateTime.UtcNow - started).TotalMinutes < 10)
                    {
                        await Task.Delay(1000);
                        HttpResponseMessage state = await http.GetAsync(baseUrl + "/api/app/packagemanager/state");
                        if (state.StatusCode == HttpStatusCode.NoContent) { sawRunning = true; continue; }
                        string text = await state.Content.ReadAsStringAsync();
                        if (state.StatusCode == HttpStatusCode.OK)
                        {
                            // the same answer as before the upload and no "running" seen yet: the headset has not started, wait (max 30 s)
                            if (!sawRunning && text == baseline && (DateTime.UtcNow - started).TotalSeconds < 30) continue;

                            if (ReadBool(text, "Success"))
                            {
                                Progress = 1f;
                                Set(State.Done, "Installed. Find the app in the headset's app list (All apps).");
                            }
                            else
                            {
                                Set(State.Failed, Explain(text));
                            }
                            return;
                        }
                        if (state.StatusCode == HttpStatusCode.NotFound) { Set(State.Failed, "The headset has no installation to report."); return; }
                    }
                    Set(State.Failed, "The install did not finish within 10 minutes.");
                }
            }
            catch (Exception e)
            {
                string msg = e is HttpRequestException || e is SocketException || (e.InnerException is SocketException)
                    ? "Could not reach the headset at " + UsbHost + ":" + Port + ". Plug the USB cable, wake the headset, turn on Developer Mode and Device Portal."
                    : e.GetType().Name + ": " + e.Message;
                Set(State.Failed, msg);
            }
        }

        private static bool ReadBool(string json, string key)
        {
            Match m = Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            return m.Success && m.Groups[1].Value.ToLowerInvariant() == "true";
        }

        private static string ReadString(string json, string key)
        {
            Match m = Regex.Match(json ?? "", "\"" + key + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : "";
        }

        /// <summary>What the headset really said (code, name, reason), then what that code usually means.</summary>
        private static string Explain(string json)
        {
            Match m = Regex.Match(json ?? "", "\"Code\"\\s*:\\s*(-?\\d+)");
            long code = m.Success ? long.Parse(m.Groups[1].Value) : 0;
            string hex = "0x" + ((uint)code).ToString("X8");
            string codeText = ReadString(json, "CodeText");
            string reason = ReadString(json, "Reason");
            string said = "The headset refused the install: " + (codeText.Length > 0 ? codeText : "(no name)") + (reason.Length > 0 ? " - " + reason : "") + " [" + hex + "]";

            string meaning;
            switch (hex)
            {
                case "0x80073CF3": meaning = "A dependency is missing or does not match: the Dependencies/ARM64 files must be sent (they are listed above the Install button)."; break;
                case "0x80073CFB": meaning = "This version is already installed with a different content: raise the version in section 4 and rebuild, or uninstall the app on the headset first."; break;
                case "0x80073D06": meaning = "A newer version of this app (or of a dependency) is already installed: build a higher version, or uninstall the app first."; break;
                case "0x80073CFF": meaning = "Sideloading is off: turn on Developer Mode on the headset (Settings > Update & Security > For developers)."; break;
                case "0x800B0109":
                case "0x800B010A":
                case "0x800B0100": meaning = "The package's test certificate is not trusted by the headset. Tick 'also send the certificate'. If it still fails, install once by hand with section 5.a, where the portal shows its own error text."; break;
                default: meaning = "No known cause for this code: search it on the web together with 'AppX deployment', or install once by hand with section 5.a, which shows the same error in the portal."; break;
            }
            return said + ". " + meaning + "  Raw answer: " + Shorten(json);
        }

        private static string Shorten(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Replace("\r", " ").Replace("\n", " ");
            return text.Length > 300 ? text.Substring(0, 300) + "..." : text;
        }

        public static void Reset()
        {
            if (!Busy) { Current = State.Idle; Status = ""; Progress = 0f; Changed?.Invoke(); }
        }

        /// <summary>
        /// A multipart/form-data body written exactly like curl / Python requests do it: unquoted boundary in the Content-Type, and
        /// name="..." filename="..." in quotes. (.NET's own MultipartFormDataContent quotes the boundary and leaves the names bare,
        /// which the headset's Device Portal does not parse: it answered 400.) Files go out in 64 KB pieces and are counted.
        /// </summary>
        private sealed class FormUpload : HttpContent
        {
            private readonly List<string> files;
            private readonly Action<long> onBytes;
            private readonly string boundary = "kitboundary" + Guid.NewGuid().ToString("N");

            public FormUpload(List<string> files, Action<long> onBytes)
            {
                this.files = files;
                this.onBytes = onBytes;
                Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=" + boundary);
            }

            private byte[] Head(string file)
            {
                string name = Path.GetFileName(file);
                return Encoding.UTF8.GetBytes("--" + boundary + "\r\nContent-Disposition: form-data; name=\"" + name + "\"; filename=\"" + name +
                                              "\"\r\nContent-Type: application/octet-stream\r\n\r\n");
            }

            private byte[] Tail => Encoding.UTF8.GetBytes("--" + boundary + "--\r\n");

            protected override async Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                var buffer = new byte[64 * 1024];
                var crlf = new byte[] { 13, 10 };
                foreach (string path in files)
                {
                    byte[] head = Head(path);
                    await stream.WriteAsync(head, 0, head.Length);
                    using (var file = File.OpenRead(path))
                    {
                        int read;
                        while ((read = await file.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            await stream.WriteAsync(buffer, 0, read);
                            onBytes(read);
                        }
                    }
                    await stream.WriteAsync(crlf, 0, 2);
                }
                byte[] tail = Tail;
                await stream.WriteAsync(tail, 0, tail.Length);
            }

            protected override bool TryComputeLength(out long length)
            {
                long sum = Tail.Length;
                foreach (string path in files) sum += Head(path).Length + new FileInfo(path).Length + 2;
                length = sum;
                return true;
            }
        }
    }
}
