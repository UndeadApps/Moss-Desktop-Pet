using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Xml.Serialization;
using Microsoft.Win32;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        bool first;
        using (var instance = new Mutex(true, @"Local\MossDesktopPet", out first))
        {
            if (!first) return;
            Native.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var pet = new PetWindow()) Application.Run(pet);
        }
    }
}

public sealed class PetState
{
    public double Fullness = 80;
    public double Joy = 85;
    public double Energy = 82;
    public DateTime SavedUtc = DateTime.UtcNow;
    public bool Paused;
    public int Size = 68;
    public string MonitorName = "";

    private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(PetState));
    private static string StatePath
    {
        get
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Moss Desktop Pet", "care.xml");
        }
    }

    public static PetState Load()
    {
        try
        {
            using (var file = File.OpenRead(StatePath))
            {
                var state = (PetState)Serializer.Deserialize(file);
                double hours = Math.Min(24, Math.Max(0, (DateTime.UtcNow - state.SavedUtc).TotalHours));
                state.Fullness = Clamp(state.Fullness - hours * 2);
                state.Joy = Clamp(state.Joy - hours);
                state.Energy = Clamp(state.Energy + hours * 4);
                if (state.Size != 52 && state.Size != 68 && state.Size != 88) state.Size = 68;
                return state;
            }
        }
        catch (IOException) { return new PetState(); }
        catch (InvalidOperationException) { return new PetState(); }
        catch (UnauthorizedAccessException) { return new PetState(); }
    }

    public void Save()
    {
        try
        {
            SavedUtc = DateTime.UtcNow;
            string path = StatePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string staged = path + ".next";
            using (var file = File.Create(staged)) Serializer.Serialize(file, this);
            if (File.Exists(path)) File.Replace(staged, path, null);
            else File.Move(staged, path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (InvalidOperationException) { }
    }

    public static double Clamp(double value)
    {
        return double.IsNaN(value) ? 50 : Math.Min(100, Math.Max(0, value));
    }
}

internal sealed class PetWindow : Form
{
    private const int Sit = 2, Sleep = 3;
    private const int WalkStart = 4, WalkCount = 6;
    private const int HalfBlink = 10, ClosedEyes = 11, OpenMouth = 12, Chew = 13;
    private const int BlinkLength = 180;
    private readonly PetState state = PetState.Load();
    private readonly Bitmap[] poses = new Bitmap[14];
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly Icon icon;
    private readonly Random random = new Random();
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private long lastTick, lastSave, nextMotion, reactionStart, reactionUntil;
    private long sleepStart, nextBlink, lastScreenCheck, lastFullScreenCheck;
    private double walkedSeconds;
    private double lane;
    private int direction = 1, renderedPose = -1, renderedDirection, renderedSize;
    private string reaction = "";
    private bool walking, sleeping, fullscreen, positioned, verticalLane;
    private DateTime hiddenUntil = DateTime.MinValue;
    private Rectangle area;
    private Point lastLocation;
    private Screen monitor;
    private Rectangle monitorBounds;
    private bool pointerDown, dragging;
    private Point pressOrigin, grabOffset;
    private int grabSize;

    public PetWindow()
    {
        Text = "Moss Desktop Pet";
        ShowInTaskbar = false;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        Cursor = Cursors.Hand;
        var assembly = Assembly.GetExecutingAssembly();
        for (int i = 0; i < poses.Length; i++)
        {
            using (var stream = assembly.GetManifestResourceStream("moss." + i + ".png"))
            using (var source = Image.FromStream(stream))
                poses[i] = new Bitmap(source);
        }
        using (var stream = assembly.GetManifestResourceStream("moss.ico"))
        using (var source = new Icon(stream))
            icon = (Icon)source.Clone();
        Icon = icon;
        tray.Icon = icon;
        tray.Text = "Moss Desktop Pet";
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.MouseClick += delegate(object sender, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left) menu.Show(Cursor.Position);
        };
        menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) { BuildMenu(); e.Cancel = false; };

        timer.Interval = 33;
        timer.Tick += delegate { TickPet(); };
        nextMotion = 1400;
        lastFullScreenCheck = -400;
        nextBlink = random.Next(2400, 4300);
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            var style = base.CreateParams;
            style.ExStyle |= 0x80000 | 0x80 | 0x08000000;
            return style;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        TickPet();
        timer.Start();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        pointerDown = true;
        pressOrigin = Cursor.Position;
        grabOffset = new Point(pressOrigin.X - lastLocation.X, pressOrigin.Y - lastLocation.Y);
        grabSize = Math.Max(1, renderedSize);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (pointerDown) TickPet();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && pointerDown) ReleasePet(true);
        else if (e.Button == MouseButtons.Right && !pointerDown) menu.Show(Cursor.Position);
    }

    private void CheckPickup(Point pointer)
    {
        Size threshold = SystemInformation.DragSize;
        if (dragging || (Math.Abs(pointer.X - pressOrigin.X) < Math.Max(2, threshold.Width / 2) &&
            Math.Abs(pointer.Y - pressOrigin.Y) < Math.Max(2, threshold.Height / 2))) return;
        dragging = true;
        Cursor = Cursors.SizeAll;
        walking = false;
        reactionUntil = 0;
    }

    private Point CarriedLocation(Point pointer, int bodySize)
    {
        return new Point(pointer.X - (int)Math.Round(grabOffset.X * bodySize / (double)grabSize),
            pointer.Y - (int)Math.Round(grabOffset.Y * bodySize / (double)grabSize));
    }

    private void ReleasePet(bool openMenu)
    {
        Point pointer = Cursor.Position;
        if (dragging)
        {
            monitor = Screen.FromPoint(pointer);
            Point drop = CarriedLocation(pointer, BodySize(monitor.Bounds));
            state.MonitorName = monitor.DeviceName;
            UpdateLane(monitor, drop);
            lastFullScreenCheck = -400;
            nextMotion = clock.ElapsedMilliseconds + 950;
            state.Save();
        }
        bool wasDragging = dragging;
        pointerDown = false;
        dragging = false;
        Cursor = Cursors.Hand;
        Capture = false;
        if (openMenu && !wasDragging) menu.Show(pointer);
        TickPet();
    }

    private Screen SavedMonitor()
    {
        foreach (Screen screen in Screen.AllScreens)
        {
            if (string.Equals(screen.DeviceName, state.MonitorName, StringComparison.OrdinalIgnoreCase))
                return screen;
        }
        return Screen.PrimaryScreen;
    }

    private int BodySize(Rectangle bounds)
    {
        return Math.Max(32, (int)Math.Round(state.Size * Native.DpiAt(bounds.Left + 8, bounds.Top + 8) / 96.0));
    }

    private void UpdateLane(Screen screen, Point? drop)
    {
        Rectangle nextArea = screen.WorkingArea;
        Rectangle nextBounds = screen.Bounds;
        if (positioned && !drop.HasValue && area == nextArea && monitorBounds == nextBounds) return;
        bool sameEdge = positioned && monitorBounds == nextBounds;
        monitorBounds = nextBounds;
        area = nextArea;
        verticalLane = area.Left > monitorBounds.Left || area.Right < monitorBounds.Right;
        if (drop.HasValue) lane = verticalLane ? drop.Value.Y : drop.Value.X;
        else if (!sameEdge) lane = verticalLane ? area.Bottom - 250 : area.Right - 250;
        positioned = true;
        renderedPose = -1;
        lastFullScreenCheck = -400;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            foreach (var pose in poses) if (pose != null) pose.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        state.Save();
        base.OnFormClosing(e);
    }

    private void BuildMenu()
    {
        menu.SuspendLayout();
        try
        {
            while (menu.Items.Count > 0)
            {
                var item = menu.Items[0];
                menu.Items.RemoveAt(0);
                item.Dispose();
            }
            var heading = new ToolStripLabel("Moss  ·  " + Mood());
            heading.Font = new Font(menu.Font, FontStyle.Bold);
            menu.Items.Add(heading);
            menu.Items.Add(new ToolStripLabel(string.Format("Food {0:0}%   Joy {1:0}%   Energy {2:0}%",
                state.Fullness, state.Joy, state.Energy)));
            menu.Items.Add(new ToolStripSeparator());
            AddItem("Feed a berry", delegate {
                state.Fullness = PetState.Clamp(state.Fullness + 22);
                state.Joy = PetState.Clamp(state.Joy + 3);
                React("berry");
            });
            AddItem("Pet Moss", delegate { state.Joy = PetState.Clamp(state.Joy + 7); React("heart"); });
            AddItem("Play", delegate {
                state.Joy = PetState.Clamp(state.Joy + 20);
                state.Energy = PetState.Clamp(state.Energy - 12);
                state.Fullness = PetState.Clamp(state.Fullness - 4);
                React("spark");
            });
            AddItem(sleeping ? "Wake up" : "Take a nap", delegate {
                sleeping = !sleeping;
                sleepStart = clock.ElapsedMilliseconds;
                reactionUntil = 0;
                walking = false;
                nextMotion = clock.ElapsedMilliseconds + 1100;
                renderedPose = -1;
                TickPet();
            });
            menu.Items.Add(new ToolStripSeparator());
            AddItem(state.Paused ? "Resume wandering" : "Pause wandering", delegate {
                state.Paused = !state.Paused;
                if (state.Paused) walking = false;
                state.Save();
                TickPet();
            });
            var size = new ToolStripMenuItem("Pet size");
            foreach (int value in new[] { 52, 68, 88 })
            {
                var choice = new ToolStripMenuItem(value == 52 ? "Tiny" : value == 68 ? "Small" : "Large");
                choice.Checked = state.Size == value;
                int chosen = value;
                choice.Click += delegate { state.Size = chosen; state.Save(); TickPet(); };
                size.DropDownItems.Add(choice);
            }
            menu.Items.Add(size);
            AddItem(DateTime.UtcNow < hiddenUntil ? "Show Moss" : "Hide for 15 minutes", delegate {
                hiddenUntil = DateTime.UtcNow < hiddenUntil ? DateTime.MinValue : DateTime.UtcNow.AddMinutes(15);
                TickPet();
            });
            var startup = new ToolStripMenuItem("Start with Windows") { Checked = WindowsStartup.Enabled };
            startup.Click += delegate {
                try { WindowsStartup.SetEnabled(!startup.Checked); }
                catch (UnauthorizedAccessException) { ShowStartupError(); }
                catch (System.Security.SecurityException) { ShowStartupError(); }
                catch (IOException) { ShowStartupError(); }
            };
            menu.Items.Add(startup);
            AddItem("Exit", Close);
        }
        finally { menu.ResumeLayout(); }
    }

    private static void ShowStartupError()
    {
        MessageBox.Show("Windows could not update the startup setting.", "Moss Desktop Pet",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void AddItem(string label, Action action)
    {
        menu.Items.Add(label, null, delegate { action(); });
    }

    private string Mood()
    {
        if (sleeping) return "Sleeping";
        if (state.Fullness < 25) return "Hungry";
        if (state.Energy < 25) return "Sleepy";
        if (state.Joy < 25) return "Wants company";
        return "Content";
    }

    private void React(string kind)
    {
        reaction = kind;
        reactionStart = clock.ElapsedMilliseconds;
        reactionUntil = reactionStart + (kind == "berry" ? 1550 : kind == "spark" ? 1150 : 1450);
        nextMotion = reactionUntil + 500;
        walking = false;
        sleeping = false;
        state.Save();
        TickPet();
    }

    private void TickPet()
    {
        long now = clock.ElapsedMilliseconds;
        double seconds = Math.Min(3, (now - lastTick) / 1000.0);
        lastTick = now;
        state.Fullness = PetState.Clamp(state.Fullness - seconds / 165);
        state.Joy = PetState.Clamp(state.Joy - seconds / 270);
        state.Energy = PetState.Clamp(state.Energy + (sleeping ? seconds / 2.1 : -seconds / 260));
        if (now - lastSave > 30000)
        {
            state.Save();
            lastSave = now;
        }

        Point pointer = Cursor.Position;
        if (pointerDown)
        {
            if (!Capture && !Native.LeftButtonHeld())
            {
                ReleasePet(false);
                return;
            }
            CheckPickup(pointer);
        }

        if (!positioned || now - lastScreenCheck > 1500)
        {
            monitor = SavedMonitor();
            UpdateLane(monitor, null);
            lastScreenCheck = now;
        }

        Rectangle bounds = dragging ? Screen.FromPoint(pointer).Bounds : monitorBounds;
        if (now - lastFullScreenCheck > 370)
        {
            fullscreen = Native.ForegroundCovers(monitorBounds, Handle);
            lastFullScreenCheck = now;
        }
        bool offstage = !pointerDown && (fullscreen || DateTime.UtcNow < hiddenUntil);
        if (offstage)
        {
            if (Visible) Hide();
            return;
        }

        int dpiSize = BodySize(bounds);
        int width = (int)Math.Ceiling(dpiSize * 1.42);
        int height = (int)Math.Ceiling(dpiSize * 1.61);
        const int inset = 5;
        double min = (verticalLane ? area.Top : area.Left) + inset;
        double max = Math.Max(min, (verticalLane ? area.Bottom - height : area.Right - width) - inset);
        bool reacting = now < reactionUntil;
        if (!pointerDown && !state.Paused && !sleeping && !menu.Visible && !reacting)
        {
            if (now >= nextMotion)
            {
                walking = !walking;
                if (walking && random.Next(3) == 0) direction = -direction;
                nextMotion = now + (walking ? random.Next(4600, 10400) : random.Next(2100, 5500));
            }
            if (walking)
            {
                lane += direction * seconds * dpiSize * 0.41;
                walkedSeconds += seconds;
                if (lane <= min) direction = 1;
                if (lane >= max) direction = -1;
            }
        }
        lane = Math.Min(max, Math.Max(min, lane));
        bool atTop = area.Top > bounds.Top;
        int x = verticalLane ? (area.Left > bounds.Left ? area.Left : area.Right - width) : (int)lane;
        int y = verticalLane ? (int)lane : (atTop ? area.Top : area.Bottom - height - (area == bounds ? 3 : 0));
        var location = dragging ? CarriedLocation(pointer, dpiSize) : new Point(x, y);

        bool stepping = !pointerDown && walking && !state.Paused && !menu.Visible && !reacting;
        if (now > nextBlink + BlinkLength) nextBlink = now + random.Next(2700, 6200);
        int pose = Sit;
        if (sleeping) pose = Sleep;
        else if (stepping) pose = WalkStart + ((int)(walkedSeconds * 11) % WalkCount);
        else if (reacting && reaction == "berry")
        {
            long elapsed = now - reactionStart;
            if (elapsed >= 245 && elapsed < 640) pose = OpenMouth;
            else if (elapsed >= 640 && elapsed < 1280) pose = (elapsed / 107) % 2 == 0 ? Chew : OpenMouth;
        }
        else if (!reacting && now >= nextBlink)
        {
            long blink = now - nextBlink;
            pose = blink < 47 || blink >= 125 ? HalfBlink : ClosedEyes;
        }
        bool animate = reacting || sleeping || stepping;

        if (!Visible) { Show(); renderedPose = -1; }
        if (renderedPose != pose || renderedDirection != direction || renderedSize != dpiSize || animate)
        {
            Render(pose, dpiSize, new Size(width, height), location, now);
            renderedPose = animate ? -1 : pose;
            renderedDirection = direction;
            renderedSize = dpiSize;
        }
        else if (lastLocation != location)
        {
            Native.Move(Handle, location);
        }
        lastLocation = location;
    }

    private void Render(int pose, int body, Size frameSize, Point position, long now)
    {
        using (var frame = new Bitmap(frameSize.Width, frameSize.Height, PixelFormat.Format32bppPArgb))
        using (var graphics = Graphics.FromImage(frame))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Bitmap art = poses[pose];
            double scale = Math.Min((body - 2.0) / art.Width, (body - 2.0) / art.Height);
            float width = (float)(art.Width * scale);
            float height = (float)(art.Height * scale);
            float center = frameSize.Width / 2f;
            float ground = frameSize.Height - 1;
            float lift = 0;
            float angle = 0;
            bool stepping = pose >= WalkStart && pose < WalkStart + WalkCount;
            if (stepping)
            {
                lift = (float)(Math.Sin(walkedSeconds * 2 * Math.PI * 11 / WalkCount) * 0.75 + 0.75);
            }
            if (pose == Sleep)
            {
                var breath = (1 - Math.Cos((now - sleepStart) * 2 * Math.PI / 3200.0)) / 2;
                height *= (float)(1 + breath * 0.036);
                width *= (float)(1 + breath * 0.009);
            }

            bool reacting = now < reactionUntil;
            float progress = reacting ? (now - reactionStart) / (float)(reactionUntil - reactionStart) : 0;
            if (reacting && reaction == "spark")
            {
                double leap = Math.Max(0, Math.Min(1, (progress - 0.08) / 0.79));
                lift = (float)(Math.Sin(leap * Math.PI) * body * 0.43);
                double spin = Math.Max(0, Math.Min(1, (leap - 0.10) / 0.80));
                angle = (float)((spin * spin * (3 - 2 * spin)) * 360.0) * direction;
            }
            if (reacting && reaction == "berry" && pose == Chew)
            {
                height *= 0.981f;
                width *= 1.014f;
            }

            var transform = graphics.Save();
            graphics.TranslateTransform(center, ground - height / 2 - lift);
            if (angle != 0) graphics.RotateTransform(angle);
            if (stepping && direction < 0) graphics.ScaleTransform(-1, 1);
            graphics.DrawImage(art, new RectangleF(-width / 2, -height / 2, width, height));
            graphics.Restore(transform);

            if (pose == Sleep) DrawDream(graphics, body, center, ground - height, now);
            if (reacting)
            {
                if (reaction == "berry" && progress < 0.50f)
                    DrawBerry(graphics, body, center, ground - height, height, progress * 2);
                if (reaction == "heart" || reaction == "spark")
                {
                    string mark = reaction == "heart" ? "\u2665" : "\u2726";
                    Color tint = reaction == "heart" ? Color.FromArgb(255, 142, 172) : Color.FromArgb(255, 217, 99);
                    DrawMark(graphics, mark, tint, body * 0.25f,
                        center + body * 0.32f, ground - height - body * (0.10f + progress * 0.16f), 1 - progress);
                }
            }
            Native.Draw(Handle, frame, position);
        }
    }

    private void DrawDream(Graphics graphics, int body, float center, float head, long now)
    {
        long elapsed = now - sleepStart;
        if (elapsed < 1750) return;
        double phase = (elapsed - 1750) % 5100;
        for (int i = 0; i < 3; i++)
        {
            float progress = (float)((phase - i * 325) / 1500.0);
            if (progress < 0 || progress > 1) continue;
            float opacity = (float)Math.Sin(progress * Math.PI);
            DrawMark(graphics, "z", Color.FromArgb(203, 227, 255), body * (0.13f + progress * 0.10f),
                center + body * (0.08f + progress * 0.29f), head - body * (0.05f + progress * 0.34f), opacity);
        }
    }

    private static void DrawBerry(Graphics graphics, int body, float center, float head, float height, float fraction)
    {
        float mouth = head + height * 0.48f;
        float x = center + body * (0.38f - 0.30f * fraction);
        float y = mouth - (float)Math.Sin(fraction * Math.PI) * body * 0.15f;
        float radius = body * (0.089f - 0.027f * fraction);
        using (var red = new SolidBrush(Color.FromArgb(236, 76, 115)))
        using (var glint = new SolidBrush(Color.FromArgb(255, 171, 188)))
        using (var leaf = new SolidBrush(Color.FromArgb(145, 213, 95)))
        {
            graphics.FillEllipse(red, x - radius, y - radius, radius * 2, radius * 2);
            graphics.FillEllipse(glint, x - radius * 0.55f, y - radius * 0.52f, radius * 0.52f, radius * 0.42f);
            graphics.FillEllipse(leaf, x, y - radius * 1.32f, radius, radius * 0.53f);
        }
    }

    private static void DrawMark(Graphics graphics, string mark, Color color, float size,
        float x, float y, float opacity)
    {
        int alpha = (int)(Math.Min(1, Math.Max(0, opacity)) * 255);
        using (var font = new Font("Segoe UI Symbol", Math.Max(8, size), FontStyle.Bold, GraphicsUnit.Pixel))
        using (var shade = new SolidBrush(Color.FromArgb(alpha * 2 / 3, 39, 53, 68)))
        using (var fill = new SolidBrush(Color.FromArgb(alpha, color)))
        {
            graphics.DrawString(mark, font, shade, x + 1, y + 1);
            graphics.DrawString(mark, font, fill, x, y);
        }
    }
}

internal static class WindowsStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Moss Desktop Pet";

    public static bool Enabled
    {
        get
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return key != null && key.GetValue(ValueName) is string;
            }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
            catch (IOException) { return false; }
        }
    }

    public static void SetEnabled(bool enabled)
    {
        using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (key == null) throw new IOException("Could not open Windows startup settings.");
            if (enabled) key.SetValue(ValueName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
            else key.DeleteValue(ValueName, false);
        }
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Position { public int X, Y; public Position(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)]
    private struct Bounds { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Blend { public byte Operation, Flags, Opacity, Alpha; }

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Position point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);
    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr destination, ref Position position,
        ref Position size, IntPtr source, ref Position origin, uint key, ref Blend blend, uint flags);

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    public static bool LeftButtonHeld()
    {
        return (GetAsyncKeyState(SystemInformation.MouseButtonsSwapped ? 2 : 1) & 0x8000) != 0;
    }

    public static void EnableDpiAwareness()
    {
        try { SetProcessDpiAwarenessContext(new IntPtr(-4)); }
        catch (EntryPointNotFoundException) { }
    }

    public static uint DpiAt(int x, int y)
    {
        uint horizontal, vertical;
        try
        {
            if (GetDpiForMonitor(MonitorFromPoint(new Position(x, y), 2), 0, out horizontal, out vertical) == 0)
                return horizontal;
        }
        catch (DllNotFoundException) { }
        return 96;
    }

    public static bool ForegroundCovers(Rectangle screen, IntPtr self)
    {
        IntPtr foreground = GetForegroundWindow();
        Bounds rect;
        if (foreground == IntPtr.Zero || foreground == self || foreground == GetShellWindow()) return false;
        var name = new System.Text.StringBuilder(128);
        GetClassName(foreground, name, name.Capacity);
        string windowClass = name.ToString();
        if (windowClass == "Progman" || windowClass == "WorkerW" || windowClass.StartsWith("Shell_")) return false;
        return
            GetWindowRect(foreground, out rect) && rect.Left <= screen.Left && rect.Top <= screen.Top &&
            rect.Right >= screen.Right && rect.Bottom >= screen.Bottom;
    }

    public static void Move(IntPtr window, Point position)
    {
        SetWindowPos(window, IntPtr.Zero, position.X, position.Y, 0, 0, 0x0015);
    }

    public static void Draw(IntPtr window, Bitmap frame, Point point)
    {
        IntPtr display = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(display);
        IntPtr bitmap = frame.GetHbitmap(Color.FromArgb(0));
        IntPtr previous = SelectObject(memory, bitmap);
        try
        {
            var position = new Position(point.X, point.Y);
            var size = new Position(frame.Width, frame.Height);
            var origin = new Position(0, 0);
            var blend = new Blend { Opacity = 255, Alpha = 1 };
            UpdateLayeredWindow(window, display, ref position, ref size, memory, ref origin, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, display);
        }
    }
}
