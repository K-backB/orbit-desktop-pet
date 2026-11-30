using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace OrbitDesktop
{
    internal static class Program
    {
        [STAThread]
        public static int Main()
        {
            bool first;
            using (var mutex = new Mutex(true, "Local\\OrbitDesktopPortable", out first))
            {
                if (!first)
                {
                    MessageBox.Show("小轨已经在陪你啦。可在系统托盘找到他。", "小轨");
                    return 0;
                }
                try
                {
                    var application = new System.Windows.Application();
                    application.ShutdownMode = ShutdownMode.OnMainWindowClose;
                    application.Run(new PetWindow());
                    return 0;
                }
                catch (Exception error)
                {
                    MessageBox.Show("小轨没能启动。请先完整解压文件夹，再双击程序。\n\n" + error.Message, "小轨");
                    return 1;
                }
            }
        }
    }

    internal sealed class PetFrame
    {
        public BitmapSource Image;
        public byte[] Pixels;
        public PetFrame(BitmapSource image)
        {
            Image = image;
            Image.Freeze();
            var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            Pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            converted.CopyPixels(Pixels, image.PixelWidth * 4, 0);
        }
    }

    internal sealed class PetSettings
    {
        public double Left = double.NaN, Top = double.NaN, Scale = 1.25;
        public bool Topmost = true, Quiet, Explore, ReplayDeletion;
        public string Outfit = PetOutfit.Default.Id;
        public DateTime Date = DateTime.Today;
        public int Rounds, Minutes;
        public static PetSettings Read(string path)
        {
            var result = new PetSettings();
            if (!File.Exists(path)) return result;
            var document = new XmlDocument();
            document.XmlResolver = null;
            document.Load(path);
            foreach (XmlNode node in document.DocumentElement.ChildNodes)
            {
                double number;
                int count;
                bool flag;
                if (node.Name == "Left" && double.TryParse(node.InnerText, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) result.Left = number;
                if (node.Name == "Top" && double.TryParse(node.InnerText, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) result.Top = number;
                if (node.Name == "Scale" && double.TryParse(node.InnerText, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && (number == .8 || number == 1 || number == 1.25)) result.Scale = number;
                if (node.Name == "Topmost" && bool.TryParse(node.InnerText, out flag)) result.Topmost = flag;
                if (node.Name == "Quiet" && bool.TryParse(node.InnerText, out flag)) result.Quiet = flag;
                if (node.Name == "Explore" && bool.TryParse(node.InnerText, out flag)) result.Explore = flag;
                if (node.Name == "ReplayDeletion" && bool.TryParse(node.InnerText, out flag)) result.ReplayDeletion = flag;
                if (node.Name == "Outfit" && PetOutfit.IsKnown(node.InnerText)) result.Outfit = node.InnerText;
                if (node.Name == "Date") { DateTime date; if (DateTime.TryParseExact(node.InnerText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date)) result.Date = date; }
                if (node.Name == "Rounds" && int.TryParse(node.InnerText, out count)) result.Rounds = count;
                if (node.Name == "Minutes" && int.TryParse(node.InnerText, out count)) result.Minutes = count;
            }
            return result;
        }
        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (var writer = XmlWriter.Create(path, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
            {
                writer.WriteStartElement("OrbitDesktop");
                writer.WriteElementString("Left", Left.ToString(CultureInfo.InvariantCulture));
                writer.WriteElementString("Top", Top.ToString(CultureInfo.InvariantCulture));
                writer.WriteElementString("Scale", Scale.ToString(CultureInfo.InvariantCulture));
                writer.WriteElementString("Topmost", Topmost.ToString());
                writer.WriteElementString("Quiet", Quiet.ToString());
                writer.WriteElementString("Explore", Explore.ToString());
                writer.WriteElementString("ReplayDeletion", ReplayDeletion.ToString());
                writer.WriteElementString("Outfit", Outfit);
                writer.WriteElementString("Date", Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                writer.WriteElementString("Rounds", Rounds.ToString(CultureInfo.InvariantCulture));
                writer.WriteElementString("Minutes", Minutes.ToString(CultureInfo.InvariantCulture));
                writer.WriteEndElement();
            }
        }
    }

    internal sealed partial class PetWindow : Window
    {
        private static readonly int[][] Durations = {
            new[] {280,110,110,140,140,320}, new[] {120,120,120,120,120,120,120,220},
            new[] {120,120,120,120,120,120,120,220}, new[] {140,140,140,280},
            new[] {140,140,140,140,280}, new[] {140,140,140,140,140,140,140,240},
            new[] {150,150,150,150,150,260}, new[] {120,120,120,120,120,220}, new[] {150,150,150,150,150,280}
        };
        private List<PetFrame>[] rows;
        private Dictionary<string, List<PetFrame>> extras;
        private static readonly Dictionary<string, int[]> ExtraDurations = new Dictionary<string, int[]> {
            { "eat", new[] {250,200,250,280,280,400} },
            { "stretch", new[] {200,140,100,200,120,250} },
            { "charge", new[] {200,220,300,400,400,250} },
            { "kick", new[] {150,150,100,160,120,200} },
            { "stomp", new[] {140,145,165,140,120,170} }
        };
        private readonly System.Windows.Controls.Image sprite = new System.Windows.Controls.Image { Stretch = Stretch.Fill, Cursor = Cursors.Hand };
        private readonly DispatcherTimer animation = new DispatcherTimer();
        private readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        private readonly DispatcherTimer movement = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        private readonly DispatcherTimer click = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime) };
        private readonly Random random = new Random();
        private readonly PetDialogue dialogue = new PetDialogue();
        private readonly uint processId = (uint)Process.GetCurrentProcess().Id;
        private readonly FocusSession session = new FocusSession(DateTime.Now);
        private readonly string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "settings.xml");
        private readonly string executablePath = Process.GetCurrentProcess().MainModule.FileName;
        private readonly Popup bubble = new Popup { AllowsTransparency = true, StaysOpen = true, Focusable = false, Placement = PlacementMode.Top };
        private readonly TextBlock bubbleText = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, FontSize = 14, MaxWidth = 250 };
        private PetSettings settings;
        private Forms.NotifyIcon tray;
        private Drawing.Icon trayIcon;
        private PetFrame frame;
        private List<PetFrame> playing;
        private string playingExtra;
        private int rowIndex, frameIndex;
        private int[] playingDurations;
        private bool once, gaze, down, dragging, moving, closing, refreshingIcons, fallbackNotified, saveWarningShown;
        private Point downCursor, downWindow, moveStart, moveEnd;
        private DateTime moveStarted, nextPatrol, nextIconRefresh, bubbleUntil;
        private DateTime nextAmbient, nextSpeech, lastMeal = DateTime.UtcNow;
        private bool headingToIcon;
        private double moveSeconds;
        private List<Rect> iconTargets = new List<Rect>();
        private IntPtr handle;
        private Window panel;
        private TextBlock timerText, statusText, statisticsText;
        private ComboBox durationChoice;
        private Button startButton, pauseButton, stopButton, breakButton;
        private CheckBox exploreChoice;
        private TextBlock exploreStatus;
        private CheckBox autoStartChoice;
        private bool autoStartEnabled;
        private string startupWarning;
        private DateTime lastSavedDate;

        public PetWindow()
        {
            bool firstRun = !File.Exists(settingsPath);
            Title = "小轨 · 桌面伙伴";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            try { settings = PetSettings.Read(settingsPath); }
            catch (Exception e) { if (!(e is IOException || e is UnauthorizedAccessException || e is XmlException)) throw; settings = new PetSettings(); startupWarning = "旧设置没能读取，先用默认位置陪你。"; }
            Topmost = settings.Topmost;
            RefreshAutoStart();
            session.RestoreStatistics(settings.Date, settings.Rounds, settings.Minutes, DateTime.Now);
            lastSavedDate = session.StatisticsDate;
            if (!TryLoadWardrobe(settings.Outfit))
            {
                settings.Outfit = PetOutfit.Default.Id;
                startupWarning = "那套衣服暂时没找到，先穿回极光青。";
            }
            InitFileDrop();
            sprite.ContextMenu = MakeMenu();
            sprite.MouseLeftButtonDown += OnDown;
            sprite.MouseMove += OnMove;
            sprite.MouseLeftButtonUp += OnUp;
            bubble.PlacementTarget = sprite;
            InitBubble();
            animation.Tick += Animate;
            clock.Tick += UpdateClock;
            movement.Tick += MovePet;
            click.Tick += delegate { click.Stop(); PlayRow(3, true); Say(dialogue.Greeting.Next(random)); };
            SourceInitialized += delegate
            {
                handle = new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(handle).AddHook(WindowMessage);
            };
            Loaded += delegate
            {
                PlayBase();
                if (Finite(settings.Left) && Finite(settings.Top)) { Left = settings.Left; Top = settings.Top; Clamp(); }
                else Home();
                MakeTray();
                nextPatrol = DateTime.UtcNow.AddSeconds(12);
                nextAmbient = DateTime.UtcNow.AddSeconds(9);
                nextSpeech = DateTime.UtcNow.AddSeconds(18);
                if (settings.Explore) RefreshIcons();
                RefreshDeletionWatcher();
                clock.Start();
                movement.Start();
                Say(startupWarning ?? "我是小轨！拖动我，右键打开菜单。", 7);
                if (firstRun) ShowPanel();
            };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                if (recycling) { args.Cancel = true; Say("等我把文件放进回收站，再一起收工。", 4); return; }
                closing = true;
                SaveSettings();
                animation.Stop(); clock.Stop(); movement.Stop(); click.Stop();
                bubble.IsOpen = false;
                CloseKickEffect();
                CloseDeletionWatcher();
                CloseFileActions();
                if (wardrobe != null) wardrobe.Close();
                if (panel != null) panel.Close();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (trayIcon != null) trayIcon.Dispose();
            };
        }

        private static bool Finite(double value) { return !double.IsNaN(value) && !double.IsInfinity(value); }
        private static SolidColorBrush Brush(string color) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); }
        private static BitmapImage ReadBitmap(string path)
        {
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path, UriKind.Absolute); image.EndInit(); image.Freeze(); return image;
        }
        private void LoadArtwork(string outfit)
        {
            string root = PetOutfit.ArtworkFolder(outfit);
            var atlas = ReadBitmap(Path.Combine(root, "pet.png"));
            if (atlas.PixelWidth != 1536 || atlas.PixelHeight != 2288) throw new InvalidDataException("宠物图集尺寸不正确。");
            var newRows = new List<PetFrame>[11];
            var newExtras = new Dictionary<string, List<PetFrame>>();
            for (int r = 0; r < 11; r++)
            {
                newRows[r] = new List<PetFrame>();
                int count = r < 9 ? Durations[r].Length : 8;
                for (int c = 0; c < count; c++) newRows[r].Add(new PetFrame(new CroppedBitmap(atlas, new Int32Rect(c * 192, r * 208, 192, 208))));
            }
            foreach (var extra in ExtraDurations)
            {
                string folder = Path.Combine(root, extra.Key);
                var frames = new List<PetFrame>();
                if (Directory.Exists(folder))
                    foreach (string path in Directory.GetFiles(folder, "*.png").OrderBy(p => p, StringComparer.Ordinal))
                        frames.Add(new PetFrame(ReadBitmap(path)));
                if (frames.Count == extra.Value.Length) newExtras[extra.Key] = frames;
                else if (outfit != PetOutfit.Default.Id) throw new InvalidDataException("换装动作素材不完整。");
            }
            rows = newRows;
            extras = newExtras;
            if (playing == null) return;
            if (rowIndex >= 0) playing = rows[rowIndex];
            else if (!extras.TryGetValue(playingExtra, out playing)) { PlayBase(); return; }
            gaze = false;
            SetFrame(playing[frameIndex]);
        }
        private void SetFrame(PetFrame value)
        {
            double center = Finite(Left) && Width > 0 ? Left + Width / 2 : 0;
            double bottom = Finite(Top) && Height > 0 ? Top + Height : 0;
            bool sized = frame != null;
            frame = value;
            Width = value.Image.PixelWidth * settings.Scale;
            Height = value.Image.PixelHeight * settings.Scale;
            if (sized) { Left = center - Width / 2; Top = bottom - Height; }
            sprite.Source = value.Image;
            if (IsLoaded) Clamp();
        }
        private void PlayRow(int index, bool oneTime)
        {
            gaze = false; once = oneTime; rowIndex = index; frameIndex = 0; playing = rows[index]; playingExtra = null;
            playingDurations = Durations[index];
            SetFrame(playing[0]); animation.Interval = TimeSpan.FromMilliseconds(playingDurations[0]); animation.Start();
        }
        private void PlayBase()
        {
            PlayRow(session.Kind == SessionKind.None ? 0 : session.Kind == SessionKind.Focus && !session.IsPaused ? 7 : 6, false);
        }
        private bool PlayExtra(string name, bool cancelMovement = true)
        {
            if (cancelMovement) CancelMovement();
            click.Stop();
            List<PetFrame> frames;
            if (!extras.TryGetValue(name, out frames)) { PlayRow(3, true); Say("这个动作素材还没放好，先打个招呼！"); return false; }
            gaze = false; once = true; rowIndex = -1; frameIndex = 0; playing = frames; playingExtra = name;
            playingDurations = ExtraDurations[name];
            SetFrame(playing[0]); animation.Interval = TimeSpan.FromMilliseconds(playingDurations[0]); animation.Start(); return true;
        }
        private void Animate(object sender, EventArgs e)
        {
            if (gaze || playing == null) return;
            frameIndex++;
            if (frameIndex >= playing.Count)
            {
                if (once) { PlayBase(); return; }
                frameIndex = 0;
            }
            SetFrame(playing[frameIndex]);
            animation.Interval = TimeSpan.FromMilliseconds(playingDurations[frameIndex]);
        }
        private void Say(string text, int seconds = 5, bool linkToRecycleBin = false)
        {
            if (closing) return;
            bubbleCard.IsHitTestVisible = linkToRecycleBin;
            bubbleCard.Cursor = linkToRecycleBin ? Cursors.Hand : null;
            bubbleText.Text = text;
            bubbleUntil = DateTime.UtcNow.AddSeconds(seconds);
            bubble.IsOpen = true;
        }

        private Point CursorPosition()
        {
            var position = Forms.Control.MousePosition;
            return DeviceToDip(new Point(position.X, position.Y));
        }
        private Point DeviceToDip(Point point)
        {
            var source = PresentationSource.FromVisual(this);
            return source != null && source.CompositionTarget != null ? source.CompositionTarget.TransformFromDevice.Transform(point) : point;
        }
        private List<Rect> WorkAreas()
        {
            return Forms.Screen.AllScreens.Select(screen =>
            {
                var area = screen.WorkingArea;
                return new Rect(DeviceToDip(new Point(area.Left, area.Top)), DeviceToDip(new Point(area.Right, area.Bottom)));
            }).ToList();
        }
        private Rect WorkArea(Point center)
        {
            var areas = WorkAreas();
            foreach (var area in areas) if (area.Contains(center)) return area;
            return areas.OrderBy(a => Math.Pow(a.X + a.Width / 2 - center.X, 2) + Math.Pow(a.Y + a.Height / 2 - center.Y, 2)).First();
        }
        private Point Clamped(Point position, Rect area)
        {
            double bodyWidth = 192 * settings.Scale;
            double sidePadding = (Width - bodyWidth) / 2;
            double bodyLeft = position.X + sidePadding;
            return new Point(Math.Max(area.Left, Math.Min(bodyLeft, area.Right - bodyWidth)) - sidePadding, Math.Max(area.Top, Math.Min(position.Y, area.Bottom - Height)));
        }
        private void Clamp()
        {
            if (!Finite(Left) || !Finite(Top)) return;
            var point = Clamped(new Point(Left, Top), WorkArea(new Point(Left + Width / 2, Top + Height / 2)));
            Left = point.X; Top = point.Y;
        }
        private void Home()
        {
            CancelMovement();
            var primary = Forms.Screen.PrimaryScreen.WorkingArea;
            var corner = DeviceToDip(new Point(primary.Right, primary.Bottom));
            Left = corner.X - Width - 28; Top = corner.Y - Height - 16; Clamp(); SaveSettings();
        }
        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { click.Stop(); down = false; sprite.ReleaseMouseCapture(); if (PlayExtra("stretch")) Say("伸出机械臂！"); e.Handled = true; return; }
            down = true; dragging = false; downCursor = CursorPosition(); downWindow = new Point(Left, Top);
            sprite.CaptureMouse(); CancelMovement(); bubble.IsOpen = false; e.Handled = true;
        }
        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!down || e.LeftButton != MouseButtonState.Pressed) return;
            Vector delta = CursorPosition() - downCursor;
            if (!dragging && delta.Length < 4) return;
            click.Stop();
            if (!dragging)
            {
                dragging = true;
                var before = new Point(Left, Top);
                PlayRow(delta.X >= 0 ? 1 : 2, false);
                downWindow += new Vector(Left - before.X, Top - before.Y);
            }
            Left = downWindow.X + delta.X; Top = downWindow.Y + delta.Y; Clamp();
        }
        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!down) return;
            down = false; sprite.ReleaseMouseCapture();
            if (dragging) { dragging = false; PlayBase(); SaveSettings(); }
            else { click.Stop(); click.Start(); }
            e.Handled = true;
        }

        private ContextMenu MakeMenu()
        {
            var menu = new ContextMenu { FontSize = 14 };
            AddMenu(menu, "换装", "wardrobe");
            AddMenu(menu, "喂电池", "eat"); AddMenu(menu, "伸出机械臂", "stretch"); AddMenu(menu, "电池充能", "charge"); AddMenu(menu, "小轨随记", "quotes");
            AddMenu(menu, "文件提醒", "reminders");
            AddMenu(menu, "删除回放", "replay");
            AddMenu(menu, "图标探险", "explore"); AddMenu(menu, "专注面板", "focus"); menu.Items.Add(new Separator());
            var sizes = new MenuItem { Header = "宠物大小" };
            foreach (int percent in new[] { 80, 100, 125 }) { int value = percent; var item = new MenuItem { Header = percent + "%" }; item.Click += delegate { ChangeScale(value / 100.0); }; sizes.Items.Add(item); }
            menu.Items.Add(sizes);
            AddMenu(menu, "总在最前", "topmost"); AddMenu(menu, "安静陪伴", "quiet"); AddMenu(menu, "开机自启动", "startup"); AddMenu(menu, "回到右下角", "home"); menu.Items.Add(new Separator()); AddMenu(menu, "退出", "exit");
            menu.Opened += delegate { RefreshAutoStart(); foreach (var value in menu.Items) { var item = value as MenuItem; if (item == null) continue; string command = item.Tag as string; item.IsCheckable = command == "explore" || command == "quiet" || command == "topmost" || command == "startup" || command == "replay"; item.IsChecked = CheckedCommand(command); } };
            return menu;
        }
        private void AddMenu(ContextMenu menu, string title, string command)
        {
            var item = new MenuItem { Header = title, Tag = command }; item.Click += delegate { Command(command); }; menu.Items.Add(item);
        }
        private void MakeTray()
        {
            try { trayIcon = Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName); }
            catch (ArgumentException) { trayIcon = (Drawing.Icon)Drawing.SystemIcons.Application.Clone(); }
            if (trayIcon == null) trayIcon = (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "小轨 · 右键打开菜单", Visible = true };
            var menu = new Forms.ContextMenuStrip();
            foreach (var entry in new[] { new[] { "换装", "wardrobe" }, new[] { "喂电池", "eat" }, new[] { "伸出机械臂", "stretch" }, new[] { "电池充能", "charge" }, new[] { "小轨随记", "quotes" }, new[] { "文件提醒", "reminders" }, new[] { "删除回放", "replay" }, new[] { "图标探险", "explore" }, new[] { "专注面板", "focus" }, new[] { "安静陪伴", "quiet" }, new[] { "总在最前", "topmost" }, new[] { "开机自启动", "startup" }, new[] { "回到右下角", "home" }, new[] { "退出", "exit" } })
            {
                string command = entry[1]; var item = new Forms.ToolStripMenuItem(entry[0]) { Tag = command };
                item.Click += delegate { Dispatcher.BeginInvoke(new Action(delegate { Command(command); })); }; menu.Items.Add(item);
            }
            menu.Opening += delegate { RefreshAutoStart(); foreach (Forms.ToolStripMenuItem item in menu.Items) item.Checked = CheckedCommand(item.Tag as string); };
            tray.ContextMenuStrip = menu; tray.DoubleClick += delegate { Dispatcher.BeginInvoke(new Action(ShowPanel)); };
        }
        private bool CheckedCommand(string command)
        {
            switch (command)
            {
                case "explore": return settings.Explore;
                case "quiet": return settings.Quiet;
                case "replay": return settings.ReplayDeletion;
                case "startup": return autoStartEnabled;
                case "topmost": return settings.Topmost;
                default: return false;
            }
        }
        private void Command(string command)
        {
            if (command == "wardrobe") ShowWardrobe();
            if (command == "eat") { if (PlayExtra("eat")) { lastMeal = DateTime.UtcNow; Say(dialogue.Fed.Next(random)); } }
            if (command == "stretch") { if (PlayExtra("stretch")) Say("伸出机械臂！"); }
            if (command == "charge") { if (PlayExtra("charge")) Say("充能完毕，准备出发！"); }
            if (command == "quotes") { CancelMovement(); click.Stop(); Say(dialogue.Notes.Next(random), 7); }
            if (command == "reminders") OpenFileReminders();
            if (command == "replay") ToggleDeletionReplay();
            if (command == "focus") ShowPanel();
            if (command == "explore") { settings.Explore = !settings.Explore; CancelMovement(); nextPatrol = DateTime.UtcNow.AddSeconds(1); if (settings.Explore) RefreshIcons(); Say(settings.Explore ? "出发！桌面上跳图标，忙碌时在边缘转转。" : "收到，先在这里陪你。", 6); SaveSettings(); }
            if (command == "quiet") { settings.Quiet = !settings.Quiet; CancelMovement(); Say(settings.Quiet ? "我安静待着，计时照常。" : "冒险精神，回来啦！"); SaveSettings(); }
            if (command == "topmost") { settings.Topmost = !settings.Topmost; Topmost = settings.Topmost; SaveSettings(); }
            if (command == "startup") ToggleAutoStart();
            if (command == "home") Home();
            if (command == "exit") Close();
        }
        private void RefreshAutoStart()
        {
            try { autoStartEnabled = AutoStart.IsEnabled(executablePath); }
            catch (Exception e)
            {
                if (!(e is UnauthorizedAccessException || e is SecurityException || e is IOException)) throw;
                autoStartEnabled = false;
            }
            if (autoStartChoice != null) autoStartChoice.IsChecked = autoStartEnabled;
        }
        private void ToggleAutoStart()
        {
            RefreshAutoStart();
            try
            {
                AutoStart.SetEnabled(executablePath, !autoStartEnabled);
                RefreshAutoStart();
                Say(autoStartEnabled ? "下次登录 Windows 时，我会自己来陪你。" : "收到，以后由你手动叫我出来。");
            }
            catch (Exception e)
            {
                if (!(e is UnauthorizedAccessException || e is SecurityException || e is IOException)) throw;
                RefreshAutoStart();
                Say("没能保存开机自启动设置，请检查 Windows 的启动项或权限设置。", 8);
            }
        }
        private void ChangeScale(double value) { CancelMovement(); settings.Scale = value; SetFrame(frame); SaveSettings(); }
        private void SaveSettings()
        {
            settings.Left = Left + (Width - 192 * settings.Scale) / 2;
            settings.Top = Top + Height - 208 * settings.Scale;
            settings.Date = session.StatisticsDate; settings.Rounds = session.CompletedRounds; settings.Minutes = session.CompletedMinutes;
            try { settings.Save(settingsPath); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                if (!saveWarningShown && !closing) { saveWarningShown = true; Say("这个文件夹暂时不能保存设置，本次仍可正常陪你。", 7); }
            }
        }

        private void UpdateClock(object sender, EventArgs e)
        {
            var completed = session.Tick(DateTime.UtcNow, DateTime.Now);
            if (completed != SessionKind.None)
            {
                CancelMovement(); PlayRow(4, true); SaveSettings();
                string message = completed == SessionKind.Focus ? dialogue.FocusFinished.Next(random) : "休息结束！准备好了再开始下一轮。";
                Say(message, 9);
                if (tray != null) tray.ShowBalloonTip(6000, "小轨提醒你", message, Forms.ToolTipIcon.Info);
            }
            if (lastSavedDate != session.StatisticsDate) { lastSavedDate = session.StatisticsDate; SaveSettings(); }
            if (bubble.IsOpen && DateTime.UtcNow >= bubbleUntil) bubble.IsOpen = false;
            TickFileReminders();
            if (deletionWatcher != null) deletionWatcher.RefreshPositions();
            UpdatePanel();
            if (tray != null) tray.Text = "小轨 · " + (session.Kind == SessionKind.None ? "在这里陪你" : (session.IsPaused ? "已暂停 " : session.Kind == SessionKind.Focus ? "专注 " : "休息 ") + FormatTime(session.Remaining(DateTime.UtcNow)));
            UpdateGaze();
            bool menuOpen = sprite.ContextMenu.IsOpen || (tray != null && tray.ContextMenuStrip.Visible);
            if (settings.Explore && !settings.Quiet && session.Kind == SessionKind.None && !moving && deletionScene == null && !down && !once && !menuOpen && !FileDragActive && !recycling && DateTime.UtcNow >= nextPatrol) BeginPatrol();
            UpdateAmbient();
        }
        private void UpdateAmbient()
        {
            var now = DateTime.UtcNow;
            if (settings.Quiet || session.Kind != SessionKind.None || moving || deletionScene != null || down || once || FileDragActive || recycling || sprite.ContextMenu.IsOpen || (tray != null && tray.ContextMenuStrip.Visible)) return;
            if (now >= nextAmbient)
            {
                nextAmbient = now.AddSeconds(25 + random.Next(25));
                PlayRow(random.Next(3) == 0 ? 4 : 3, true);
            }
            if (now >= nextSpeech && !bubble.IsOpen)
            {
                var pool = now - lastMeal > TimeSpan.FromMinutes(10) && random.Next(2) == 0 ? dialogue.Hungry : dialogue.Idle;
                SayAutomatic(pool, now);
            }
        }
        private void SayAutomatic(DialoguePool pool, DateTime now)
        {
            nextSpeech = now.AddSeconds(65 + random.Next(55));
            Say(pool.Next(random));
        }
        private void UpdateGaze()
        {
            if (rowIndex != 0 || once || down || moving || session.Kind != SessionKind.None) { gaze = false; return; }
            Vector direction = CursorPosition() - new Point(Left + Width / 2, Top + Height * .35);
            bool shouldLook = direction.Length > 35 && direction.Length < 450;
            if (shouldLook)
            {
                double degrees = (Math.Atan2(direction.X, -direction.Y) * 180 / Math.PI + 360) % 360;
                int index = ((int)Math.Round(degrees / 22.5)) % 16;
                gaze = true; SetFrame(rows[9 + index / 8][index % 8]);
            }
            else if (gaze) { gaze = false; SetFrame(playing[frameIndex]); }
        }
        private static string FormatTime(TimeSpan duration)
        {
            int seconds = Math.Max(0, (int)Math.Ceiling(duration.TotalSeconds));
            return (seconds / 60).ToString("00") + ":" + (seconds % 60).ToString("00");
        }

        private void RefreshIcons()
        {
            if (refreshingIcons || closing) return;
            refreshingIcons = true; nextIconRefresh = DateTime.UtcNow.AddSeconds(10);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Rect> targets;
                try { targets = IconLocator.GetTargets(); } catch { targets = new List<Rect>(); }
                if (closing || Dispatcher.HasShutdownStarted) return;
                try { Dispatcher.BeginInvoke(new Action(delegate { iconTargets = targets ?? new List<Rect>(); refreshingIcons = false; })); }
                catch (InvalidOperationException) { /* Dispatcher is shutting down. */ }
            });
        }
        private void BeginPatrol()
        {
            nextPatrol = DateTime.UtcNow.AddSeconds(12 + random.Next(8));
            if (DateTime.UtcNow >= nextIconRefresh) RefreshIcons();
            Rect area;
            Point target;
            var areas = WorkAreas();
            var reachable = iconTargets.Where(bounds =>
            {
                var point = DeviceToDip(new Point(bounds.X + bounds.Width / 2, bounds.Y));
                return areas.Any(work => point.X >= work.Left + Width / 2 && point.X <= work.Right - Width / 2 && point.Y - 202 * settings.Scale + 7 >= work.Top && point.Y <= work.Bottom);
            }).ToList();
            headingToIcon = reachable.Count > 0 && DesktopIsForeground();
            if (headingToIcon)
            {
                var physical = reachable[random.Next(reachable.Count)];
                var point = DeviceToDip(new Point(physical.X + physical.Width / 2, physical.Y));
                area = WorkArea(point); target = new Point(point.X - Width / 2, point.Y - 202 * settings.Scale + 7);
            }
            else
            {
                area = WorkArea(new Point(Left + Width / 2, Top + Height / 2));
                int direction = Left - area.Left < 100 ? 1 : area.Right - Left - Width < 100 ? -1 : random.Next(2) == 0 ? -1 : 1;
                target = new Point(Left + direction * (140 + random.Next(120)) * settings.Scale, area.Bottom - Height - 12);
                if (!fallbackNotified) { fallbackNotified = true; Say(iconTargets.Count > 0 ? "你忙你的，我沿边缘转一圈！" : "暂时没找到桌面图标，先沿边缘冒险！", 7); }
            }
            moveStart = new Point(Left, Top); moveEnd = Clamped(target, area);
            moving = true; moveStarted = DateTime.UtcNow; moveSeconds = 1.4 + random.NextDouble() * .6;
            PlayRow(moveEnd.X >= moveStart.X ? 1 : 2, false);
            if (!bubble.IsOpen && moveStarted >= nextSpeech && random.Next(3) == 0)
                SayAutomatic(dialogue.Departure, moveStarted);
        }
        private void MovePet(object sender, EventArgs e)
        {
            if (TickDeletionReplay()) return;
            if (!moving) return;
            if (!settings.Explore || settings.Quiet || session.Kind != SessionKind.None || down) { CancelMovement(); return; }
            double t = Math.Min(1, (DateTime.UtcNow - moveStarted).TotalSeconds / moveSeconds);
            double eased = t * t * (3 - 2 * t);
            Left = moveStart.X + (moveEnd.X - moveStart.X) * eased;
            Top = moveStart.Y + (moveEnd.Y - moveStart.Y) * eased - Math.Sin(Math.PI * t) * 45 * settings.Scale;
            Clamp();
            if (t >= 1)
            {
                moving = false; PlayBase(); SaveSettings();
                var now = DateTime.UtcNow;
                if (headingToIcon && !bubble.IsOpen && now >= nextSpeech && random.Next(2) == 0
                    && !sprite.ContextMenu.IsOpen && (tray == null || !tray.ContextMenuStrip.Visible))
                    SayAutomatic(dialogue.IconArrival, now);
            }
        }
        private void CancelMovement()
        {
            CancelDeletionReplay();
            if (moving) { moving = false; PlayBase(); }
        }
        private bool DesktopIsForeground()
        {
            IntPtr foreground = GetForegroundWindow(); uint process;
            GetWindowThreadProcessId(foreground, out process);
            if (process == processId) return true;
            var name = new StringBuilder(128); GetClassName(foreground, name, name.Capacity);
            return name.ToString() == "Progman" || name.ToString() == "WorkerW";
        }

        private void ShowPanel()
        {
            if (panel != null) { RefreshAutoStart(); panel.Show(); panel.Activate(); return; }
            panel = new Window { Title = "小轨的专注小站", Width = 390, Height = 650, MaxHeight = SystemParameters.WorkArea.Height - 24, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = true, WindowStartupLocation = WindowStartupLocation.CenterScreen, Background = Brush("#F5F2FA"), FontFamily = new FontFamily("Microsoft YaHei UI") };
            var layout = new StackPanel { Margin = new Thickness(26) };
            layout.Children.Add(new TextBlock { Text = "和小轨一起，专注一件事", FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Brush("#332442") });
            layout.Children.Add(new TextBlock { Text = "到点就休息，冒险也需要补充能量。", FontSize = 12, Foreground = Brush("#776881"), Margin = new Thickness(0, 8, 0, 18) });
            timerText = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 56, Foreground = Brush("#654495"), HorizontalAlignment = HorizontalAlignment.Center };
            statusText = new TextBlock { FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Brush("#776881"), Margin = new Thickness(0, 0, 0, 18) };
            layout.Children.Add(timerText); layout.Children.Add(statusText);
            durationChoice = new ComboBox { Height = 32, Margin = new Thickness(0, 0, 0, 12) };
            foreach (int minutes in new[] { 15, 25, 45 }) durationChoice.Items.Add(new ComboBoxItem { Content = minutes + " 分钟专注", Tag = minutes });
            durationChoice.SelectedIndex = 1; durationChoice.SelectionChanged += delegate { UpdatePanel(); };
            layout.Children.Add(durationChoice);
            var actions = new Grid(); actions.ColumnDefinitions.Add(new ColumnDefinition()); actions.ColumnDefinitions.Add(new ColumnDefinition()); actions.ColumnDefinitions.Add(new ColumnDefinition());
            startButton = PanelButton("开始", delegate { StartFocus(); });
            pauseButton = PanelButton("暂停", delegate { UpdateClock(this, EventArgs.Empty); if (session.Kind == SessionKind.None) return; if (session.IsPaused) session.Resume(DateTime.UtcNow); else session.Pause(DateTime.UtcNow); PlayBase(); UpdatePanel(); });
            stopButton = PanelButton("结束", delegate { session.Stop(); CancelMovement(); PlayBase(); UpdatePanel(); Say("这轮先到这里，准备好了再来。"); });
            var buttons = new[] { startButton, pauseButton, stopButton };
            for (int i = 0; i < buttons.Length; i++) { Grid.SetColumn(buttons[i], i); actions.Children.Add(buttons[i]); }
            layout.Children.Add(actions);
            breakButton = PanelButton("休息 5 分钟", delegate { CancelMovement(); session.StartBreak(DateTime.UtcNow, DateTime.Now); PlayBase(); UpdatePanel(); Say(dialogue.BreakStarted.Next(random)); });
            breakButton.Margin = new Thickness(0, 10, 0, 10); layout.Children.Add(breakButton);
            statisticsText = new TextBlock { FontSize = 13, Foreground = Brush("#654495"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 14) };
            layout.Children.Add(statisticsText);
            var interactions = new Grid { Margin = new Thickness(0, 2, 0, 12) };
            for (int i = 0; i < 3; i++) interactions.ColumnDefinitions.Add(new ColumnDefinition());
            string[] labels = { "喂电池", "伸出机械臂", "电池充能" };
            string[] commands = { "eat", "stretch", "charge" };
            for (int i = 0; i < labels.Length; i++)
            {
                string command = commands[i];
                var button = PanelButton(labels[i], delegate { Command(command); });
                Grid.SetColumn(button, i); interactions.Children.Add(button);
            }
            layout.Children.Add(interactions);
            exploreChoice = new CheckBox { Content = "图标探险 · 专注时自动停下", IsChecked = settings.Explore, Margin = new Thickness(3, 0, 0, 5), Foreground = Brush("#654495") };
            exploreChoice.Click += delegate { Command("explore"); };
            layout.Children.Add(exploreChoice);
            exploreStatus = new TextBlock { FontSize = 11, Foreground = Brush("#8A7D92"), Margin = new Thickness(3, 0, 0, 12) };
            layout.Children.Add(exploreStatus);
            RefreshAutoStart();
            autoStartChoice = new CheckBox { Content = "开机自启动 · 登录 Windows 时启动", IsChecked = autoStartEnabled, Margin = new Thickness(3, 0, 0, 5), Foreground = Brush("#654495") };
            autoStartChoice.Click += delegate { Command("startup"); };
            layout.Children.Add(autoStartChoice);
            layout.Children.Add(new TextBlock { Text = "仅当前账号生效；移动程序文件夹后，请重新勾选。", TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brush("#8A7D92"), Margin = new Thickness(3, 0, 0, 12) });
            layout.Children.Add(new TextBlock { Text = "关闭面板，计时仍会继续。专注时自动停止图标探险。", TextWrapping = TextWrapping.Wrap, FontSize = 11, Foreground = Brush("#8A7D92"), TextAlignment = TextAlignment.Center });
            panel.Content = new ScrollViewer { Content = layout, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            panel.Closed += delegate { panel = null; timerText = null; };
            UpdatePanel(); panel.Show(); panel.Activate();
        }
        private Button PanelButton(string text, Action action)
        {
            var button = new Button { Content = text, Height = 36, Margin = new Thickness(3, 0, 3, 0), Background = Brush("#70509A"), Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontSize = 13 };
            button.Click += delegate { action(); }; return button;
        }
        private void StartFocus()
        {
            var selected = durationChoice.SelectedItem as ComboBoxItem;
            CancelMovement(); session.StartFocus(selected == null ? 25 : (int)selected.Tag, DateTime.UtcNow, DateTime.Now);
            PlayBase(); UpdatePanel(); Say(dialogue.FocusStarted.Next(random), 6);
        }
        private void UpdatePanel()
        {
            if (panel == null || timerText == null) return;
            bool active = session.Kind != SessionKind.None;
            var selected = durationChoice.SelectedItem as ComboBoxItem;
            timerText.Text = active ? FormatTime(session.Remaining(DateTime.UtcNow)) : (selected == null ? 25 : (int)selected.Tag).ToString("00") + ":00";
            statusText.Text = !active ? "准备好了就出发" : session.IsPaused ? "已暂停 · 不必着急" : session.Kind == SessionKind.Focus ? "专注中 · 小轨在安静思考" : "休息中 · 起来活动一下";
            startButton.IsEnabled = !active; pauseButton.IsEnabled = active; stopButton.IsEnabled = active; breakButton.IsEnabled = !active;
            pauseButton.Content = session.IsPaused ? "继续" : "暂停"; durationChoice.IsEnabled = !active;
            statisticsText.Text = "今天完成 " + session.CompletedRounds + " 轮 · 专注 " + session.CompletedMinutes + " 分钟";
            if (exploreChoice != null) exploreChoice.IsChecked = settings.Explore;
            if (exploreStatus != null) exploreStatus.Text = !settings.Explore ? "打开后，桌面跳图标，其他窗口旁沿边缘跑。" : session.Kind != SessionKind.None ? "专注 / 休息计时中，探险已暂停。" : settings.Quiet ? "安静陪伴中，探险已暂停。" : refreshingIcons ? "正在寻找桌面图标…" : iconTargets.Count > 0 ? "找到 " + iconTargets.Count + " 个图标 · 遮挡时改沿边缘跑" : "未发现可用图标 · 现在沿桌面边缘探险";
        }

        private IntPtr WindowMessage(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
        {
            if (message == 0x21) { handled = true; return new IntPtr(3); } // MA_NOACTIVATE: clicking the pet does not steal typing focus.
            if (message == 0x84 && frame != null)
            {
                long packed = lparam.ToInt64();
                var local = PointFromScreen(new Point((short)(packed & 0xffff), (short)((packed >> 16) & 0xffff)));
                if (HitFileDrop(local)) return IntPtr.Zero;
                int x = (int)(local.X / settings.Scale), y = (int)(local.Y / settings.Scale);
                if (x < 0 || y < 0 || x >= frame.Image.PixelWidth || y >= frame.Image.PixelHeight || frame.Pixels[(y * frame.Image.PixelWidth + x) * 4 + 3] < 16)
                { handled = true; return new IntPtr(-1); }
            }
            return IntPtr.Zero;
        }
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    }
}
