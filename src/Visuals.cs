using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace MouarganiTools {
    internal sealed partial class Dashboard {
        private ComparisonCanvas comparison;
        private System.Windows.Forms.Timer motion;
        private float entrance;
        private readonly Dictionary<Button, float> hover = new Dictionary<Button, float>();
        private readonly HashSet<Button> hovered = new HashSet<Button>();
        private void UpgradeUi() {
            ClientSize = new Size(1180, 790);
            foreach (Control c in Controls) if (c is Label || c is MascotView) c.Visible = false;
            var mascot = new MascotView { Bounds = new Rectangle(24, 23, 75, 75) }; Controls.Add(mascot);
            L("MOUARGANI", 111, 28, 340, 35, 22, text, true);
            L("TOOLS   /   PERFORMANCE LAB", 114, 68, 350, 25, 9, muted, true);
            L("01  /  CHOISIS TON JEU", 32, 131, 370, 26, 10, muted, true);
            Move(valorantButton, 32, 170, 280, 66); valorantButton.Text = "VALORANT    →";
            Move(csButton, 32, 249, 280, 66); csButton.Text = "COUNTER-STRIKE    →";
            L("Profil performance + priorité du jeu\nMesure réseau avant / après", 36, 328, 274, 53, 10, muted, false);
            Move(stopButton, 32, 390, 280, 40); stopButton.Text = "Terminer la session";
            L("02  /  TON RÉSEAU", 32, 466, 280, 25, 10, muted, true);
            Move(target, 32, 503, 145, 29); Move(testButton, 187, 498, 125, 39); testButton.Text = "Analyser";
            Move(linkValue, 35, 550, 275, 27); Move(trafficValue, 35, 580, 275, 66);
            Move(cleanButton, 32, 668, 280, 46); cleanButton.Text = "Nettoyer les temporaires";
            L("Aperçu avant suppression · plus de 7 jours", 33, 726, 285, 35, 8, muted, false);
            Move(status, 358, 738, 784, 38);
            Move(cpuValue, 775, 47, 102, 40); Move(ramValue, 907, 47, 104, 40); Move(pingValue, 1036, 47, 112, 40);
            L("CPU", 775, 24, 80, 20, 8, muted, true); L("RAM", 907, 24, 80, 20, 8, muted, true); L("PING CIBLE", 1036, 24, 110, 20, 8, muted, true);
            comparison = new ComparisonCanvas(); comparison.Bounds = new Rectangle(350, 124, 800, 418); Controls.Add(comparison);
            L("MESURES RELEVÉES DANS LE JEU", 370, 567, 650, 27, 10, text, true);
            L("FPS  AVANT / APRÈS", 370, 602, 240, 23, 8, muted, true);
            Move(fpsBefore, 370, 633, 88, 31); Move(fpsAfter, 475, 633, 88, 31);
            L("PING SERVEUR  AVANT / APRÈS", 600, 602, 300, 23, 8, muted, true);
            Move(madridBefore, 600, 633, 88, 31); Move(madridAfter, 705, 633, 88, 31);
            Move(reportButton, 880, 622, 246, 43); reportButton.Text = "Enregistrer le bilan";
            L("Même scène, mêmes réglages. 0 = pas encore mesuré.", 370, 686, 750, 23, 9, muted, false);
            foreach (Button b in Controls.OfType<Button>()) {
                hover[b] = 0;
                b.BackColor = b == valorantButton ? Color.FromArgb(143, 78, 222) : b == csButton ? Color.FromArgb(23, 131, 152) : Color.FromArgb(37, 46, 66);
                b.Tag = b.BackColor;
                b.MouseEnter += (s, e) => hovered.Add((Button)s);
                b.MouseLeave += (s, e) => hovered.Remove((Button)s);
                using (GraphicsPath p = Rounded(new Rectangle(0, 0, b.Width, b.Height), 10)) b.Region = new Region(p);
            }
            Opacity = 0;
            motion = new System.Windows.Forms.Timer { Interval = 33 };
            motion.Tick += (s, e) => {
                if (closing) return;
                entrance = Math.Min(1, entrance + .07f); Opacity = entrance;
                foreach (Button b in hover.Keys.ToArray()) {
                    float next = hover[b] + ((hovered.Contains(b) ? 1 : 0) - hover[b]) * .2f; hover[b] = next;
                    Color c = (Color)b.Tag;
                    b.BackColor = Color.FromArgb(Math.Min(255, c.R + (int)(next * 22)), Math.Min(255, c.G + (int)(next * 22)), Math.Min(255, c.B + (int)(next * 28)));
                }
                if (WindowState != FormWindowState.Minimized && ContainsFocus) {
                    comparison.FpsA = (double)fpsBefore.Value; comparison.FpsB = (double)fpsAfter.Value;
                    comparison.PingA = before == null ? null : before.Internet.Mean;
                    comparison.PingB = after == null ? null : after.Internet.Mean;
                    comparison.Active = boostActive; comparison.Busy = busy;
                    comparison.Advance();
                }
            };
            motion.Start();
            FormClosed += (s, e) => { motion.Stop(); motion.Dispose(); };
            pingValue.TextChanged += (s, e) => { double n; if (Double.TryParse(pingValue.Text.Replace("ms", "").Trim(), out n)) comparison.AddPing(n); };
        }
        private new void Move(Control c, int x, int y, int w, int h) { c.Bounds = new Rectangle(x, y, w, h); c.Visible = true; }
        private void PaintNewBackground(Graphics g) {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new LinearGradientBrush(ClientRectangle, Color.FromArgb(13, 18, 32), Color.FromArgb(7, 10, 20), 40f)) g.FillRectangle(brush, ClientRectangle);
            Card(g, 16, 116, 312, 656, Color.FromArgb(18, 25, 42));
            Card(g, 350, 550, 800, 175, Color.FromArgb(18, 25, 42));
            using (var pen = new Pen(Color.FromArgb(65, 122, 149))) g.DrawLine(pen, 352, 105, 1148, 105);
        }
    }

    internal sealed class ComparisonCanvas : Control {
        public double FpsA, FpsB;
        public double? PingA, PingB;
        public bool Active, Busy;
        private double shownA, shownB;
        private float phase;
        private readonly List<double> history = new List<double>();
        public ComparisonCanvas() { DoubleBuffered = true; BackColor = Color.FromArgb(12, 18, 31); }
        public void AddPing(double n) { history.Add(n); if (history.Count > 60) history.RemoveAt(0); }
        public void Advance() { phase += .045f; shownA += (FpsA - shownA) * .12; shownB += (FpsB - shownB) * .12; Invalidate(); }
        private void TextAt(Graphics g, string text, float x, float y, float size, Color c, bool bold) {
            using (var f = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)) using (var b = new SolidBrush(c)) g.DrawString(text, f, b, x, y);
        }
        protected override void OnPaint(PaintEventArgs e) {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            Color cyan = Color.FromArgb(77, 225, 217), violet = Color.FromArgb(184, 137, 255), faint = Color.FromArgb(140, 157, 183);
            TextAt(g, "SESSION / LIVE", 20, 14, 9, cyan, true);
            TextAt(g, Busy ? "Analyse en cours…" : Active ? "Session activée" : "Prêt pour ta prochaine partie", 20, 41, 22, Color.White, true);
            using (var dot = new SolidBrush(Color.FromArgb(150 + (int)(80 * Math.Sin(phase)), cyan))) g.FillEllipse(dot, 760, 22, 10, 10);
            Metric(g, "FRÉQUENCE D'IMAGES", "FPS · relevés dans le jeu", 20, 100, FpsA > 0 ? shownA.ToString("0") : "—", FpsB > 0 ? shownB.ToString("0") : "—", violet);
            Metric(g, "LATENCE RÉSEAU", "ms · cible ICMP, hors serveur de jeu", 410, 100, PingA.HasValue ? PingA.Value.ToString("0.#") : "—", PingB.HasValue ? PingB.Value.ToString("0.#") : "—", cyan);
            TextAt(g, "PING EN DIRECT", 22, 270, 9, faint, true);
            TextAt(g, "Historique des variations mesurées", 490, 270, 9, faint, false);
            for (int i = 0; i < 3; i++) using (var p = new Pen(Color.FromArgb(28, 52, 73))) g.DrawLine(p, 24, 314 + i * 36, 774, 314 + i * 36);
            if (history.Count > 1) {
                double max = Math.Max(20, history.Max() * 1.2);
                var points = new PointF[history.Count];
                for (int i = 0; i < history.Count; i++) points[i] = new PointF(24 + i * 750f / Math.Max(1, history.Count - 1), 397 - (float)(history[i] / max * 89));
                using (var glow = new Pen(Color.FromArgb(35, cyan), 8)) g.DrawLines(glow, points);
                using (var line = new Pen(cyan, 2)) g.DrawLines(line, points);
            } else TextAt(g, "La courbe apparaît après les premières mesures.", 30, 340, 11, faint, false);
        }
        private void Metric(Graphics g, string title, string unit, int x, int y, string a, string b, Color accent) {
            using (var brush = new SolidBrush(Color.FromArgb(22, 31, 49))) g.FillRectangle(brush, x, y, 370, 149);
            using (var pen = new Pen(accent, 2)) g.DrawLine(pen, x, y, x + 52, y);
            TextAt(g, title, x + 15, y + 13, 9, accent, true);
            TextAt(g, "AVANT", x + 15, y + 43, 8, Color.SlateGray, true); TextAt(g, "APRÈS", x + 205, y + 43, 8, Color.SlateGray, true);
            TextAt(g, a, x + 11, y + 60, 30, Color.White, true); TextAt(g, "→", x + 154, y + 68, 20, accent, false); TextAt(g, b, x + 201, y + 60, 30, accent, true);
            TextAt(g, unit, x + 15, y + 122, 8, Color.FromArgb(150, 167, 190), false);
        }
    }
}
