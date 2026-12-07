using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace LaptopSpeedMeter
{
    public sealed class ThemeColors
    {
        public Color BgWindow;
        public Color BgCard;
        public Color BgSubtle;
        public Color Border;
        public Color TextPrimary;
        public Color TextMuted;
        public Color DlAccent;
        public Color UlAccent;
        public Color OkAccent;
        public Color WarnAccent;
        public Color DangerAccent;

        public static ThemeColors ForMode(bool dark)
        {
            if (dark)
            {
                return new ThemeColors
                {
                    BgWindow = Color.FromArgb(11, 17, 30),
                    BgCard = Color.FromArgb(19, 28, 46),
                    BgSubtle = Color.FromArgb(27, 39, 63),
                    Border = Color.FromArgb(55, 76, 112),
                    TextPrimary = Color.FromArgb(237, 244, 255),
                    TextMuted = Color.FromArgb(148, 168, 202),
                    DlAccent = Color.FromArgb(56, 189, 248),
                    UlAccent = Color.FromArgb(192, 132, 252),
                    OkAccent = Color.FromArgb(52, 211, 153),
                    WarnAccent = Color.FromArgb(251, 191, 36),
                    DangerAccent = Color.FromArgb(248, 113, 113)
                };
            }
            return new ThemeColors
            {
                BgWindow = Color.FromArgb(238, 243, 250),
                BgCard = Color.FromArgb(255, 255, 255),
                BgSubtle = Color.FromArgb(226, 234, 246),
                Border = Color.FromArgb(182, 197, 222),
                TextPrimary = Color.FromArgb(15, 24, 42),
                TextMuted = Color.FromArgb(78, 96, 126),
                DlAccent = Color.FromArgb(2, 112, 209),
                UlAccent = Color.FromArgb(124, 58, 237),
                OkAccent = Color.FromArgb(5, 150, 105),
                WarnAccent = Color.FromArgb(217, 119, 6),
                DangerAccent = Color.FromArgb(220, 38, 38)
            };
        }
    }

    public sealed class AnimatedGaugeControl : Control
    {
        private sealed class FiberParticle
        {
            public float X;
            public float Y;
            public int Dir;
            public float Speed;
            public float Length;
            public int Alpha;
        }

        private readonly List<FiberParticle> _particles = new List<FiberParticle>();
        private readonly Random _rng = new Random();

        private double _dlTargetMbps;
        private double _ulTargetMbps;
        private double _dlCurrentMbps;
        private double _dlVelocity;
        private double _ulCurrentMbps;
        private double _ulVelocity;
        private double _peakHoldMbps;
        private double _maxScaleMbps = 100;

        private string _heroValue = "0.00";
        private string _heroUnit = "Mbps";
        private string _ulText = "0.00 Mbps";
        private bool _dark = true;
        private bool _particlesOn = true;
        private bool _springOn = true;
        private bool _paused = false;

        public AnimatedGaugeControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void UpdateTelemetry(double dlBytesPerSec, double ulBytesPerSec, double linkMbps, string displayUnit, bool dark, bool particlesOn, bool springOn, bool paused)
        {
            _dark = dark;
            _particlesOn = particlesOn && !paused;
            _springOn = springOn && !paused;
            _paused = paused;

            _dlTargetMbps = SpeedUnits.ConvertFromBytesPerSec(dlBytesPerSec, "Mbps");
            _ulTargetMbps = SpeedUnits.ConvertFromBytesPerSec(ulBytesPerSec, "Mbps");

            if (_dlTargetMbps > _peakHoldMbps) _peakHoldMbps = _dlTargetMbps;
            else _peakHoldMbps = Math.Max(_dlTargetMbps, _peakHoldMbps * 0.992);

            double top = Math.Max(_dlTargetMbps, Math.Max(_ulTargetMbps, _peakHoldMbps));
            double baseline = linkMbps > 50 ? linkMbps : 100;
            _maxScaleMbps = Math.Max(baseline, Math.Ceiling((top * 1.25) / 50.0) * 50.0);
            if (_maxScaleMbps < 50) _maxScaleMbps = 50;

            var dlFmt = SpeedUnits.FormatSpeed(dlBytesPerSec, displayUnit);
            var ulFmt = SpeedUnits.FormatSpeed(ulBytesPerSec, displayUnit);
            _heroValue = dlFmt.NumberText;
            _heroUnit = dlFmt.UnitText;
            _ulText = ulFmt.FullText;

            if (!_springOn)
            {
                _dlCurrentMbps = _dlTargetMbps;
                _ulCurrentMbps = _ulTargetMbps;
                _dlVelocity = 0;
                _ulVelocity = 0;
            }
        }

        public void StepAnimationFrame()
        {
            if (_springOn)
            {
                double fDl = (_dlTargetMbps - _dlCurrentMbps) * 0.19;
                _dlVelocity = (_dlVelocity + fDl) * 0.75;
                _dlCurrentMbps = Math.Max(0, _dlCurrentMbps + _dlVelocity);

                double fUl = (_ulTargetMbps - _ulCurrentMbps) * 0.19;
                _ulVelocity = (_ulVelocity + fUl) * 0.75;
                _ulCurrentMbps = Math.Max(0, _ulCurrentMbps + _ulVelocity);
            }

            if (_particlesOn && Width > 40 && Height > 40)
            {
                int dlWant = Math.Min(28, 3 + (int)(Math.Sqrt(_dlTargetMbps) * 2.4));
                int ulWant = Math.Min(16, 2 + (int)(Math.Sqrt(_ulTargetMbps) * 1.8));
                int total = dlWant + ulWant;

                while (_particles.Count < total)
                {
                    int dir = (_particles.Count < dlWant) ? 1 : -1;
                    _particles.Add(new FiberParticle
                    {
                        Dir = dir,
                        X = (float)(_rng.NextDouble() * Width),
                        Y = 12f + (float)(_rng.NextDouble() * Math.Max(20, Height - 24)),
                        Speed = 1.2f + (float)_rng.NextDouble() * 2.0f,
                        Length = 8f + (float)_rng.NextDouble() * 14f,
                        Alpha = 55 + _rng.Next(110)
                    });
                }
                if (_particles.Count > total) _particles.RemoveRange(total, _particles.Count - total);

                float dlMult = (float)(0.8 + Math.Min(6.5, Math.Log(1.0 + _dlTargetMbps) * 1.3));
                float ulMult = (float)(0.7 + Math.Min(5.5, Math.Log(1.0 + _ulTargetMbps) * 1.2));

                foreach (var p in _particles)
                {
                    float spd = p.Speed * (p.Dir == 1 ? dlMult : ulMult);
                    p.X += p.Dir * spd;
                    if (p.Dir == 1 && p.X > Width + 20) { p.X = -15; p.Y = 12f + (float)(_rng.NextDouble() * Math.Max(20, Height - 24)); }
                    else if (p.Dir == -1 && p.X < -20) { p.X = Width + 15; p.Y = 12f + (float)(_rng.NextDouble() * Math.Max(20, Height - 24)); }
                }
            }
            else
            {
                _particles.Clear();
            }

            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var th = ThemeColors.ForMode(_dark);

            g.Clear(th.BgCard);

            // Particle background stream
            if (_particlesOn)
            {
                foreach (var p in _particles)
                {
                    Color c = p.Dir == 1 ? th.DlAccent : th.UlAccent;
                    using (var pen = new Pen(Color.FromArgb(p.Alpha, c), 1.8f))
                    {
                        pen.StartCap = LineCap.Round;
                        pen.EndCap = LineCap.Round;
                        g.DrawLine(pen, p.X, p.Y, p.X - p.Dir * p.Length, p.Y);
                    }
                }
            }

            float cx = Width / 2f;
            float cy = Height * 0.60f;
            float r = Math.Min(Width * 0.38f, Height * 0.50f);
            if (r < 40) return;

            float startDeg = 140f;
            float sweepDeg = 260f;

            // Tracks
            using (var trackPen = new Pen(Color.FromArgb(_dark ? 45 : 35, th.TextMuted), 12f))
            {
                trackPen.StartCap = LineCap.Round;
                trackPen.EndCap = LineCap.Round;
                g.DrawArc(trackPen, cx - r, cy - r, r * 2, r * 2, startDeg, sweepDeg);
            }
            using (var ulTrackPen = new Pen(Color.FromArgb(_dark ? 32 : 25, th.TextMuted), 6f))
            {
                ulTrackPen.StartCap = LineCap.Round;
                ulTrackPen.EndCap = LineCap.Round;
                float rIn = r - 15f;
                g.DrawArc(ulTrackPen, cx - rIn, cy - rIn, rIn * 2, rIn * 2, startDeg, sweepDeg);
            }

            // Active arcs
            float dlFrac = (float)Math.Min(1.0, _dlCurrentMbps / _maxScaleMbps);
            float ulFrac = (float)Math.Min(1.0, _ulCurrentMbps / _maxScaleMbps);
            float peakFrac = (float)Math.Min(1.0, _peakHoldMbps / _maxScaleMbps);

            if (dlFrac > 0.002f)
            {
                using (var glowPen = new Pen(Color.FromArgb(55, th.DlAccent), 18f))
                {
                    glowPen.StartCap = LineCap.Round;
                    glowPen.EndCap = LineCap.Round;
                    g.DrawArc(glowPen, cx - r, cy - r, r * 2, r * 2, startDeg, dlFrac * sweepDeg);
                }
                using (var dlPen = new Pen(th.DlAccent, 12f))
                {
                    dlPen.StartCap = LineCap.Round;
                    dlPen.EndCap = LineCap.Round;
                    g.DrawArc(dlPen, cx - r, cy - r, r * 2, r * 2, startDeg, dlFrac * sweepDeg);
                }
            }

            if (ulFrac > 0.002f)
            {
                using (var ulPen = new Pen(th.UlAccent, 6f))
                {
                    ulPen.StartCap = LineCap.Round;
                    ulPen.EndCap = LineCap.Round;
                    float rIn = r - 15f;
                    g.DrawArc(ulPen, cx - rIn, cy - rIn, rIn * 2, rIn * 2, startDeg, ulFrac * sweepDeg);
                }
            }

            // Ticks
            using (var tickFont = new Font("Segoe UI", 7.5f, FontStyle.Bold))
            using (var tickBrush = new SolidBrush(th.TextMuted))
            using (var tickPen = new Pen(th.Border, 1.3f))
            {
                for (int i = 0; i <= 8; i++)
                {
                    double frac = i / 8.0;
                    double rad = (startDeg + frac * sweepDeg) * Math.PI / 180.0;
                    float x1 = cx + (float)Math.Cos(rad) * (r - 8);
                    float y1 = cy + (float)Math.Sin(rad) * (r - 8);
                    float x2 = cx + (float)Math.Cos(rad) * (r + 5);
                    float y2 = cy + (float)Math.Sin(rad) * (r + 5);
                    g.DrawLine(tickPen, x1, y1, x2, y2);

                    if (i % 2 == 0)
                    {
                        float lx = cx + (float)Math.Cos(rad) * (r + 17);
                        float ly = cy + (float)Math.Sin(rad) * (r + 17);
                        string lbl = Math.Round(frac * _maxScaleMbps).ToString("0");
                        var sz = g.MeasureString(lbl, tickFont);
                        g.DrawString(lbl, tickFont, tickBrush, lx - sz.Width / 2f, ly - sz.Height / 2f);
                    }
                }
            }

            // Peak hold marker
            if (peakFrac > 0.01f)
            {
                double prad = (startDeg + peakFrac * sweepDeg) * Math.PI / 180.0;
                using (var pPen = new Pen(th.WarnAccent, 2.2f))
                {
                    g.DrawLine(pPen,
                        cx + (float)Math.Cos(prad) * (r - 10), cy + (float)Math.Sin(prad) * (r - 10),
                        cx + (float)Math.Cos(prad) * (r + 8), cy + (float)Math.Sin(prad) * (r + 8));
                }
            }

            // Needle
            double nRad = (startDeg + dlFrac * sweepDeg) * Math.PI / 180.0;
            float nx = cx + (float)Math.Cos(nRad) * (r - 18);
            float ny = cy + (float)Math.Sin(nRad) * (r - 18);
            using (var needlePen = new Pen(th.DlAccent, 2.8f))
            {
                needlePen.StartCap = LineCap.Round;
                needlePen.EndCap = LineCap.Round;
                g.DrawLine(needlePen, cx, cy, nx, ny);
            }
            using (var hubBrush = new SolidBrush(th.BgCard))
            using (var hubPen = new Pen(th.DlAccent, 2.5f))
            {
                g.FillEllipse(hubBrush, cx - 6, cy - 6, 12, 12);
                g.DrawEllipse(hubPen, cx - 6, cy - 6, 12, 12);
            }

            // Numeric readout inside lower gauge
            using (var fNum = new Font("Segoe UI", 18f, FontStyle.Bold))
            using (var fUnit = new Font("Segoe UI Semibold", 9.5f))
            using (var fUl = new Font("Segoe UI Semibold", 8.5f))
            using (var bPrim = new SolidBrush(th.TextPrimary))
            using (var bDl = new SolidBrush(th.DlAccent))
            using (var bUl = new SolidBrush(th.UlAccent))
            {
                string dlShow = "\u2193 " + _heroValue;
                var szNum = g.MeasureString(dlShow, fNum);
                var szUnit = g.MeasureString(_heroUnit, fUnit);
                float totalW = szNum.Width + szUnit.Width;
                float textX = cx - totalW / 2f;
                float textY = cy + 16f;
                g.DrawString(dlShow, fNum, bPrim, textX, textY);
                g.DrawString(_heroUnit, fUnit, bDl, textX + szNum.Width - 4f, textY + 11f);

                string ulShow = "\u2191 " + _ulText;
                var szUl = g.MeasureString(ulShow, fUl);
                g.DrawString(ulShow, fUl, bUl, cx - szUl.Width / 2f, textY + 32f);
            }
        }
    }

    public sealed class OscilloscopeControl : Control
    {
        private List<TelemetrySample> _samples = new List<TelemetrySample>();
        private string _unit = "Auto";
        private string _style = "Spline";
        private bool _dark = true;

        public OscilloscopeControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public void SetData(List<TelemetrySample> samples, string unit, string style, bool dark)
        {
            _samples = samples ?? new List<TelemetrySample>();
            _unit = unit;
            _style = style;
            _dark = dark;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var th = ThemeColors.ForMode(_dark);
            g.Clear(th.BgCard);

            int padL = 44, padR = 10, padT = 12, padB = 18;
            int w = Math.Max(40, Width - padL - padR);
            int h = Math.Max(30, Height - padT - padB);

            double maxBps = 625000.0; // min 5 Mbps scale
            foreach (var s in _samples)
            {
                if (s.RxBytesPerSec > maxBps) maxBps = s.RxBytesPerSec;
                if (s.TxBytesPerSec > maxBps) maxBps = s.TxBytesPerSec;
            }
            maxBps *= 1.2;

            using (var gridPen = new Pen(Color.FromArgb(40, th.TextMuted), 1f))
            using (var lblFont = new Font("Segoe UI", 7.5f))
            using (var lblBrush = new SolidBrush(th.TextMuted))
            {
                for (int i = 0; i <= 3; i++)
                {
                    float frac = i / 3f;
                    float y = padT + h - frac * h;
                    g.DrawLine(gridPen, padL, y, padL + w, y);
                    var fmt = SpeedUnits.FormatSpeed(frac * maxBps, _unit == "Auto" ? "Mbps" : _unit);
                    g.DrawString(fmt.NumberText, lblFont, lblBrush, 4, y - 7);
                }
                string unitTitle = _unit == "Auto" ? "Mbps" : _unit;
                g.DrawString(unitTitle, lblFont, lblBrush, 4, 2);
            }

            if (_samples.Count < 2) return;

            var dlPts = new PointF[_samples.Count];
            var ulPts = new PointF[_samples.Count];
            for (int i = 0; i < _samples.Count; i++)
            {
                float x = padL + (i / (float)(_samples.Count - 1)) * w;
                float yDl = padT + h - (float)Math.Min(1.0, _samples[i].RxBytesPerSec / maxBps) * h;
                float yUl = padT + h - (float)Math.Min(1.0, _samples[i].TxBytesPerSec / maxBps) * h;
                dlPts[i] = new PointF(x, yDl);
                ulPts[i] = new PointF(x, yUl);
            }

            DrawSeries(g, dlPts, padT + h, th.DlAccent, 75);
            DrawSeries(g, ulPts, padT + h, th.UlAccent, 45);
        }

        private void DrawSeries(Graphics g, PointF[] pts, float baseY, Color color, int fillAlpha)
        {
            if (_style == "Bars")
            {
                float barW = Math.Max(2f, (Width - 54f) / pts.Length - 1f);
                using (var br = new SolidBrush(Color.FromArgb(fillAlpha + 60, color)))
                {
                    foreach (var p in pts)
                    {
                        float bh = Math.Max(1f, baseY - p.Y);
                        g.FillRectangle(br, p.X - barW / 2f, p.Y, barW, bh);
                    }
                }
                return;
            }

            using (var path = new GraphicsPath())
            {
                if (_style == "Stepped")
                {
                    for (int i = 1; i < pts.Length; i++)
                    {
                        path.AddLine(pts[i - 1], new PointF(pts[i].X, pts[i - 1].Y));
                        path.AddLine(new PointF(pts[i].X, pts[i - 1].Y), pts[i]);
                    }
                }
                else
                {
                    path.AddCurve(pts, 0.45f);
                }

                using (var pen = new Pen(color, 2.0f))
                {
                    g.DrawPath(pen, path);
                }

                path.AddLine(pts[pts.Length - 1], new PointF(pts[pts.Length - 1].X, baseY));
                path.AddLine(new PointF(pts[pts.Length - 1].X, baseY), new PointF(pts[0].X, baseY));
                path.CloseFigure();

                using (var grad = new LinearGradientBrush(new PointF(0, 10), new PointF(0, baseY + 2),
                    Color.FromArgb(fillAlpha, color), Color.FromArgb(5, color)))
                {
                    g.FillPath(grad, path);
                }
            }
        }
    }
}
