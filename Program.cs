// ============================================================================
// AquaDesk 2.2 - True Alpha LiquidGlass ASCII Aquarium Widget
// Windows 10, built-in .NET Framework csc.exe, C# 5 compatible.
//
// Fixes:
// - Real per-pixel alpha via UpdateLayeredWindow.
// - No drag/resize debug text.
// - No rectangular shine artifact.
// - Rounded glass clipping.
// - Modern dark control panel.
// - 5 LiquidGlass presets + custom RGB.
// - Widget mode by default. No forced overlay fallback.
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AquaDesk
{
    static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
            public POINT(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int CX;
            public int CY;
            public SIZE(int cx, int cy) { CX = cx; CY = cy; }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll")] public static extern IntPtr FindWindow(string cls, string win);
        [DllImport("user32.dll", EntryPoint = "FindWindowExW")] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, IntPtr win);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lp);
        [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint msg, IntPtr wp, IntPtr lp, uint flags, uint timeout, out IntPtr result);
        [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr hWnd, IntPtr newParent);
        [DllImport("user32.dll")] public static extern IntPtr GetParent(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int idx);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr hWnd, int idx, int val);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT r);
        [DllImport("user32.dll")] public static extern int GetClassName(IntPtr hWnd, StringBuilder sb, int max);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, uint dwFlags);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);

        public const int GWL_STYLE = -16;
        public const int GWL_EXSTYLE = -20;
        public const int WS_CHILD = 0x40000000;
        public const int WS_POPUP = unchecked((int)0x80000000);
        public const int WS_EX_LAYERED = 0x80000;
        public const int WS_EX_TRANSPARENT = 0x20;
        public const int WS_EX_TOOLWINDOW = 0x80;
        public const int WS_EX_NOACTIVATE = 0x08000000;
        public const uint SWP_FRAME = 0x1 | 0x2 | 0x4 | 0x20;
        public const uint ULW_ALPHA = 0x2;
        public const byte AC_SRC_OVER = 0;
        public const byte AC_SRC_ALPHA = 1;

        public static IntPtr FindDesktopWorkerW()
        {
            IntPtr progman = FindWindow("Progman", null);
            IntPtr result;
            SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, 0, 1000, out result);

            IntPtr workerw = IntPtr.Zero;
            EnumWindows(delegate(IntPtr top, IntPtr lp)
            {
                IntPtr defView = FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", IntPtr.Zero);
                if (defView != IntPtr.Zero)
                    workerw = FindWindowEx(IntPtr.Zero, top, "WorkerW", IntPtr.Zero);
                return true;
            }, IntPtr.Zero);

            return workerw;
        }

        public static void AddExStyle(IntPtr h, int style)
        {
            int ex = GetWindowLong(h, GWL_EXSTYLE);
            SetWindowLong(h, GWL_EXSTYLE, ex | style);
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAME);
        }

        public static void RemoveExStyle(IntPtr h, int style)
        {
            int ex = GetWindowLong(h, GWL_EXSTYLE);
            SetWindowLong(h, GWL_EXSTYLE, ex & ~style);
            SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, SWP_FRAME);
        }
    }

    class GlassPreset
    {
        public string Key;
        public string Name;
        public Color Color;
        public int Alpha;

        public GlassPreset(string key, string name, Color color, int alpha)
        {
            Key = key;
            Name = name;
            Color = color;
            Alpha = alpha;
        }
    }

    class Settings
    {
        public string Mode = "widget";       // widget | desktop | overlay
        public string Preset = "aurora";

        public int X = 120;
        public int Y = 120;
        public int W = 900;
        public int H = 520;

        public int FishCount = 12;
        public int Fps = 12;
        public int FontPx = 15;

        public int GlassAlpha = 52;
        public int WaterR = 42;
        public int WaterG = 105;
        public int WaterB = 160;

        public bool Bubbles = true;
        public bool Plants = true;
        public bool Castle = true;
        public bool Snail = true;
        public bool Jelly = true;
        public bool ShowFrame = true;

        public bool SmallFish = true;
        public bool DartFish = true;
        public bool MediumFish = true;
        public bool BigFish = true;
        public bool AngelFish = true;
        public bool EelFish = true;

        static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AquaDesk"); }
        }

        static string IniPath
        {
            get { return Path.Combine(Dir, "settings.ini"); }
        }

        public void Load()
        {
            try
            {
                if (!File.Exists(IniPath)) return;

                foreach (string line in File.ReadAllLines(IniPath))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();

                    int n;
                    bool b;

                    if (k == "mode") Mode = NormalizeMode(v);
                    else if (k == "preset") Preset = v;
                    else if (k == "x" && int.TryParse(v, out n)) X = n;
                    else if (k == "y" && int.TryParse(v, out n)) Y = n;
                    else if (k == "w" && int.TryParse(v, out n)) W = Clamp(n, 360, 2400);
                    else if (k == "h" && int.TryParse(v, out n)) H = Clamp(n, 220, 1600);
                    else if (k == "fish" && int.TryParse(v, out n)) FishCount = Clamp(n, 1, 60);
                    else if (k == "fps" && int.TryParse(v, out n)) Fps = Clamp(n, 4, 60);
                    else if (k == "font" && int.TryParse(v, out n)) FontPx = Clamp(n, 10, 28);
                    else if (k == "glass" && int.TryParse(v, out n)) GlassAlpha = Clamp(n, 0, 170);
                    else if (k == "waterR" && int.TryParse(v, out n)) WaterR = Clamp(n, 0, 255);
                    else if (k == "waterG" && int.TryParse(v, out n)) WaterG = Clamp(n, 0, 255);
                    else if (k == "waterB" && int.TryParse(v, out n)) WaterB = Clamp(n, 0, 255);
                    else if (k == "bubbles" && bool.TryParse(v, out b)) Bubbles = b;
                    else if (k == "plants" && bool.TryParse(v, out b)) Plants = b;
                    else if (k == "castle" && bool.TryParse(v, out b)) Castle = b;
                    else if (k == "snail" && bool.TryParse(v, out b)) Snail = b;
                    else if (k == "jelly" && bool.TryParse(v, out b)) Jelly = b;
                    else if (k == "frame" && bool.TryParse(v, out b)) ShowFrame = b;
                    else if (k == "small" && bool.TryParse(v, out b)) SmallFish = b;
                    else if (k == "dart" && bool.TryParse(v, out b)) DartFish = b;
                    else if (k == "medium" && bool.TryParse(v, out b)) MediumFish = b;
                    else if (k == "big" && bool.TryParse(v, out b)) BigFish = b;
                    else if (k == "angel" && bool.TryParse(v, out b)) AngelFish = b;
                    else if (k == "eel" && bool.TryParse(v, out b)) EelFish = b;
                }

                if (!AnySpecies()) SmallFish = true;
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllLines(IniPath, new string[]
                {
                    "# AquaDesk 2.2 settings",
                    "mode=" + Mode,
                    "preset=" + Preset,
                    "x=" + X,
                    "y=" + Y,
                    "w=" + W,
                    "h=" + H,
                    "fish=" + FishCount,
                    "fps=" + Fps,
                    "font=" + FontPx,
                    "glass=" + GlassAlpha,
                    "waterR=" + WaterR,
                    "waterG=" + WaterG,
                    "waterB=" + WaterB,
                    "bubbles=" + Bubbles,
                    "plants=" + Plants,
                    "castle=" + Castle,
                    "snail=" + Snail,
                    "jelly=" + Jelly,
                    "frame=" + ShowFrame,
                    "small=" + SmallFish,
                    "dart=" + DartFish,
                    "medium=" + MediumFish,
                    "big=" + BigFish,
                    "angel=" + AngelFish,
                    "eel=" + EelFish
                });
            }
            catch { }
        }

        public bool AnySpecies()
        {
            return SmallFish || DartFish || MediumFish || BigFish || AngelFish || EelFish;
        }

        public static string NormalizeMode(string s)
        {
            if (s == "desktop") return "desktop";
            if (s == "overlay") return "overlay";
            return "widget";
        }

        public static int Clamp(int n, int min, int max)
        {
            return Math.Max(min, Math.Min(max, n));
        }
    }

    class Species
    {
        public string Name;
        public string[] R;
        public string[] L;
        public int W;
        public int H;
        public float SpeedScale;

        public Species(string name, float speedScale, string[][] frames)
        {
            Name = name;
            SpeedScale = speedScale;
            H = frames[0].Length;
            W = 0;

            foreach (string[] fr in frames)
                foreach (string line in fr)
                    if (line.Length > W) W = line.Length;

            R = new string[frames.Length];
            L = new string[frames.Length];

            for (int i = 0; i < frames.Length; i++)
            {
                string[] pad = new string[H];
                string[] mirror = new string[H];

                for (int r = 0; r < H; r++)
                {
                    pad[r] = frames[i][r].PadRight(W);
                    char[] ca = pad[r].ToCharArray();
                    Array.Reverse(ca);

                    for (int c = 0; c < ca.Length; c++)
                        ca[c] = MirrorChar(ca[c]);

                    mirror[r] = new string(ca);
                }

                R[i] = string.Join("\n", pad);
                L[i] = string.Join("\n", mirror);
            }
        }

        static char MirrorChar(char c)
        {
            switch (c)
            {
                case '<': return '>';
                case '>': return '<';
                case '(': return ')';
                case ')': return '(';
                case '[': return ']';
                case ']': return '[';
                case '/': return '\\';
                case '\\': return '/';
                case '{': return '}';
                case '}': return '{';
                default: return c;
            }
        }
    }

    static class SpriteLib
    {
        public static Species[] AllFish;
        public static string SnailR;
        public static string SnailL;
        public static string[] Jelly;
        public static string CastleText;
        public static int CastleW;
        public static int CastleH;

        static string Join(string[] lines)
        {
            return string.Join("\n", lines);
        }

        static SpriteLib()
        {
            AllFish = new Species[]
            {
                new Species("Small", 1.25f, new string[][]
                {
                    new string[] { "><(((°>" },
                    new string[] { "><(((o>" }
                }),

                new Species("Dart", 1.65f, new string[][]
                {
                    new string[] { "><======°>" },
                    new string[] { "><======o>" }
                }),

                new Species("Medium", 1.0f, new string[][]
                {
                    new string[] { "   /\\   ", "><_))°>", "   \\/   " },
                    new string[] { "   /\\   ", "<>_))°>", "   \\/   " }
                }),

                new Species("Big", 0.72f, new string[][]
                {
                    new string[] { "     ____ ", "   _/    \\", "><      °>", "   \\____/" },
                    new string[] { "     ____ ", "   _/    \\", "=>      o>", "   \\____/" }
                }),

                new Species("Angel", 0.82f, new string[][]
                {
                    new string[] { "    /\\", " ><((°>\\", "    \\/" },
                    new string[] { "    /\\", " ><((o>/", "    \\/" }
                }),

                new Species("Eel", 1.15f, new string[][]
                {
                    new string[] { "~~~><((((°>" },
                    new string[] { "-~~><((((o>" }
                })
            };

            SnailR = Join(new string[] { "_@/", "===" });
            SnailL = Join(new string[] { "\\@_", "===" });

            Jelly = new string[]
            {
                Join(new string[] { "  ___ ", " (~~~)", "  | | " }),
                Join(new string[] { "  ___ ", " (~~~)", "  ) ( " })
            };

            string[] castle = new string[]
            {
                "      _   _   _",
                "     |_| |_| |_|",
                "      |       |",
                "    __|       |__",
                "   |             |",
                "   |__ []   [] __|"
            };

            CastleW = 0;
            foreach (string l in castle)
                if (l.Length > CastleW) CastleW = l.Length;

            CastleH = castle.Length;

            for (int i = 0; i < castle.Length; i++)
                castle[i] = castle[i].PadRight(CastleW);

            CastleText = Join(castle);
        }
    }

    class Fish
    {
        public Species Sp;
        public int Dir;
        public float X;
        public float BaseY;
        public float Speed;
        public float WobbleAmp;
        public float WobbleSpeed;
        public float WobblePhase;
        public float Depth;
        public double FrameT;
        public double FrameLen;
        public int Frame;
        public Color Col;

        public float Y
        {
            get { return BaseY + (float)Math.Sin(WobblePhase) * WobbleAmp; }
        }
    }

    class Bubble
    {
        public float BaseX;
        public float X;
        public float Y;
        public float Vy;
        public float Phase;
        public string S;
    }

    class Seaweed
    {
        public int X;
        public int H;
        public int Seed;
        public Color Col;
    }

    class Snail
    {
        public float X;
        public int Dir;
    }

    class Jellyfish
    {
        public float BaseX;
        public float X;
        public float Y;
        public float Vy;
        public float Phase;
        public double FrameT;
        public int Frame;
    }

    class TankForm : Form
    {
        Settings cfg;
        NotifyIcon tray;
        Icon trayIcon;
        Timer timer;
        Stopwatch clock;
        Random rng = new Random();
        StringFormat fmt;
        Font font;

        float cellW;
        float cellH;
        int cols;
        int rows;

        Bitmap glassBase;
        Dictionary<Color, SolidBrush> brushes = new Dictionary<Color, SolidBrush>();

        List<Fish> fishes = new List<Fish>();
        List<Bubble> bubbles = new List<Bubble>();
        List<Seaweed> weeds = new List<Seaweed>();
        Snail snail;
        Jellyfish jelly;

        double time;
        double bubbleBudget;
        double jellyCooldown;
        double healthT;

        IntPtr workerw;
        bool attached;
        bool userPaused;
        bool autoPaused;
        bool dragging;
        bool resizing;
        Point dragStart;
        Size resizeStart;
        Point mouseStart;

        ToolStripMenuItem pauseItem;
        ToolStripMenuItem mWidget;
        ToolStripMenuItem mDesktop;
        ToolStripMenuItem mOverlay;
        ToolStripMenuItem autostartItem;
        ToolStripMenuItem fishGroup;
        ToolStripMenuItem fpsGroup;
        ToolStripMenuItem fontGroup;
        ToolStripMenuItem glassGroup;

        ControlPanel panel;

        static readonly Color[] Palette = new Color[]
        {
            Color.FromArgb(255, 255, 220, 95),
            Color.FromArgb(255, 95, 220, 255),
            Color.FromArgb(255, 255, 135, 180),
            Color.FromArgb(255, 180, 145, 255),
            Color.FromArgb(255, 135, 230, 145),
            Color.FromArgb(255, 255, 155, 95),
            Color.FromArgb(255, 235, 235, 225),
            Color.FromArgb(255, 120, 255, 210)
        };

        static readonly Color BubbleCol = Color.FromArgb(230, 165, 225, 245);
        static readonly Color SnailCol = Color.FromArgb(255, 255, 180, 95);
        static readonly Color JellyCol = Color.FromArgb(235, 210, 175, 255);
        static readonly Color SandCol = Color.FromArgb(210, 170, 150, 105);
        static readonly Color SandCol2 = Color.FromArgb(210, 120, 105, 75);
        static readonly Color CastleCol = Color.FromArgb(210, 135, 140, 150);

        public TankForm()
        {
            cfg = new Settings();
            cfg.Load();

            Text = "AquaDesk";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(cfg.X, cfg.Y, cfg.W, cfg.H);
            BackColor = Color.Black;
            TopMost = false;

            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);

            fmt = new StringFormat(StringFormat.GenericTypographic);
            clock = new Stopwatch();

            timer = new Timer();
            timer.Interval = 1000 / cfg.Fps;
            timer.Tick += OnTick;

            BuildTray();

            SystemEvents.SessionSwitch += OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;

            MouseDown += OnMouseDownTank;
            MouseMove += OnMouseMoveTank;
            MouseUp += OnMouseUpTank;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021)
            {
                m.Result = (IntPtr)3;
                return;
            }

            base.WndProc(ref m);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            InitGraphics();
            ApplyMode(false);
            RefreshChecks();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            clock.Start();
            timer.Start();
            RenderLayered();

            tray.ShowBalloonTip(
                2500,
                "AquaDesk 2.2",
                "Bể cá LiquidGlass alpha thật đã sẵn sàng. Double-click icon khay để mở bảng quản lý.",
                ToolTipIcon.Info);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (IsHandleCreated && font != null)
            {
                InitGraphics();
                RenderLayered();
            }
        }

        protected override void OnLocationChanged(EventArgs e)
        {
            base.OnLocationChanged(e);
            SaveBounds();
            if (IsHandleCreated && font != null) RenderLayered();
        }

        void SaveBounds()
        {
            if (!attached)
            {
                cfg.X = Left;
                cfg.Y = Top;
            }

            cfg.W = Width;
            cfg.H = Height;
        }

        void InitGraphics()
        {
            if (font != null) font.Dispose();

            try
            {
                font = new Font("Consolas", cfg.FontPx, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            catch
            {
                font = new Font("Courier New", cfg.FontPx, FontStyle.Regular, GraphicsUnit.Pixel);
            }

            using (Graphics g = CreateGraphics())
            {
                cellW = g.MeasureString("0000000000", font, new PointF(0, 0), fmt).Width / 10f;
                cellH = font.GetHeight(g);
            }

            cols = Math.Max(20, (int)(ClientSize.Width / cellW));
            rows = Math.Max(10, (int)(ClientSize.Height / cellH));

            RebuildGlassBase();
            InitInhabitants();
        }

        List<Species> EnabledSpecies()
        {
            List<Species> list = new List<Species>();

            foreach (Species sp in SpriteLib.AllFish)
            {
                if (sp.Name == "Small" && cfg.SmallFish) list.Add(sp);
                else if (sp.Name == "Dart" && cfg.DartFish) list.Add(sp);
                else if (sp.Name == "Medium" && cfg.MediumFish) list.Add(sp);
                else if (sp.Name == "Big" && cfg.BigFish) list.Add(sp);
                else if (sp.Name == "Angel" && cfg.AngelFish) list.Add(sp);
                else if (sp.Name == "Eel" && cfg.EelFish) list.Add(sp);
            }

            if (list.Count == 0)
            {
                cfg.SmallFish = true;
                list.Add(SpriteLib.AllFish[0]);
            }

            return list;
        }

        void InitInhabitants()
        {
            fishes = new List<Fish>();

            for (int i = 0; i < cfg.FishCount; i++)
            {
                Fish f = new Fish();
                RandomizeFish(f, rng.Next(2) == 0);
                f.X = (float)(rng.NextDouble() * cols);
                fishes.Add(f);
            }

            weeds = new List<Seaweed>();
            int n = Math.Max(3, cols / 15);

            for (int i = 0; i < n; i++)
            {
                Seaweed w = new Seaweed();
                w.X = (int)((i + 0.25 + rng.NextDouble() * 0.55) * cols / n);
                w.H = 3 + rng.Next(7);
                w.Seed = rng.Next(100);
                w.Col = (i % 2 == 0) ? Color.FromArgb(230, 70, 185, 100) : Color.FromArgb(230, 45, 145, 80);
                weeds.Add(w);
            }

            snail = new Snail();
            snail.X = (float)(rng.NextDouble() * Math.Max(1, cols - 8));
            snail.Dir = 1;

            bubbles = new List<Bubble>();
            jelly = null;
            jellyCooldown = 15 + rng.NextDouble() * 30;
        }

        void RandomizeFish(Fish f, bool fromLeft)
        {
            List<Species> enabled = EnabledSpecies();
            f.Sp = enabled[rng.Next(enabled.Count)];
            f.Dir = fromLeft ? 1 : -1;
            f.X = fromLeft ? -f.Sp.W - 2 : cols + 2;
            f.BaseY = 3 + (float)(rng.NextDouble() * Math.Max(1, rows - 9 - f.Sp.H));
            f.Depth = 0.75f + (float)rng.NextDouble() * 0.45f;
            f.Speed = (3.5f + (float)rng.NextDouble() * 6.5f) * f.Sp.SpeedScale * f.Depth;
            f.WobbleAmp = 0.25f + (float)rng.NextDouble() * 1.1f;
            f.WobbleSpeed = 0.45f + (float)rng.NextDouble() * 1.2f;
            f.WobblePhase = (float)(rng.NextDouble() * 6.28);
            f.FrameLen = 0.18 + rng.NextDouble() * 0.32;
            f.FrameT = 0;
            f.Frame = rng.Next(2);

            Color baseCol = Palette[rng.Next(Palette.Length)];
            int shade = (int)(210 + f.Depth * 35);
            f.Col = Color.FromArgb(
                255,
                Math.Min(255, baseCol.R * shade / 255),
                Math.Min(255, baseCol.G * shade / 255),
                Math.Min(255, baseCol.B * shade / 255));
        }

        Rectangle InnerRect()
        {
            return new Rectangle(8, 8, Math.Max(10, Width - 17), Math.Max(10, Height - 17));
        }

        void RebuildGlassBase()
        {
            if (glassBase != null)
            {
                glassBase.Dispose();
                glassBase = null;
            }

            if (ClientSize.Width < 4 || ClientSize.Height < 4) return;

            glassBase = new Bitmap(ClientSize.Width, ClientSize.Height, PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(glassBase))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

                Rectangle rect = InnerRect();

                Color top = Color.FromArgb(
                    cfg.GlassAlpha,
                    Math.Min(255, cfg.WaterR + 35),
                    Math.Min(255, cfg.WaterG + 35),
                    Math.Min(255, cfg.WaterB + 35));

                Color bottom = Color.FromArgb(
                    Math.Min(190, cfg.GlassAlpha + 28),
                    Math.Max(0, cfg.WaterR - 12),
                    Math.Max(0, cfg.WaterG - 12),
                    Math.Max(0, cfg.WaterB - 12));

                using (GraphicsPath path = RoundRect(rect, 24))
                using (LinearGradientBrush br = new LinearGradientBrush(rect, top, bottom, 90f))
                {
                    g.FillPath(br, path);

                    // Soft highlight clipped inside rounded glass, not a rectangle.
                    using (GraphicsPath shinePath = RoundRect(new Rectangle(rect.Left + 14, rect.Top + 10, rect.Width - 28, Math.Max(12, rect.Height / 3)), 18))
                    using (LinearGradientBrush shine = new LinearGradientBrush(
                        new Rectangle(rect.Left + 14, rect.Top + 10, rect.Width - 28, Math.Max(12, rect.Height / 3)),
                        Color.FromArgb(34, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255),
                        90f))
                    {
                        g.FillPath(shine, shinePath);
                    }

                    if (cfg.ShowFrame)
                    {
                        using (Pen glow = new Pen(Color.FromArgb(70, 210, 245, 255), 2.0f))
                        using (Pen edge = new Pen(Color.FromArgb(130, 255, 255, 255), 1.0f))
                        {
                            g.DrawPath(glow, path);
                            g.DrawPath(edge, path);
                        }
                    }
                }

                if (cfg.Castle)
                {
                    int cx = Math.Max(2, cols * 2 / 3 - SpriteLib.CastleW / 2);
                    g.DrawString(SpriteLib.CastleText, font, GetBrush(CastleCol), cx * cellW, (rows - 3 - SpriteLib.CastleH) * cellH, fmt);
                }

                StringBuilder s1 = new StringBuilder();
                StringBuilder s2 = new StringBuilder();
                string chars1 = " .,";
                string chars2 = ".,_:";

                for (int x = 0; x < cols; x++)
                {
                    s1.Append(chars1[rng.Next(chars1.Length)]);
                    s2.Append(chars2[rng.Next(chars2.Length)]);
                }

                g.DrawString(s1.ToString(), font, GetBrush(SandCol), 0, (rows - 2) * cellH, fmt);
                g.DrawString(s2.ToString(), font, GetBrush(SandCol2), 0, (rows - 1) * cellH, fmt);
            }
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        SolidBrush GetBrush(Color c)
        {
            SolidBrush b;
            if (!brushes.TryGetValue(c, out b))
            {
                b = new SolidBrush(c);
                brushes[c] = b;
            }
            return b;
        }

        void ApplyMode(bool showWarning)
        {
            SaveBounds();

            if (cfg.Mode == "desktop")
            {
                IntPtr ww = Native.FindDesktopWorkerW();

                if (ww != IntPtr.Zero)
                {
                    workerw = ww;
                    attached = true;
                    TopMost = false;

                    int st = Native.GetWindowLong(Handle, Native.GWL_STYLE);
                    Native.SetWindowLong(Handle, Native.GWL_STYLE, (st | Native.WS_CHILD) & ~Native.WS_POPUP);
                    Native.SetParent(Handle, ww);

                    Rectangle vs = SystemInformation.VirtualScreen;
                    Bounds = new Rectangle(cfg.X - vs.Left, cfg.Y - vs.Top, cfg.W, cfg.H);

                    Native.RemoveExStyle(Handle, Native.WS_EX_TRANSPARENT);
                    Native.AddExStyle(Handle, Native.WS_EX_LAYERED);

                    RebuildGlassBase();
                    RenderLayered();
                    return;
                }

                cfg.Mode = "widget";

                if (showWarning)
                {
                    MessageBox.Show(
                        "Máy này không bắt được lớp WorkerW của desktop.\nAquaDesk đã chuyển về Widget alpha trong suốt để KHÔNG đè lên cửa sổ khác.",
                        "AquaDesk",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
            }

            attached = false;

            if (Native.GetParent(Handle) != IntPtr.Zero)
            {
                Native.SetParent(Handle, IntPtr.Zero);
                int st = Native.GetWindowLong(Handle, Native.GWL_STYLE);
                Native.SetWindowLong(Handle, Native.GWL_STYLE, (st & ~Native.WS_CHILD) | Native.WS_POPUP);
            }

            Bounds = new Rectangle(cfg.X, cfg.Y, cfg.W, cfg.H);

            Native.AddExStyle(Handle, Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);

            if (cfg.Mode == "overlay")
            {
                TopMost = true;
                Native.AddExStyle(Handle, Native.WS_EX_TRANSPARENT);
            }
            else
            {
                TopMost = false;
                Native.RemoveExStyle(Handle, Native.WS_EX_TRANSPARENT);
            }

            RebuildGlassBase();
            RenderLayered();
        }

        void OnTick(object sender, EventArgs e)
        {
            double dt = clock.Elapsed.TotalSeconds;
            clock.Restart();
            if (dt > 0.25) dt = 0.25;

            bool fs = IsFullscreenAppActive();

            if (fs && !autoPaused)
            {
                autoPaused = true;
                Hide();
                timer.Interval = 500;
                return;
            }

            if (!fs && autoPaused)
            {
                autoPaused = false;
                timer.Interval = 1000 / cfg.Fps;
                Show();
                clock.Restart();
                RenderLayered();
                return;
            }

            if (autoPaused) return;

            healthT += dt;
            if (healthT >= 5)
            {
                healthT = 0;
                if (cfg.Mode == "desktop" && (!Native.IsWindow(workerw) || Native.GetParent(Handle) != workerw))
                    ApplyMode(false);
            }

            UpdateScene(dt);
            RenderLayered();
        }

        bool IsFullscreenAppActive()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == Handle) return false;

            StringBuilder sb = new StringBuilder(256);
            Native.GetClassName(fg, sb, 256);
            string cls = sb.ToString();

            if (cls == "Progman" || cls == "WorkerW") return false;

            Native.RECT r;
            if (!Native.GetWindowRect(fg, out r)) return false;

            Rectangle scr = Screen.PrimaryScreen.Bounds;
            return r.Left <= scr.Left && r.Top <= scr.Top && r.Right >= scr.Right && r.Bottom >= scr.Bottom;
        }

        void UpdateScene(double dt)
        {
            time += dt;

            for (int i = 0; i < fishes.Count; i++)
            {
                Fish f = fishes[i];

                f.X += f.Speed * f.Dir * (float)dt;
                f.WobblePhase += f.WobbleSpeed * (float)dt;
                f.FrameT += dt;

                if (f.FrameT >= f.FrameLen)
                {
                    f.FrameT = 0;
                    f.Frame = 1 - f.Frame;
                }

                if (f.Dir > 0 && f.X > cols + 2) RandomizeFish(f, true);
                else if (f.Dir < 0 && f.X < -f.Sp.W - 2) RandomizeFish(f, false);

                if (cfg.Bubbles && bubbles.Count < 70 && rng.NextDouble() < dt * 0.22)
                {
                    float mx = (f.Dir > 0) ? f.X + f.Sp.W : f.X;
                    SpawnBubble(mx, f.Y + f.Sp.H / 2f);
                }
            }

            if (cfg.Bubbles)
            {
                bubbleBudget += dt * 1.2;

                while (bubbleBudget >= 1 && bubbles.Count < 70)
                {
                    bubbleBudget -= 1;
                    SpawnBubble(2 + (float)(rng.NextDouble() * Math.Max(1, cols - 4)), rows - 3);
                }
            }

            for (int i = bubbles.Count - 1; i >= 0; i--)
            {
                Bubble b = bubbles[i];
                b.Y -= b.Vy * (float)dt;
                b.Phase += (float)dt * 2.4f;
                b.X = b.BaseX + (float)Math.Sin(b.Phase) * 0.65f;

                if (b.Y < 1.0f) bubbles.RemoveAt(i);
            }

            if (cfg.Snail)
            {
                snail.X += snail.Dir * 0.55f * (float)dt;

                if (snail.X > cols - 5)
                {
                    snail.X = cols - 5;
                    snail.Dir = -1;
                }
                else if (snail.X < 1)
                {
                    snail.X = 1;
                    snail.Dir = 1;
                }
            }

            if (cfg.Jelly)
            {
                if (jelly == null)
                {
                    jellyCooldown -= dt;

                    if (jellyCooldown <= 0)
                    {
                        jelly = new Jellyfish();
                        jelly.BaseX = 4 + (float)(rng.NextDouble() * Math.Max(1, cols - 12));
                        jelly.Y = rows - 8;
                        jelly.Vy = 0.65f + (float)rng.NextDouble() * 0.55f;
                    }
                }
                else
                {
                    jelly.Y -= jelly.Vy * (float)dt;
                    jelly.Phase += (float)dt;
                    jelly.X = jelly.BaseX + (float)Math.Sin(jelly.Phase * 0.7) * 2f;
                    jelly.FrameT += dt;

                    if (jelly.FrameT >= 0.55)
                    {
                        jelly.FrameT = 0;
                        jelly.Frame = 1 - jelly.Frame;
                    }

                    if (jelly.Y < -4)
                    {
                        jelly = null;
                        jellyCooldown = 45 + rng.NextDouble() * 60;
                    }
                }
            }
            else
            {
                jelly = null;
            }
        }

        void SpawnBubble(float x, float y)
        {
            Bubble b = new Bubble();
            b.BaseX = x;
            b.X = x;
            b.Y = y;
            b.Vy = 2.8f + (float)rng.NextDouble() * 3.8f;
            b.Phase = (float)(rng.NextDouble() * 6.28);

            string chars = "..oO°";
            b.S = chars[rng.Next(chars.Length)].ToString();

            bubbles.Add(b);
        }

        void Draw(Graphics g, string text, float xCells, float yCells, Color c)
        {
            g.DrawString(text, font, GetBrush(c), xCells * cellW, yCells * cellH, fmt);
        }

        Bitmap RenderFrameBitmap()
        {
            Bitmap bmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), PixelFormat.Format32bppArgb);

            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

                Rectangle rect = InnerRect();

                using (GraphicsPath clipPath = RoundRect(rect, 24))
                using (Region reg = new Region(clipPath))
                {
                    g.SetClip(reg, CombineMode.Replace);

                    if (glassBase != null)
                        g.DrawImageUnscaled(glassBase, 0, 0);

                    if (fishes != null)
                    {
                        if (cfg.Plants)
                        {
                            int sway = (int)(time * 1.6);

                            foreach (Seaweed w in weeds)
                            {
                                StringBuilder sb = new StringBuilder(w.H * 2);

                                for (int r = w.H - 1; r >= 0; r--)
                                {
                                    sb.Append(((r + sway + w.Seed) % 2 == 0) ? '(' : ')');
                                    if (r > 0) sb.Append('\n');
                                }

                                Draw(g, sb.ToString(), w.X, rows - 2 - w.H, w.Col);
                            }
                        }

                        if (cfg.Snail)
                            Draw(g, snail.Dir > 0 ? SpriteLib.SnailR : SpriteLib.SnailL, snail.X, rows - 4, SnailCol);

                        foreach (Fish f in fishes)
                        {
                            string text = f.Dir > 0 ? f.Sp.R[f.Frame] : f.Sp.L[f.Frame];

                            Color shadow = Color.FromArgb(70, 0, 0, 0);
                            g.DrawString(text, font, GetBrush(shadow), f.X * cellW + 1.5f, f.Y * cellH + 1.5f, fmt);
                            Draw(g, text, f.X, f.Y, f.Col);
                        }

                        if (jelly != null)
                            Draw(g, SpriteLib.Jelly[jelly.Frame], jelly.X, jelly.Y, JellyCol);

                        if (cfg.Bubbles)
                        {
                            foreach (Bubble b in bubbles)
                                Draw(g, b.S, b.X, b.Y, BubbleCol);
                        }
                    }

                    g.ResetClip();

                    if (cfg.ShowFrame)
                    {
                        using (Pen edge = new Pen(Color.FromArgb(135, 255, 255, 255), 1.0f))
                            g.DrawPath(edge, clipPath);
                    }
                }
            }

            return bmp;
        }

        void RenderLayered()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;

            using (Bitmap bmp = RenderFrameBitmap())
            {
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memDc = Native.CreateCompatibleDC(screenDc);
                IntPtr hBitmap = IntPtr.Zero;
                IntPtr oldBitmap = IntPtr.Zero;

                try
                {
                    hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                    oldBitmap = Native.SelectObject(memDc, hBitmap);

                    Native.SIZE size = new Native.SIZE(bmp.Width, bmp.Height);
                    Native.POINT src = new Native.POINT(0, 0);
                    Native.POINT dst = new Native.POINT(Left, Top);

                    Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION();
                    blend.BlendOp = Native.AC_SRC_OVER;
                    blend.BlendFlags = 0;
                    blend.SourceConstantAlpha = 255;
                    blend.AlphaFormat = Native.AC_SRC_ALPHA;

                    Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
                }
                finally
                {
                    Native.ReleaseDC(IntPtr.Zero, screenDc);

                    if (hBitmap != IntPtr.Zero)
                    {
                        Native.SelectObject(memDc, oldBitmap);
                        Native.DeleteObject(hBitmap);
                    }

                    Native.DeleteDC(memDc);
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Layered window is rendered manually by UpdateLayeredWindow.
        }

        void OnMouseDownTank(object sender, MouseEventArgs e)
        {
            if (cfg.Mode == "overlay") return;
            if (e.Button != MouseButtons.Left) return;

            if (e.X >= Width - 34 && e.Y >= Height - 34)
            {
                resizing = true;
                mouseStart = Cursor.Position;
                resizeStart = Size;
            }
            else
            {
                dragging = true;
                mouseStart = Cursor.Position;
                dragStart = Location;
            }
        }

        void OnMouseMoveTank(object sender, MouseEventArgs e)
        {
            if (resizing)
            {
                int dx = Cursor.Position.X - mouseStart.X;
                int dy = Cursor.Position.Y - mouseStart.Y;
                Size = new Size(Math.Max(360, resizeStart.Width + dx), Math.Max(220, resizeStart.Height + dy));
                SaveBounds();
                RenderLayered();
            }
            else if (dragging)
            {
                int dx = Cursor.Position.X - mouseStart.X;
                int dy = Cursor.Position.Y - mouseStart.Y;
                Location = new Point(dragStart.X + dx, dragStart.Y + dy);
                SaveBounds();
                RenderLayered();
            }
            else
            {
                if (cfg.Mode != "overlay" && e.X >= Width - 34 && e.Y >= Height - 34)
                    Cursor = Cursors.SizeNWSE;
                else
                    Cursor = Cursors.SizeAll;
            }
        }

        void OnMouseUpTank(object sender, MouseEventArgs e)
        {
            dragging = false;
            resizing = false;
            cfg.Save();
        }

        void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
            {
                timer.Stop();
            }
            else if (e.Reason == SessionSwitchReason.SessionUnlock && !userPaused)
            {
                clock.Restart();
                timer.Start();
            }
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            ApplyMode(false);
        }

        void BuildTray()
        {
            trayIcon = MakeFishIcon();

            tray = new NotifyIcon();
            tray.Icon = trayIcon;
            tray.Text = "AquaDesk 2.2 - LiquidGlass Aquarium";
            tray.Visible = true;

            ContextMenuStrip menu = new ContextMenuStrip();

            ToolStripMenuItem openPanel = new ToolStripMenuItem("Mở bảng quản lý bể cá");
            openPanel.Click += delegate { OpenPanel(); };
            menu.Items.Add(openPanel);

            pauseItem = new ToolStripMenuItem("Tạm dừng / ẩn bể cá");
            pauseItem.Click += delegate
            {
                userPaused = !userPaused;

                if (userPaused)
                {
                    timer.Stop();
                    Hide();
                }
                else
                {
                    Show();
                    clock.Restart();
                    timer.Start();
                    RenderLayered();
                }

                RefreshChecks();
            };
            menu.Items.Add(pauseItem);
            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem modeGroup = new ToolStripMenuItem("Chế độ hiển thị");

            mWidget = new ToolStripMenuItem("Widget - kéo thả, không đè app khác");
            mDesktop = new ToolStripMenuItem("Desktop - thử nằm sau icon");
            mOverlay = new ToolStripMenuItem("Overlay - luôn trên cùng, xuyên chuột");

            mWidget.Click += delegate { SetMode("widget"); };
            mDesktop.Click += delegate { SetMode("desktop"); };
            mOverlay.Click += delegate { SetMode("overlay"); };

            modeGroup.DropDownItems.Add(mWidget);
            modeGroup.DropDownItems.Add(mDesktop);
            modeGroup.DropDownItems.Add(mOverlay);
            menu.Items.Add(modeGroup);

            fishGroup = MakeGroup("Số lượng cá", new int[] { 4, 8, 12, 20, 30 }, delegate(int v)
            {
                cfg.FishCount = v;
                AdjustFishCount();
            });

            fpsGroup = MakeGroup("FPS", new int[] { 8, 12, 20, 30 }, delegate(int v)
            {
                cfg.Fps = v;
                if (!autoPaused) timer.Interval = 1000 / v;
            });

            fontGroup = MakeGroup("Cỡ chữ", new int[] { 12, 15, 18, 22 }, delegate(int v)
            {
                cfg.FontPx = v;
                InitGraphics();
                RenderLayered();
            });

            glassGroup = MakeGroup("Độ đục kính", new int[] { 25, 50, 75, 110, 150 }, delegate(int v)
            {
                cfg.GlassAlpha = v;
                RebuildGlassBase();
                RenderLayered();
            });

            menu.Items.Add(fishGroup);
            menu.Items.Add(fpsGroup);
            menu.Items.Add(fontGroup);
            menu.Items.Add(glassGroup);
            menu.Items.Add(new ToolStripSeparator());

            autostartItem = new ToolStripMenuItem("Khởi động cùng Windows");
            autostartItem.Click += delegate
            {
                SetAutoStart(!IsAutoStart());
                RefreshChecks();
            };
            menu.Items.Add(autostartItem);

            ToolStripMenuItem resetItem = new ToolStripMenuItem("Reset vị trí bể");
            resetItem.Click += delegate
            {
                cfg.X = 120;
                cfg.Y = 120;
                cfg.W = 900;
                cfg.H = 520;
                cfg.Save();
                ApplyMode(false);
            };
            menu.Items.Add(resetItem);

            menu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Thoát");
            exitItem.Click += delegate { Close(); };
            menu.Items.Add(exitItem);

            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenPanel(); };
        }

        ToolStripMenuItem MakeGroup(string title, int[] values, Action<int> apply)
        {
            ToolStripMenuItem parent = new ToolStripMenuItem(title);

            foreach (int v in values)
            {
                int val = v;
                ToolStripMenuItem it = new ToolStripMenuItem(val.ToString());
                it.Tag = val;
                it.Click += delegate
                {
                    apply(val);
                    cfg.Save();
                    RefreshChecks();
                    if (panel != null && !panel.IsDisposed) panel.RefreshValues();
                };
                parent.DropDownItems.Add(it);
            }

            return parent;
        }

        void AdjustFishCount()
        {
            if (fishes == null) return;

            while (fishes.Count > cfg.FishCount)
                fishes.RemoveAt(fishes.Count - 1);

            while (fishes.Count < cfg.FishCount)
            {
                Fish f = new Fish();
                RandomizeFish(f, rng.Next(2) == 0);
                fishes.Add(f);
            }
        }

        void SetMode(string mode)
        {
            cfg.Mode = Settings.NormalizeMode(mode);
            cfg.Save();
            ApplyMode(true);
            RefreshChecks();

            if (panel != null && !panel.IsDisposed)
                panel.RefreshValues();
        }

        void RefreshChecks()
        {
            foreach (ToolStripMenuItem it in fishGroup.DropDownItems)
                it.Checked = ((int)it.Tag == cfg.FishCount);

            foreach (ToolStripMenuItem it in fpsGroup.DropDownItems)
                it.Checked = ((int)it.Tag == cfg.Fps);

            foreach (ToolStripMenuItem it in fontGroup.DropDownItems)
                it.Checked = ((int)it.Tag == cfg.FontPx);

            foreach (ToolStripMenuItem it in glassGroup.DropDownItems)
                it.Checked = ((int)it.Tag == cfg.GlassAlpha);

            mWidget.Checked = cfg.Mode == "widget";
            mDesktop.Checked = cfg.Mode == "desktop";
            mOverlay.Checked = cfg.Mode == "overlay";
            autostartItem.Checked = IsAutoStart();
            pauseItem.Text = userPaused ? "Tiếp tục chạy" : "Tạm dừng / ẩn bể cá";
        }

        void OpenPanel()
        {
            if (panel == null || panel.IsDisposed)
            {
                panel = new ControlPanel(this, cfg);
                panel.FormClosed += delegate { cfg.Save(); RefreshChecks(); };
                panel.Show();
            }
            else
            {
                panel.BringToFront();
                panel.Focus();
            }
        }

        public void ApplyFromPanel()
        {
            if (!cfg.AnySpecies()) cfg.SmallFish = true;

            cfg.Save();
            AdjustFishCount();
            RebuildGlassBase();
            RenderLayered();

            if (!autoPaused)
                timer.Interval = 1000 / cfg.Fps;

            RefreshChecks();
        }

        public void ReinitFromPanel()
        {
            cfg.Save();
            InitGraphics();
            RenderLayered();
            RefreshChecks();
        }

        public void ChangeModeFromPanel(string mode)
        {
            SetMode(mode);
        }

        static bool IsAutoStart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                return k != null && k.GetValue("AquaDesk") != null;
        }

        static void SetAutoStart(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
            {
                if (k == null) return;

                if (on)
                    k.SetValue("AquaDesk", "\"" + Application.ExecutablePath + "\"");
                else
                    k.DeleteValue("AquaDesk", false);
            }
        }

        static Icon MakeFishIcon()
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;

                    using (SolidBrush b = new SolidBrush(Color.FromArgb(255, 170, 60)))
                    {
                        g.FillEllipse(b, 4, 4, 11, 8);
                        g.FillPolygon(b, new Point[] { new Point(6, 8), new Point(0, 4), new Point(0, 12) });
                    }

                    g.FillEllipse(Brushes.White, 11, 6, 3, 3);
                    g.FillEllipse(Brushes.Black, 12, 7, 1, 1);
                }

                IntPtr h = bmp.GetHicon();
                Icon ic = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return ic;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SaveBounds();
            cfg.Save();

            timer.Stop();
            timer.Dispose();

            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;

            if (panel != null && !panel.IsDisposed)
                panel.Close();

            tray.Visible = false;
            tray.Dispose();

            if (trayIcon != null) trayIcon.Dispose();
            if (glassBase != null) glassBase.Dispose();
            if (font != null) font.Dispose();

            foreach (SolidBrush b in brushes.Values)
                b.Dispose();

            base.OnFormClosed(e);
        }
    }

    class ControlPanel : Form
    {
        TankForm owner;
        Settings cfg;
        bool loading;

        ComboBox modeBox;
        ComboBox presetBox;

        NumericUpDown fishNum;
        NumericUpDown fpsNum;
        NumericUpDown fontNum;

        TrackBar glassBar;
        TrackBar rBar;
        TrackBar gBar;
        TrackBar bBar;

        Label glassValue;
        Label colorValue;
        Panel preview;

        CheckBox bubblesBox;
        CheckBox plantsBox;
        CheckBox castleBox;
        CheckBox snailBox;
        CheckBox jellyBox;
        CheckBox frameBox;

        CheckBox smallBox;
        CheckBox dartBox;
        CheckBox mediumBox;
        CheckBox bigBox;
        CheckBox angelBox;
        CheckBox eelBox;

        List<GlassPreset> presets = new List<GlassPreset>();

        static readonly Color BackDark = Color.FromArgb(18, 22, 30);
        static readonly Color CardDark = Color.FromArgb(26, 31, 42);
        static readonly Color TextMain = Color.FromArgb(235, 242, 250);
        static readonly Color TextMuted = Color.FromArgb(155, 170, 190);
        static readonly Color Accent = Color.FromArgb(80, 160, 255);

        public ControlPanel(TankForm owner, Settings cfg)
        {
            this.owner = owner;
            this.cfg = cfg;

            BuildPresets();

            Text = "AquaDesk Control";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = true;
            MinimumSize = new Size(560, 620);
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(620, 680);
            BackColor = BackDark;
            ForeColor = TextMain;
            Font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point);
            TopMost = true;

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 3;
            root.Padding = new Padding(16);
            root.BackColor = BackDark;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 72f));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58f));
            Controls.Add(root);

            root.Controls.Add(BuildHeader(), 0, 0);

            TabControl tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            tabs.BackColor = BackDark;
            tabs.ForeColor = TextMain;
            tabs.Padding = new Point(14, 6);

            TabPage general = MakeTab("Tổng quan");
            TabPage glass = MakeTab("Liquid Glass");
            TabPage life = MakeTab("Sự sống");
            TabPage fish = MakeTab("Loài cá");

            general.Controls.Add(BuildGeneralPage());
            glass.Controls.Add(BuildGlassPage());
            life.Controls.Add(BuildLifePage());
            fish.Controls.Add(BuildFishPage());

            tabs.TabPages.Add(general);
            tabs.TabPages.Add(glass);
            tabs.TabPages.Add(life);
            tabs.TabPages.Add(fish);

            root.Controls.Add(tabs, 0, 1);
            root.Controls.Add(BuildFooter(), 0, 2);

            RefreshValues();
        }

        void BuildPresets()
        {
            presets.Add(new GlassPreset("aurora", "Aurora Glass", Color.FromArgb(42, 105, 160), 52));
            presets.Add(new GlassPreset("lagoon", "Lagoon Glass", Color.FromArgb(20, 150, 145), 48));
            presets.Add(new GlassPreset("sunset", "Sunset Glass", Color.FromArgb(180, 90, 120), 50));
            presets.Add(new GlassPreset("neon", "Neon Glass", Color.FromArgb(80, 60, 180), 44));
            presets.Add(new GlassPreset("mono", "Mono Glass", Color.FromArgb(120, 135, 150), 38));
        }

        Control BuildHeader()
        {
            TableLayoutPanel p = new TableLayoutPanel();
            p.Dock = DockStyle.Fill;
            p.ColumnCount = 2;
            p.RowCount = 2;
            p.BackColor = BackDark;
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));
            p.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
            p.RowStyles.Add(new RowStyle(SizeType.Absolute, 28f));

            Label title = new Label();
            title.Text = "AquaDesk Control";
            title.Font = new Font("Segoe UI Semibold", 15f, FontStyle.Regular, GraphicsUnit.Point);
            title.ForeColor = TextMain;
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;

            Label sub = new Label();
            sub.Text = "True alpha LiquidGlass · kéo thả · không ép overlay";
            sub.ForeColor = TextMuted;
            sub.Dock = DockStyle.Fill;
            sub.TextAlign = ContentAlignment.MiddleLeft;

            Button reset = MakeButton("Reset bể", false);
            reset.Dock = DockStyle.Fill;
            reset.Click += delegate
            {
                cfg.X = 120;
                cfg.Y = 120;
                cfg.W = 900;
                cfg.H = 520;
                cfg.Save();
                owner.ChangeModeFromPanel(cfg.Mode);
            };

            p.Controls.Add(title, 0, 0);
            p.Controls.Add(sub, 0, 1);
            p.Controls.Add(reset, 1, 0);
            p.SetRowSpan(reset, 2);

            return p;
        }

        TabPage MakeTab(string text)
        {
            TabPage t = new TabPage(text);
            t.BackColor = BackDark;
            t.ForeColor = TextMain;
            t.Padding = new Padding(10);
            return t;
        }

        Control BuildGeneralPage()
        {
            TableLayoutPanel card = Card();

            modeBox = new ComboBox();
            modeBox.DropDownStyle = ComboBoxStyle.DropDownList;
            modeBox.Dock = DockStyle.Fill;
            modeBox.FlatStyle = FlatStyle.Flat;
            modeBox.BackColor = CardDark;
            modeBox.ForeColor = TextMain;
            modeBox.Items.Add("Widget - kéo thả, không đè app khác");
            modeBox.Items.Add("Desktop - nằm sau icon nếu Windows hỗ trợ");
            modeBox.Items.Add("Overlay - luôn trên cùng, xuyên chuột");
            modeBox.SelectedIndexChanged += delegate
            {
                if (loading) return;

                if (modeBox.SelectedIndex == 1) owner.ChangeModeFromPanel("desktop");
                else if (modeBox.SelectedIndex == 2) owner.ChangeModeFromPanel("overlay");
                else owner.ChangeModeFromPanel("widget");
            };

            fishNum = Num(1, 60, cfg.FishCount);
            fishNum.ValueChanged += delegate { if (!loading) { cfg.FishCount = (int)fishNum.Value; owner.ApplyFromPanel(); } };

            fpsNum = Num(4, 60, cfg.Fps);
            fpsNum.ValueChanged += delegate { if (!loading) { cfg.Fps = (int)fpsNum.Value; owner.ApplyFromPanel(); } };

            fontNum = Num(10, 28, cfg.FontPx);
            fontNum.ValueChanged += delegate { if (!loading) { cfg.FontPx = (int)fontNum.Value; owner.ReinitFromPanel(); } };

            AddRow(card, "Chế độ", modeBox);
            AddRow(card, "Số cá", fishNum);
            AddRow(card, "FPS", fpsNum);
            AddRow(card, "Cỡ chữ", fontNum);

            Label note = Note("Khuyên dùng Widget nếu muốn kéo thả và không bị đè lên cửa sổ khác. Desktop phụ thuộc WorkerW của Windows.");
            card.Controls.Add(note);
            card.SetColumnSpan(note, 2);

            return card;
        }

        Control BuildGlassPage()
        {
            TableLayoutPanel card = Card();

            presetBox = new ComboBox();
            presetBox.DropDownStyle = ComboBoxStyle.DropDownList;
            presetBox.Dock = DockStyle.Fill;
            presetBox.FlatStyle = FlatStyle.Flat;
            presetBox.BackColor = CardDark;
            presetBox.ForeColor = TextMain;

            foreach (GlassPreset p in presets)
                presetBox.Items.Add(p.Name);

            presetBox.Items.Add("Custom RGB");

            presetBox.SelectedIndexChanged += delegate
            {
                if (loading) return;

                if (presetBox.SelectedIndex >= 0 && presetBox.SelectedIndex < presets.Count)
                {
                    GlassPreset p = presets[presetBox.SelectedIndex];
                    cfg.Preset = p.Key;
                    cfg.WaterR = p.Color.R;
                    cfg.WaterG = p.Color.G;
                    cfg.WaterB = p.Color.B;
                    cfg.GlassAlpha = p.Alpha;
                    RefreshValues();
                    owner.ApplyFromPanel();
                }
                else
                {
                    cfg.Preset = "custom";
                    owner.ApplyFromPanel();
                }
            };

            glassBar = Track(0, 170, cfg.GlassAlpha);
            glassValue = ValueLabel();

            glassBar.Scroll += delegate
            {
                if (loading) return;
                cfg.GlassAlpha = glassBar.Value;
                cfg.Preset = "custom";
                glassValue.Text = cfg.GlassAlpha.ToString();
                owner.ApplyFromPanel();
                RefreshPreview();
            };

            rBar = Track(0, 255, cfg.WaterR);
            gBar = Track(0, 255, cfg.WaterG);
            bBar = Track(0, 255, cfg.WaterB);

            rBar.Scroll += delegate { CustomColorChanged(); };
            gBar.Scroll += delegate { CustomColorChanged(); };
            bBar.Scroll += delegate { CustomColorChanged(); };

            colorValue = ValueLabel();

            preview = new Panel();
            preview.Dock = DockStyle.Fill;
            preview.Height = 70;
            preview.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(0, 0, preview.Width - 1, preview.Height - 1);
                using (GraphicsPath path = RoundRect(r, 18))
                using (LinearGradientBrush br = new LinearGradientBrush(r,
                    Color.FromArgb(Math.Max(35, cfg.GlassAlpha), cfg.WaterR, cfg.WaterG, cfg.WaterB),
                    Color.FromArgb(Math.Min(220, cfg.GlassAlpha + 50), Math.Max(0, cfg.WaterR - 20), Math.Max(0, cfg.WaterG - 20), Math.Max(0, cfg.WaterB - 20)),
                    90f))
                {
                    e.Graphics.FillPath(br, path);
                    using (Pen pen = new Pen(Color.FromArgb(150, 230, 245, 255), 1f))
                        e.Graphics.DrawPath(pen, path);
                }
            };

            AddRow(card, "Preset", presetBox);
            AddSliderRow(card, "Độ trong kính", glassBar, glassValue);
            AddSliderRow(card, "Red", rBar, ValueLabelStatic(""));
            AddSliderRow(card, "Green", gBar, ValueLabelStatic(""));
            AddSliderRow(card, "Blue", bBar, colorValue);

            card.Controls.Add(LabelOf("Preview"));
            card.Controls.Add(preview);

            return card;
        }

        Control BuildLifePage()
        {
            TableLayoutPanel card = Card();

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.WrapContents = true;
            flow.AutoSize = true;
            flow.BackColor = CardDark;

            bubblesBox = Check("Bong bóng", cfg.Bubbles);
            plantsBox = Check("Rong", cfg.Plants);
            castleBox = Check("Lâu đài", cfg.Castle);
            snailBox = Check("Ốc sên", cfg.Snail);
            jellyBox = Check("Sứa", cfg.Jelly);
            frameBox = Check("Khung kính", cfg.ShowFrame);

            flow.Controls.Add(bubblesBox);
            flow.Controls.Add(plantsBox);
            flow.Controls.Add(castleBox);
            flow.Controls.Add(snailBox);
            flow.Controls.Add(jellyBox);
            flow.Controls.Add(frameBox);

            card.Controls.Add(LabelOf("Thành phần"));
            card.Controls.Add(flow);

            Label note = Note("Tắt bớt rong/lâu đài/sứa nếu muốn bể tối giản và nhẹ hơn.");
            card.Controls.Add(note);
            card.SetColumnSpan(note, 2);

            return card;
        }

        Control BuildFishPage()
        {
            TableLayoutPanel card = Card();

            FlowLayoutPanel flow = new FlowLayoutPanel();
            flow.Dock = DockStyle.Fill;
            flow.FlowDirection = FlowDirection.LeftToRight;
            flow.WrapContents = true;
            flow.AutoSize = true;
            flow.BackColor = CardDark;

            smallBox = Check("Small", cfg.SmallFish);
            dartBox = Check("Dart", cfg.DartFish);
            mediumBox = Check("Medium", cfg.MediumFish);
            bigBox = Check("Big", cfg.BigFish);
            angelBox = Check("Angel", cfg.AngelFish);
            eelBox = Check("Eel", cfg.EelFish);

            flow.Controls.Add(smallBox);
            flow.Controls.Add(dartBox);
            flow.Controls.Add(mediumBox);
            flow.Controls.Add(bigBox);
            flow.Controls.Add(angelBox);
            flow.Controls.Add(eelBox);

            card.Controls.Add(LabelOf("Loài cá"));
            card.Controls.Add(flow);

            Label note = Note("Nếu tắt hết loài cá, app sẽ tự bật Small để bể không trống.");
            card.Controls.Add(note);
            card.SetColumnSpan(note, 2);

            return card;
        }

        Control BuildFooter()
        {
            FlowLayoutPanel p = new FlowLayoutPanel();
            p.Dock = DockStyle.Fill;
            p.FlowDirection = FlowDirection.RightToLeft;
            p.BackColor = BackDark;
            p.Padding = new Padding(0, 10, 0, 0);

            Button close = MakeButton("Đóng", false);
            close.Click += delegate { Close(); };

            Button apply = MakeButton("Áp dụng", true);
            apply.Click += delegate
            {
                ReadAll();
                owner.ReinitFromPanel();
            };

            p.Controls.Add(close);
            p.Controls.Add(apply);

            return p;
        }

        TableLayoutPanel Card()
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.AutoScroll = true;
            t.BackColor = CardDark;
            t.Padding = new Padding(16);
            t.ColumnCount = 2;
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140f));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            return t;
        }

        void AddRow(TableLayoutPanel t, string label, Control c)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
            t.Controls.Add(LabelOf(label), 0, row);
            c.Dock = DockStyle.Fill;
            t.Controls.Add(c, 1, row);
        }

        void AddSliderRow(TableLayoutPanel t, string label, TrackBar track, Label value)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.Absolute, 52f));

            TableLayoutPanel inner = new TableLayoutPanel();
            inner.Dock = DockStyle.Fill;
            inner.ColumnCount = 2;
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            inner.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58f));
            inner.BackColor = CardDark;

            track.Dock = DockStyle.Fill;
            value.Dock = DockStyle.Fill;
            value.TextAlign = ContentAlignment.MiddleRight;

            inner.Controls.Add(track, 0, 0);
            inner.Controls.Add(value, 1, 0);

            t.Controls.Add(LabelOf(label), 0, row);
            t.Controls.Add(inner, 1, row);
        }

        Label LabelOf(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = TextMain;
            l.Dock = DockStyle.Fill;
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        Label ValueLabel()
        {
            Label l = new Label();
            l.ForeColor = TextMuted;
            l.AutoSize = false;
            return l;
        }

        Label ValueLabelStatic(string text)
        {
            Label l = ValueLabel();
            l.Text = text;
            return l;
        }

        Label Note(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = TextMuted;
            l.Dock = DockStyle.Fill;
            l.AutoSize = true;
            l.Margin = new Padding(0, 14, 0, 0);
            return l;
        }

        NumericUpDown Num(int min, int max, int val)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min;
            n.Maximum = max;
            n.Value = Settings.Clamp(val, min, max);
            n.Dock = DockStyle.Fill;
            n.BackColor = CardDark;
            n.ForeColor = TextMain;
            n.BorderStyle = BorderStyle.FixedSingle;
            return n;
        }

        TrackBar Track(int min, int max, int val)
        {
            TrackBar t = new TrackBar();
            t.Minimum = min;
            t.Maximum = max;
            t.Value = Settings.Clamp(val, min, max);
            t.TickStyle = TickStyle.None;
            t.BackColor = CardDark;
            t.Dock = DockStyle.Fill;
            return t;
        }

        CheckBox Check(string text, bool val)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Checked = val;
            c.AutoSize = true;
            c.ForeColor = TextMain;
            c.BackColor = CardDark;
            c.Margin = new Padding(0, 6, 22, 6);
            c.CheckedChanged += delegate
            {
                if (loading) return;
                ReadAll();
                owner.ApplyFromPanel();
            };
            return c;
        }

        Button MakeButton(string text, bool primary)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = 110;
            b.Height = 34;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.ForeColor = Color.White;
            b.BackColor = primary ? Accent : Color.FromArgb(45, 52, 66);
            b.Margin = new Padding(8, 0, 0, 0);
            return b;
        }

        void CustomColorChanged()
        {
            if (loading) return;

            cfg.WaterR = rBar.Value;
            cfg.WaterG = gBar.Value;
            cfg.WaterB = bBar.Value;
            cfg.Preset = "custom";

            colorValue.Text = cfg.WaterR + "," + cfg.WaterG + "," + cfg.WaterB;
            owner.ApplyFromPanel();
            RefreshPreview();
        }

        void ReadAll()
        {
            cfg.FishCount = (int)fishNum.Value;
            cfg.Fps = (int)fpsNum.Value;
            cfg.FontPx = (int)fontNum.Value;

            cfg.GlassAlpha = glassBar.Value;
            cfg.WaterR = rBar.Value;
            cfg.WaterG = gBar.Value;
            cfg.WaterB = bBar.Value;

            cfg.Bubbles = bubblesBox.Checked;
            cfg.Plants = plantsBox.Checked;
            cfg.Castle = castleBox.Checked;
            cfg.Snail = snailBox.Checked;
            cfg.Jelly = jellyBox.Checked;
            cfg.ShowFrame = frameBox.Checked;

            cfg.SmallFish = smallBox.Checked;
            cfg.DartFish = dartBox.Checked;
            cfg.MediumFish = mediumBox.Checked;
            cfg.BigFish = bigBox.Checked;
            cfg.AngelFish = angelBox.Checked;
            cfg.EelFish = eelBox.Checked;

            if (!cfg.AnySpecies())
            {
                cfg.SmallFish = true;
                smallBox.Checked = true;
            }
        }

        public void RefreshValues()
        {
            loading = true;

            if (cfg.Mode == "desktop") modeBox.SelectedIndex = 1;
            else if (cfg.Mode == "overlay") modeBox.SelectedIndex = 2;
            else modeBox.SelectedIndex = 0;

            int presetIndex = presets.Count;
            for (int i = 0; i < presets.Count; i++)
                if (presets[i].Key == cfg.Preset) presetIndex = i;

            presetBox.SelectedIndex = presetIndex;

            fishNum.Value = Settings.Clamp(cfg.FishCount, (int)fishNum.Minimum, (int)fishNum.Maximum);
            fpsNum.Value = Settings.Clamp(cfg.Fps, (int)fpsNum.Minimum, (int)fpsNum.Maximum);
            fontNum.Value = Settings.Clamp(cfg.FontPx, (int)fontNum.Minimum, (int)fontNum.Maximum);

            glassBar.Value = Settings.Clamp(cfg.GlassAlpha, glassBar.Minimum, glassBar.Maximum);
            rBar.Value = Settings.Clamp(cfg.WaterR, rBar.Minimum, rBar.Maximum);
            gBar.Value = Settings.Clamp(cfg.WaterG, gBar.Minimum, gBar.Maximum);
            bBar.Value = Settings.Clamp(cfg.WaterB, bBar.Minimum, bBar.Maximum);

            glassValue.Text = cfg.GlassAlpha.ToString();
            colorValue.Text = cfg.WaterR + "," + cfg.WaterG + "," + cfg.WaterB;

            bubblesBox.Checked = cfg.Bubbles;
            plantsBox.Checked = cfg.Plants;
            castleBox.Checked = cfg.Castle;
            snailBox.Checked = cfg.Snail;
            jellyBox.Checked = cfg.Jelly;
            frameBox.Checked = cfg.ShowFrame;

            smallBox.Checked = cfg.SmallFish;
            dartBox.Checked = cfg.DartFish;
            mediumBox.Checked = cfg.MediumFish;
            bigBox.Checked = cfg.BigFish;
            angelBox.Checked = cfg.AngelFish;
            eelBox.Checked = cfg.EelFish;

            loading = false;
            RefreshPreview();
        }

        void RefreshPreview()
        {
            if (preview != null) preview.Invalidate();
        }

        static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;

            using (System.Threading.Mutex m = new System.Threading.Mutex(true, "AquaDesk_SingleInstance_2_2_alpha", out created))
            {
                if (!created) return;

                try { Native.SetProcessDPIAware(); }
                catch { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TankForm());

                GC.KeepAlive(m);
            }
        }
    }
}