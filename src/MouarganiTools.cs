using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Mouargani Tools")]
[assembly: AssemblyProduct("Mouargani Tools")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace MouarganiTools {
    internal static class Program {
        [STAThread]
        private static int Main(string[] args) {
            if (args.Length == 2 && args[0] == "--make-icon") {
                MascotArt.SaveIcon(args[1]);
                return 0;
            }
            if (args.Length == 1 && args[0] == "--self-test") {
                Stats t = Stats.From(new int?[] { 10, 20, null, 30 });
                if (t.Mean != 20 || t.P95 != 30 || t.Jitter != 10 || t.Loss != 25) return 1;
                string fixture = Path.Combine(Path.GetTempPath(), "MouarganiTools-test-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(fixture);
                string oldFile = Path.Combine(fixture, "ancien.tmp");
                string newFile = Path.Combine(fixture, "recent.tmp");
                try {
                    File.WriteAllText(oldFile, "old"); File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-10));
                    File.WriteAllText(newFile, "new");
                    TempScan scan = TempScan.FindIn(fixture);
                    if (scan.Files.Count != 1 || scan.Files[0] != oldFile) return 2;
                    scan.Delete();
                    if (File.Exists(oldFile) || !File.Exists(newFile)) return 3;
                } finally {
                    if (File.Exists(oldFile)) File.Delete(oldFile);
                    if (File.Exists(newFile)) File.Delete(newFile);
                    Directory.Delete(fixture);
                }
                Console.WriteLine("Self-test OK");
                return 0;
            }
            bool first;
            using (var mutex = new Mutex(true, "Local\\MouarganiTools", out first)) {
                if (!first) { MessageBox.Show("Mouargani Tools est deja ouvert."); return 0; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Dashboard());
            }
            return 0;
        }
    }

    internal sealed class Stats {
        public double? Mean, P95, Jitter;
        public double Loss;
        public int Count;
        public static Stats From(IEnumerable<int?> source) {
            int?[] all = source.ToArray();
            int[] good = all.Where(x => x.HasValue).Select(x => x.Value).OrderBy(x => x).ToArray();
            var result = new Stats { Count = all.Length, Loss = all.Length == 0 ? 0 : Math.Round(100.0 * (all.Length - good.Length) / all.Length, 1) };
            if (good.Length == 0) return result;
            result.Mean = Math.Round(good.Average(), 1);
            result.P95 = good[Math.Max(0, (int)Math.Ceiling(good.Length * .95) - 1)];
            var diffs = new List<int>();
            for (int i = 1; i < all.Length; i++) if (all[i].HasValue && all[i - 1].HasValue) diffs.Add(Math.Abs(all[i].Value - all[i - 1].Value));
            result.Jitter = diffs.Count == 0 ? 0 : Math.Round(diffs.Average(), 1);
            return result;
        }
        public string Short() {
            if (!Mean.HasValue) return "Aucune reponse (perte " + Loss + " %)";
            return String.Format("{0:0.#} ms moy.  |  P95 {1:0.#}  |  variation {2:0.#}  |  perte {3:0.#} %", Mean, P95, Jitter, Loss);
        }
    }

    internal sealed class NetworkTest {
        public DateTime Time;
        public string Target, Gateway;
        public Stats Internet, Local;
        private static int? PingOne(string host) {
            if (String.IsNullOrEmpty(host)) return null;
            try {
                using (var ping = new Ping()) {
                    PingReply reply = ping.Send(host, 700);
                    if (reply.Status == IPStatus.Success) return (int)reply.RoundtripTime;
                }
            } catch { }
            return null;
        }
        public static NetworkTest Run(string target, string gateway) {
            var remote = new List<int?>();
            var local = new List<int?>();
            for (int i = 0; i < 12; i++) {
                remote.Add(PingOne(target));
                if (!String.IsNullOrEmpty(gateway)) local.Add(PingOne(gateway));
                Thread.Sleep(100);
            }
            return new NetworkTest { Time = DateTime.Now, Target = target, Gateway = gateway, Internet = Stats.From(remote), Local = Stats.From(local) };
        }
        public static int? Instant(string host) { return PingOne(host); }
    }

    internal static class PowerPlans {
        public const string High = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
        public static string Run(string arguments, out int exitCode) {
            try {
                var info = new ProcessStartInfo("powercfg.exe", arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                using (var p = Process.Start(info)) {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    if (!p.HasExited) { p.Kill(); exitCode = -1; return "Timeout"; }
                    exitCode = p.ExitCode;
                    return output;
                }
            } catch (Exception ex) { exitCode = -1; return ex.Message; }
        }
        public static string Active() {
            int code;
            string output = Run("/getactivescheme", out code);
            Match match = Regex.Match(output, @"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
            return match.Success ? match.Value.ToLowerInvariant() : null;
        }
        public static bool Set(string id) {
            int code;
            Run("/setactive " + id, out code);
            return code == 0;
        }
    }

    internal sealed class TempScan {
        public readonly List<string> Files = new List<string>();
        public long Bytes;
        public string Root;
        public static TempScan Find() {
            return FindIn(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp"));
        }
        public static TempScan FindIn(string root) {
            var result = new TempScan();
            result.Root = Path.GetFullPath(root);
            if (!Directory.Exists(result.Root)) return result;
            string prefix = result.Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            DateTime cutoff = DateTime.UtcNow.AddDays(-7);
            var pending = new Stack<string>();
            pending.Push(result.Root);
            while (pending.Count > 0) {
                string dir = pending.Pop();
                try {
                    foreach (string child in Directory.GetDirectories(dir)) {
                        try {
                            string full = Path.GetFullPath(child);
                            if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && (File.GetAttributes(full) & FileAttributes.ReparsePoint) == 0) pending.Push(full);
                        } catch { }
                    }
                    foreach (string file in Directory.GetFiles(dir)) {
                        try {
                            string full = Path.GetFullPath(file);
                            if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                            var info = new FileInfo(full);
                            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LastWriteTimeUtc >= cutoff) continue;
                            result.Files.Add(full);
                            result.Bytes += info.Length;
                        } catch { }
                    }
                } catch { }
            }
            return result;
        }
        public long Delete() {
            string prefix = Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            long removed = 0;
            DateTime cutoff = DateTime.UtcNow.AddDays(-7);
            foreach (string path in Files) {
                try {
                    string full = Path.GetFullPath(path);
                    if (!full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var info = new FileInfo(full);
                    if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LastWriteTimeUtc >= cutoff) continue;
                    long size = info.Length;
                    info.Delete();
                    removed += size;
                } catch { }
            }
            return removed;
        }
        public static string Size(long bytes) { return bytes >= 1073741824 ? (bytes / 1073741824.0).ToString("0.0") + " Go" : (bytes / 1048576.0).ToString("0.0") + " Mo"; }
    }

    internal static class MascotArt {
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr handle);
        public static void Draw(Graphics g, Rectangle bounds) {
            GraphicsState state = g.Save();
            g.TranslateTransform(bounds.X, bounds.Y);
            g.ScaleTransform(bounds.Width / 100f, bounds.Height / 100f);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shadow = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillEllipse(shadow, 13, 87, 75, 8);
            using (var body = new SolidBrush(Color.FromArgb(43, 205, 241))) {
                g.FillPolygon(body, new Point[] { new Point(18, 32), new Point(10, 4), new Point(35, 19) });
                g.FillPolygon(body, new Point[] { new Point(65, 19), new Point(90, 4), new Point(82, 32) });
                g.FillEllipse(body, 10, 18, 80, 72);
            }
            using (var inner = new SolidBrush(Color.FromArgb(15, 62, 100))) {
                g.FillPolygon(inner, new Point[] { new Point(19, 15), new Point(22, 29), new Point(34, 24) });
                g.FillPolygon(inner, new Point[] { new Point(81, 15), new Point(66, 24), new Point(78, 29) });
            }
            using (var white = new SolidBrush(Color.White)) { g.FillEllipse(white, 27, 43, 15, 19); g.FillEllipse(white, 59, 43, 15, 19); }
            using (var dark = new SolidBrush(Color.FromArgb(14, 30, 55))) { g.FillEllipse(dark, 33, 47, 8, 13); g.FillEllipse(dark, 59, 47, 8, 13); g.FillEllipse(dark, 46, 67, 8, 5); }
            using (var shine = new SolidBrush(Color.White)) { g.FillEllipse(shine, 36, 49, 3, 4); g.FillEllipse(shine, 62, 49, 3, 4); }
            using (var bolt = new SolidBrush(Color.FromArgb(255, 213, 72))) g.FillPolygon(bolt, new Point[] { new Point(49, 8), new Point(38, 34), new Point(49, 34), new Point(42, 50), new Point(64, 24), new Point(52, 24), new Point(59, 8) });
            g.Restore(state);
        }
        public static void SaveIcon(string path) {
            using (var bmp = new Bitmap(64, 64)) {
                using (Graphics g = Graphics.FromImage(bmp)) { g.Clear(Color.FromArgb(19, 27, 45)); Draw(g, new Rectangle(0, 0, 64, 64)); }
                IntPtr h = bmp.GetHicon();
                try { using (Icon icon = Icon.FromHandle(h)) using (var file = File.Create(path)) icon.Save(file); }
                finally { DestroyIcon(h); }
            }
        }
    }

    internal sealed class MascotView : Control {
        public MascotView() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e) { MascotArt.Draw(e.Graphics, new Rectangle(0, 0, Width, Height)); }
    }

    internal sealed partial class Dashboard : Form {
        private const string ReportDirectory = "Mouargani Tools";
        private readonly Color text = Color.FromArgb(235, 243, 255);
        private readonly Color muted = Color.FromArgb(155, 172, 195);
        private Label status, cpuValue, ramValue, pingValue, linkValue, beforeValue, afterValue, gameValue, resultValue, trafficValue;
        private TextBox target;
        private NumericUpDown fpsBefore, fpsAfter, madridBefore, madridAfter;
        private Button valorantButton, csButton, stopButton, testButton, cleanButton, reportButton;
        private System.Windows.Forms.Timer hudTimer;
        private PerformanceCounter cpuCounter;
        private NetworkInterface currentNic;
        private long lastReceived;
        private DateTime lastTrafficTime;
        private bool livePingBusy, busy, closing, boostActive;
        private string activeGame, oldPowerPlan, modeDetail = "Aucun";
        private string[] activeProcessNames;
        private readonly List<OldPriority> oldPriorities = new List<OldPriority>();
        private NetworkTest before, after;
        private readonly string reportPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ReportDirectory, "rapport.txt");

        private sealed class OldPriority { public int Pid; public string Name; public ProcessPriorityClass Value; }
        [StructLayout(LayoutKind.Sequential)] private struct MemoryStatus {
            public uint Length, Load;
            public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

        public Dashboard() {
            Text = "Mouargani Tools";
            ClientSize = new Size(1020, 748);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(14, 20, 34);
            ForeColor = text;
            Font = new Font("Segoe UI", 10f);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BuildUi();
            UpgradeUi();
            currentNic = PickInterface();
            UpdateLink();
            try { cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total"); cpuCounter.NextValue(); } catch { cpuCounter = null; }
            hudTimer = new System.Windows.Forms.Timer();
            hudTimer.Interval = 2000;
            hudTimer.Tick += HudTick;
            hudTimer.Start();
            HudTick(this, EventArgs.Empty);
            FormClosing += OnClosing;
        }

        private static GraphicsPath Rounded(Rectangle rect, int radius) {
            var p = new GraphicsPath();
            int d = radius * 2;
            p.AddArc(rect.X, rect.Y, d, d, 180, 90);
            p.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            p.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            p.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        protected override void OnPaint(PaintEventArgs e) {
            PaintNewBackground(e.Graphics);
            return;
#pragma warning disable 162
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(15, 24, 41), Color.FromArgb(9, 13, 25), 90f)) e.Graphics.FillRectangle(bg, ClientRectangle);
            Card(e.Graphics, 675, 22, 103, 100, Color.FromArgb(28, 42, 61));
            Card(e.Graphics, 786, 22, 103, 100, Color.FromArgb(28, 42, 61));
            Card(e.Graphics, 897, 22, 103, 100, Color.FromArgb(28, 42, 61));
            Card(e.Graphics, 24, 154, 472, 112, Color.FromArgb(26, 39, 58));
            Card(e.Graphics, 504, 154, 492, 112, Color.FromArgb(26, 39, 58));
            Card(e.Graphics, 24, 278, 972, 173, Color.FromArgb(23, 34, 52));
            Card(e.Graphics, 24, 463, 972, 166, Color.FromArgb(23, 34, 52));
            Card(e.Graphics, 24, 641, 972, 78, Color.FromArgb(23, 34, 52));
#pragma warning restore 162
        }
        private static void Card(Graphics g, int x, int y, int w, int h, Color color) {
            using (var path = Rounded(new Rectangle(x, y, w, h), 16)) {
                using (var brush = new SolidBrush(color)) g.FillPath(brush, path);
                using (var pen = new Pen(Color.FromArgb(45, 72, 99))) g.DrawPath(pen, path);
            }
        }
        private Label L(string value, int x, int y, int w, int h, float size, Color color, bool bold) {
            var l = new Label { Text = value, Location = new Point(x, y), Size = new Size(w, h), BackColor = Color.Transparent, ForeColor = color, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular) };
            Controls.Add(l); return l;
        }
        private Button B(string value, int x, int y, int w, int h, Color color) {
            var b = new Button { Text = value, Location = new Point(x, y), Size = new Size(w, h), FlatStyle = FlatStyle.Flat, BackColor = color, ForeColor = Color.White, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            b.FlatAppearance.BorderSize = 0;
            Controls.Add(b); return b;
        }
        private NumericUpDown N(int x, int y) {
            var n = new NumericUpDown { Location = new Point(x, y), Size = new Size(75, 30), Maximum = 1000, BackColor = Color.FromArgb(30, 43, 61), ForeColor = text };
            Controls.Add(n); return n;
        }
        private void BuildUi() {
            Controls.Add(new MascotView { Location = new Point(22, 14), Size = new Size(116, 116) });
            L("Mouargani Tools", 151, 22, 490, 49, 25, text, true);
            L("Ton tableau de bord pour jouer plus confortablement", 153, 70, 495, 30, 11, muted, false);
            status = L("Prêt. Choisis ton jeu.", 153, 103, 500, 30, 10, Color.FromArgb(90, 220, 240), false);
            L("CPU", 692, 37, 80, 24, 9, muted, true);
            L("RAM", 803, 37, 80, 24, 9, muted, true);
            L("PING", 914, 37, 80, 24, 9, muted, true);
            cpuValue = L("--", 692, 66, 80, 40, 18, text, true);
            ramValue = L("--", 803, 66, 80, 40, 18, text, true);
            pingValue = L("--", 912, 66, 86, 40, 16, text, true);
            L("VALORANT", 43, 166, 220, 27, 10, Color.FromArgb(255, 116, 127), true);
            L("CS2 / CS:GO", 524, 166, 220, 27, 10, Color.FromArgb(255, 194, 94), true);
            valorantButton = B("BOOST VALORANT  |  FPS + PING", 43, 197, 433, 53, Color.FromArgb(213, 66, 89));
            csButton = B("BOOST COUNTER-STRIKE  |  FPS + PING", 523, 197, 453, 53, Color.FromArgb(191, 119, 46));
            valorantButton.Click += async (s, e) => await Boost("Valorant", new string[] { "VALORANT-Win64-Shipping", "VALORANT" });
            csButton.Click += async (s, e) => await Boost("Counter-Strike 2 / CS:GO", new string[] { "cs2", "csgo" });
            L("RÉSEAU", 43, 290, 200, 29, 13, text, true);
            L("Cible de test", 43, 326, 123, 26, 10, muted, false);
            target = new TextBox { Text = "1.1.1.1", Location = new Point(162, 324), Size = new Size(170, 30), BackColor = Color.FromArgb(31, 45, 65), ForeColor = text, BorderStyle = BorderStyle.FixedSingle };
            Controls.Add(target);
            testButton = B("Tester réseau", 345, 318, 175, 40, Color.FromArgb(43, 117, 173));
            stopButton = B("Arrêter le boost", 785, 318, 190, 40, Color.FromArgb(65, 79, 101));
            testButton.Click += async (s, e) => await TestNetwork();
            stopButton.Click += (s, e) => { RestoreBoost(); status.Text = "Boost arrêté. Réglages précédents restaurés."; };
            beforeValue = L("Avant : en attente", 43, 370, 920, 27, 10, text, false);
            afterValue = L("Après : en attente", 43, 399, 920, 27, 10, text, false);
            linkValue = L("Liaison : vérification...", 534, 326, 245, 29, 10, muted, false);
            trafficValue = L("", 43, 428, 920, 24, 9, muted, false);
            L("RÉSULTATS DANS LE JEU", 43, 476, 420, 29, 13, text, true);
            L("FPS moyen avant", 43, 518, 137, 25, 10, muted, false); fpsBefore = N(180, 516);
            L("FPS moyen après", 278, 518, 139, 25, 10, muted, false); fpsAfter = N(420, 516);
            L("Ping serveur avant", 43, 557, 139, 25, 10, muted, false); madridBefore = N(180, 555);
            L("Ping serveur après", 278, 557, 139, 25, 10, muted, false); madridAfter = N(420, 555);
            reportButton = B("Enregistrer rapport", 750, 514, 225, 45, Color.FromArgb(41, 132, 155));
            reportButton.Click += (s, e) => { SaveReport(); status.Text = "Rapport enregistré dans AppData."; };
            resultValue = L("Saisis les chiffres relevés dans le jeu pour comparer FPS et ping serveur.", 43, 592, 920, 27, 10, text, false);
            fpsBefore.ValueChanged += (s, e) => UpdateComparison(); fpsAfter.ValueChanged += (s, e) => UpdateComparison();
            madridBefore.ValueChanged += (s, e) => UpdateComparison(); madridAfter.ValueChanged += (s, e) => UpdateComparison();
            cleanButton = B("CLEAR CACHE / TEMP", 43, 655, 293, 49, Color.FromArgb(85, 88, 167));
            cleanButton.Click += async (s, e) => await CleanTemp();
            L("Aperçu + confirmation. Fichiers temporaires de plus de 7 jours seulement.", 355, 659, 620, 29, 10, text, false);
            L("Téléchargements, navigateurs et jeux conservés.", 355, 687, 620, 24, 9, muted, false);
            gameValue = L("Mode inactif", 785, 361, 185, 26, 9, muted, false);
            L("Ping test ≠ ping du jeu", 785, 292, 190, 24, 9, muted, false);
        }

        private static NetworkInterface PickInterface() {
            try {
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                    .OrderByDescending(n => HasGateway(n))
                    .ThenByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                    .ThenByDescending(n => n.Speed).FirstOrDefault();
            } catch { return null; }
        }
        private static bool HasGateway(NetworkInterface n) {
            try { return n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)); }
            catch { return false; }
        }
        private static string Gateway(NetworkInterface n) {
            if (n == null) return null;
            try {
                var g = n.GetIPProperties().GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !x.Address.Equals(IPAddress.Any));
                return g == null ? null : g.Address.ToString();
            } catch { return null; }
        }
        private void UpdateLink() {
            if (currentNic == null) { linkValue.Text = "Liaison : indisponible"; return; }
            long mbps = currentNic.Speed / 1000000;
            linkValue.Text = "Liaison : " + mbps + " Mb/s";
            if (currentNic.NetworkInterfaceType == NetworkInterfaceType.Ethernet && mbps > 0 && mbps < 1000)
                trafficValue.Text = "Ethernet sous 1 Gb/s : vérifie câble et port du routeur pour le débit.";
        }

        private void HudTick(object sender, EventArgs e) {
            if (closing) return;
            try { if (cpuCounter != null) cpuValue.Text = Math.Round(cpuCounter.NextValue()) + " %"; } catch { cpuValue.Text = "--"; }
            try {
                var mem = new MemoryStatus(); mem.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
                if (GlobalMemoryStatusEx(ref mem)) ramValue.Text = mem.Load + " %";
            } catch { ramValue.Text = "--"; }
            try {
                if (currentNic != null) {
                    long now = currentNic.GetIPv4Statistics().BytesReceived;
                    DateTime time = DateTime.UtcNow;
                    if (lastTrafficTime != default(DateTime) && now >= lastReceived) {
                        double mbps = 8.0 * (now - lastReceived) / Math.Max(1, (time - lastTrafficTime).TotalSeconds) / 1000000;
                        string warning = mbps > 10 && boostActive ? "  |  Trafic élevé : vérifie les téléchargements." : "";
                        trafficValue.Text = "Réception : " + mbps.ToString("0.0") + " Mb/s" + warning + (currentNic.NetworkInterfaceType == NetworkInterfaceType.Ethernet && currentNic.Speed < 900000000 ? "  |  Liaison Ethernet limitée." : "");
                    }
                    lastReceived = now; lastTrafficTime = time;
                }
            } catch { }
            ApplyGamePriority();
            if (!livePingBusy && target != null && ValidTarget(target.Text.Trim())) {
                livePingBusy = true;
                string host = target.Text.Trim();
                Task.Run(() => NetworkTest.Instant(host)).ContinueWith(t => {
                    if (closing || IsDisposed) return;
                    try { BeginInvoke((Action)(() => { pingValue.Text = t.IsFaulted || !t.Result.HasValue ? "--" : t.Result.Value + " ms"; livePingBusy = false; })); }
                    catch { livePingBusy = false; }
                });
            }
        }
        private static bool ValidTarget(string value) {
            return value.Length > 0 && value.Length <= 253 && Regex.IsMatch(value, @"^[a-zA-Z0-9.:-]+$");
        }
        private void SetBusy(bool value) {
            busy = value;
            valorantButton.Enabled = !value; csButton.Enabled = !value;
            testButton.Enabled = !value; cleanButton.Enabled = !value;
            stopButton.Enabled = !value; target.Enabled = !value;
        }
        private async Task Boost(string game, string[] names) {
            if (busy) return;
            string host = target.Text.Trim();
            if (!ValidTarget(host)) { MessageBox.Show(this, "Saisis une adresse IP ou un domaine valide pour le test.", "Cible invalide"); return; }
            SetBusy(true);
            try {
                if (boostActive) RestoreBoost();
                currentNic = PickInterface(); UpdateLink();
                string gateway = Gateway(currentNic);
                status.Text = "Mesure avant pour " + game + "...";
                before = await Task.Run(() => NetworkTest.Run(host, gateway));
                if (closing) return;
                beforeValue.Text = "Avant ICMP : " + before.Internet.Short();
                status.Text = "Activation du mode " + game + "...";
                ApplyBoost(game, names);
                status.Text = "Mesure après sur la même cible...";
                after = await Task.Run(() => NetworkTest.Run(host, gateway));
                if (closing) return;
                afterValue.Text = "Après ICMP : " + after.Internet.Short();
                string change = before.Internet.Mean.HasValue && after.Internet.Mean.HasValue
                    ? " | Cible : " + (after.Internet.Mean.Value - before.Internet.Mean.Value).ToString("+0.#;-0.#;0") + " ms"
                    : " | Ping non comparable";
                status.Text = "Mode " + game + " activé (FPS à mesurer)" + change;
                if (before.Local.Count > 0 && after.Local.Count > 0)
                    trafficValue.Text = "Passerelle locale : " + before.Local.Short() + "  ->  " + after.Local.Short();
                SaveReport();
            } catch (Exception ex) { status.Text = "Erreur : " + ex.Message; }
            finally { if (!closing) SetBusy(false); }
        }
        private void ApplyBoost(string game, string[] names) {
            activeGame = game; activeProcessNames = names; boostActive = true;
            string current = PowerPlans.Active();
            if (current == PowerPlans.High) modeDetail = "Profil Haute performance déjà actif";
            else if (current != null && PowerPlans.Set(PowerPlans.High)) { oldPowerPlan = current; modeDetail = "Profil Haute performance activé"; }
            else modeDetail = "Profil d'alimentation non modifié";
            ApplyGamePriority();
            gameValue.Text = "Mode " + game + " actif";
        }
        private void ApplyGamePriority() {
            if (!boostActive || activeProcessNames == null) return;
            foreach (string name in activeProcessNames) {
                Process[] processes;
                try { processes = Process.GetProcessesByName(name); } catch { continue; }
                foreach (Process process in processes) {
                    try {
                        if (oldPriorities.Any(x => x.Pid == process.Id)) continue;
                        ProcessPriorityClass old = process.PriorityClass;
                        if (old == ProcessPriorityClass.Normal || old == ProcessPriorityClass.BelowNormal || old == ProcessPriorityClass.Idle) {
                            process.PriorityClass = ProcessPriorityClass.AboveNormal;
                            oldPriorities.Add(new OldPriority { Pid = process.Id, Name = process.ProcessName, Value = old });
                            modeDetail += " | Priorité " + process.ProcessName + " appliquée";
                        }
                    } catch { }
                    finally { process.Dispose(); }
                }
            }
        }
        private void RestoreBoost() {
            foreach (OldPriority item in oldPriorities) {
                try {
                    using (Process process = Process.GetProcessById(item.Pid))
                        if (String.Equals(process.ProcessName, item.Name, StringComparison.OrdinalIgnoreCase)) process.PriorityClass = item.Value;
                } catch { }
            }
            oldPriorities.Clear();
            if (oldPowerPlan != null && PowerPlans.Active() == PowerPlans.High) PowerPlans.Set(oldPowerPlan);
            oldPowerPlan = null; boostActive = false; activeGame = null; activeProcessNames = null;
            modeDetail = "Aucun";
            if (gameValue != null) gameValue.Text = "Mode inactif";
        }
        private async Task TestNetwork() {
            if (busy) return;
            string host = target.Text.Trim();
            if (!ValidTarget(host)) { MessageBox.Show(this, "Saisis une adresse IP ou un domaine valide.", "Cible invalide"); return; }
            SetBusy(true);
            try {
                currentNic = PickInterface(); UpdateLink();
                string gateway = Gateway(currentNic);
                status.Text = "Test réseau en cours...";
                NetworkTest test = await Task.Run(() => NetworkTest.Run(host, gateway));
                if (closing) return;
                before = test; after = null;
                beforeValue.Text = "Test ICMP : " + test.Internet.Short();
                afterValue.Text = gateway == null ? "Passerelle locale : non trouvée" : "Passerelle locale : " + test.Local.Short();
                status.Text = "Test terminé. Pour comparer, clique sur un bouton de jeu.";
                SaveReport();
            } catch (Exception ex) { status.Text = "Erreur de test : " + ex.Message; }
            finally { if (!closing) SetBusy(false); }
        }
        private async Task CleanTemp() {
            if (busy) return;
            SetBusy(true);
            try {
                status.Text = "Recherche des anciens fichiers temporaires...";
                TempScan scan = await Task.Run(() => TempScan.Find());
                if (closing) return;
                if (scan.Files.Count == 0) { status.Text = "Aucun fichier temporaire de plus de 7 jours à nettoyer."; return; }
                string message = "Nettoyer " + scan.Files.Count + " anciens fichiers temporaires (" + TempScan.Size(scan.Bytes) + ") ?\n\n" +
                    "Dossier : " + scan.Root + "\n\n" +
                    "Seuls les fichiers de plus de 7 jours seront supprimés. Les fichiers utilisés seront ignorés. Les téléchargements et données des jeux ne sont pas concernés.";
                if (MessageBox.Show(this, message, "Confirmer le nettoyage", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) {
                    status.Text = "Nettoyage annulé."; return;
                }
                status.Text = "Nettoyage en cours...";
                long removed = await Task.Run(() => scan.Delete());
                if (!closing) status.Text = "Nettoyage terminé : " + TempScan.Size(removed) + " libérés.";
            } catch (Exception ex) { status.Text = "Nettoyage interrompu : " + ex.Message; }
            finally { if (!closing) SetBusy(false); }
        }
        private void UpdateComparison() {
            var parts = new List<string>();
            if (fpsBefore.Value > 0 && fpsAfter.Value > 0)
                parts.Add("FPS : " + fpsBefore.Value + " → " + fpsAfter.Value + " (" + (fpsAfter.Value - fpsBefore.Value).ToString("+0;-0;0") + ")");
            if (madridBefore.Value > 0 && madridAfter.Value > 0)
                parts.Add("Ping serveur : " + madridBefore.Value + " → " + madridAfter.Value + " ms (" + (madridAfter.Value - madridBefore.Value).ToString("+0;-0;0") + " ms)");
            resultValue.Text = parts.Count == 0 ? "Saisis les chiffres relevés dans le jeu pour comparer FPS et ping serveur." : String.Join("  |  ", parts);
        }
        private void SaveReport() {
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(reportPath));
                var b = new StringBuilder();
                b.AppendLine("MOUARGANI TOOLS | RAPPORT").AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                b.AppendLine("Jeu : " + (activeGame ?? "Aucun"));
                b.AppendLine("Mode : " + modeDetail);
                b.AppendLine("Carte : " + (currentNic == null ? "Inconnue" : currentNic.Name + " | " + (currentNic.Speed / 1000000) + " Mb/s"));
                b.AppendLine("Cible ICMP : " + (target == null ? "" : target.Text.Trim()) + " (pas le serveur du jeu)");
                if (before != null) b.AppendLine("Avant / test : " + before.Internet.Short()).AppendLine("Passerelle avant : " + before.Local.Short());
                if (after != null) b.AppendLine("Après : " + after.Internet.Short()).AppendLine("Passerelle après : " + after.Local.Short());
                b.AppendLine("FPS moyen jeu : " + fpsBefore.Value + " -> " + fpsAfter.Value + " (0 = non mesuré)");
                b.AppendLine("Ping serveur jeu : " + madridBefore.Value + " -> " + madridAfter.Value + " ms (0 = non mesuré)");
                b.AppendLine("Note : les résultats du ping ICMP ne prédisent pas le ping du serveur de jeu.");
                File.WriteAllText(reportPath, b.ToString(), Encoding.UTF8);
                reportButton.Text = "Rapport enregistré";
            } catch (Exception ex) { status.Text = "Rapport impossible : " + ex.Message; }
        }
        private void OnClosing(object sender, FormClosingEventArgs e) {
            closing = true;
            if (hudTimer != null) hudTimer.Stop();
            RestoreBoost();
            if (cpuCounter != null) cpuCounter.Dispose();
        }
    }
}
