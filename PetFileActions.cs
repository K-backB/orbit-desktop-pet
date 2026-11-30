using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Xml;

namespace OrbitDesktop
{
    internal sealed class FileReminder
    {
        internal string Path;
        internal DateTime DueUtc;
        internal bool Notified;

        public string Label
        {
            get { return (Notified ? "已提醒  " : "待提醒  ") + DueUtc.ToLocalTime().ToString("MM-dd HH:mm") + "  " + System.IO.Path.GetFileName(Path); }
        }
    }

    internal static class FileActionData
    {
        private static readonly HashSet<string> Extensions = new HashSet<string>(
            (".pdf .doc .docx .xls .xlsx .ppt .pptx .txt .md .rtf .csv .odt .ods .odp " +
            ".png .jpg .jpeg .gif .bmp .webp .tif .tiff .heic .avif").Split(' '), StringComparer.OrdinalIgnoreCase);

        internal static string DocumentPath(string value, bool requireExists)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Length < 4 || !Char.IsLetter(value[0]) ||
                value[1] != ':' || value[2] != '\\' || value.IndexOf(':', 2) >= 0 ||
                value.IndexOfAny(new[] { '*', '?' }) >= 0) return null;
            try
            {
                string path = Path.GetFullPath(value);
                if (!Extensions.Contains(Path.GetExtension(path))) return null;
                if (!requireExists) return path;
                var drive = new DriveInfo(Path.GetPathRoot(path)).DriveType;
                if (drive != DriveType.Fixed && drive != DriveType.Removable) return null;
                if (!File.Exists(path) || (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) return null;
                for (string parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
                    if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0) return null;
                return path;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Security.SecurityException) { return null; }
        }

        internal static bool TryDueUtc(DateTime? day, string time, DateTime nowUtc, out DateTime dueUtc)
        {
            dueUtc = default(DateTime);
            DateTime clock;
            if (!day.HasValue || !DateTime.TryParseExact((time ?? "").Trim(), new[] { "HH:mm", "H:mm" },
                CultureInfo.InvariantCulture, DateTimeStyles.None, out clock)) return false;
            DateTime local = DateTime.SpecifyKind(day.Value.Date.Add(clock.TimeOfDay), DateTimeKind.Unspecified);
            if (TimeZoneInfo.Local.IsInvalidTime(local)) return false;
            dueUtc = TimeZoneInfo.ConvertTimeToUtc(local, TimeZoneInfo.Local);
            return dueUtc > nowUtc;
        }

        internal static List<FileReminder> Read(string path)
        {
            var list = new List<FileReminder>();
            if (!File.Exists(path)) return list;
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                document.Load(reader);
            if (document.DocumentElement == null || document.DocumentElement.Name != "FileReminders") throw new XmlException("FileReminders");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (XmlElement item in document.DocumentElement.SelectNodes("Reminder"))
            {
                string file = DocumentPath(item.GetAttribute("Path"), false);
                DateTime time;
                bool notified;
                if (file == null || !DateTime.TryParseExact(item.GetAttribute("DueUtc"), "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out time) || time.Kind != DateTimeKind.Utc ||
                    !Boolean.TryParse(item.GetAttribute("Notified"), out notified) || !seen.Add(file)) continue;
                list.Add(new FileReminder { Path = file, DueUtc = time, Notified = notified });
            }
            return list;
        }

        internal static List<FileReminder> MarkDue(IEnumerable<FileReminder> reminders, DateTime nowUtc)
        {
            var due = reminders.Where(item => !item.Notified && item.DueUtc <= nowUtc).ToList();
            foreach (FileReminder item in due) item.Notified = true;
            return due;
        }

        internal static void Write(string path, IEnumerable<FileReminder> list)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string scratch = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var writer = XmlWriter.Create(scratch, new XmlWriterSettings { Indent = true }))
                {
                    writer.WriteStartElement("FileReminders");
                    foreach (FileReminder reminder in list)
                    {
                        writer.WriteStartElement("Reminder");
                        writer.WriteAttributeString("Path", reminder.Path);
                        writer.WriteAttributeString("DueUtc", reminder.DueUtc.ToString("O", CultureInfo.InvariantCulture));
                        writer.WriteAttributeString("Notified", reminder.Notified.ToString());
                        writer.WriteEndElement();
                    }
                    writer.WriteEndElement();
                }
                if (File.Exists(path)) File.Replace(scratch, path, null);
                else File.Move(scratch, path);
            }
            finally
            {
                if (File.Exists(scratch)) File.Delete(scratch);
            }
        }
    }

    internal sealed partial class PetWindow
    {
        private readonly string reminderPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "file-reminders.xml");
        private List<FileReminder> fileReminders;
        private DateTime nextFileReminder = DateTime.MaxValue;
        private bool fileReminderReadFailed;
        private Window fileReminderWindow;
        private ListBox fileReminderList;
        private Popup fileReminderPopup;
        private Popup fileHandoff;
        private DateTime fileReminderPopupUntil;

        private string OneDroppedDocument(string[] paths)
        {
            if (paths == null || paths.Length != 1)
            {
                Say("一次交给我一份文件吧！", 5);
                return null;
            }
            string path = FileActionData.DocumentPath(paths[0], true);
            if (path == null) Say("请给我一份能访问的本地文档或图片。", 6);
            return path;
        }

        private void OpenDroppedFile(string[] paths)
        {
            string path = OneDroppedDocument(paths);
            if (path == null) return;
            try
            {
                using (Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true })) { }
                CancelMovement();
                click.Stop();
                PlayRow(8, true);
                ShowFileHandoff(path);
                Say("拿好了，给你打开！", 5);
            }
            catch (Win32Exception) { Say("这份文件没打开，请检查 Windows 的默认应用。", 7); }
            catch (InvalidOperationException) { Say("这份文件没打开，请检查 Windows 的默认应用。", 7); }
            catch (System.Security.SecurityException) { Say("Windows 拒绝打开这份文件。", 7); }
        }

        private void ShowFileHandoff(string path)
        {
            if (fileHandoff != null) fileHandoff.IsOpen = false;
            var icon = GetFileTypeIcon(Path.GetFileName(path));
            var scale = new ScaleTransform(0.6, 0.6);
            var card = new Border
            {
                Width = 40, Height = 38, Background = Brush("#FAF7FC"), BorderBrush = Brush("#C6B2E4"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                RenderTransform = scale, RenderTransformOrigin = new Point(0.5, 0.5),
                Child = icon != null ? (UIElement)new Image { Source = icon, Width = 23, Height = 23 }
                    : new TextBlock { Text = "文件", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var preview = new Popup
            {
                Child = card, PlacementTarget = sprite, Placement = PlacementMode.Center,
                HorizontalOffset = 37 * settings.Scale, VerticalOffset = -9 * settings.Scale,
                AllowsTransparency = true, StaysOpen = true, IsHitTestVisible = false
            };
            fileHandoff = preview;
            preview.IsOpen = true;
            var grow = new DoubleAnimation(0.6, 1.18, TimeSpan.FromMilliseconds(270)) { BeginTime = TimeSpan.FromMilliseconds(470) };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160)) { BeginTime = TimeSpan.FromMilliseconds(840) };
            fade.Completed += delegate { preview.IsOpen = false; if (fileHandoff == preview) fileHandoff = null; };
            card.BeginAnimation(OpacityProperty, fade);
        }

        private void ScheduleDroppedFile(string[] paths)
        {
            string path = OneDroppedDocument(paths);
            if (path == null || !LoadFileReminders()) return;
            CancelMovement();
            click.Stop();
            FileReminder existing = fileReminders.Find(item => String.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase));
            DateTime initial = existing != null && !existing.Notified && existing.DueUtc > DateTime.UtcNow
                ? existing.DueUtc.ToLocalTime() : DateTime.Now.AddMinutes(30);
            var layout = new StackPanel { Margin = new Thickness(20) };
            layout.Children.Add(new TextBlock { Text = Path.GetFileName(path), TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10) });
            var day = new DatePicker { DisplayDateStart = DateTime.Today, SelectedDate = initial.Date };
            day.DateValidationError += delegate(object sender, DatePickerDateValidationErrorEventArgs e) { e.ThrowException = false; };
            layout.Children.Add(day);
            layout.Children.Add(new TextBlock { Text = "时间（24 小时制 HH:mm）", Margin = new Thickness(0, 10, 0, 4) });
            var time = new TextBox { Text = initial.ToString("HH:mm", CultureInfo.InvariantCulture) };
            layout.Children.Add(time);
            var error = new TextBlock { Foreground = Brush("#8A344B"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
            layout.Children.Add(error);

            var dialog = new Window
            {
                Title = "小轨 · 稍后看", Owner = this, ShowInTaskbar = false, Topmost = Topmost,
                Width = 323, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = layout, Background = Brush("#FAF7FC")
            };
            DateTime dueUtc = default(DateTime);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(new Button { Content = "取消", IsCancel = true, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) });
            var save = new Button { Content = "到时提醒我", IsDefault = true, Padding = new Thickness(12, 5, 12, 5), Background = Brush("#5F4387"), Foreground = Brushes.White };
            save.Click += delegate
            {
                DateTime selectedDate;
                if (!DateTime.TryParse(day.Text, day.Language.GetSpecificCulture(), DateTimeStyles.None, out selectedDate) ||
                    !FileActionData.TryDueUtc(selectedDate, time.Text, DateTime.UtcNow, out dueUtc))
                {
                    error.Text = "请选择将来的日期，并输入 HH:mm 格式的时间。";
                    return;
                }
                dialog.DialogResult = true;
            };
            buttons.Children.Add(save);
            layout.Children.Add(buttons);
            if (dialog.ShowDialog() != true || closing) return;

            var updated = fileReminders.Where(item => item != existing).ToList();
            updated.Add(new FileReminder { Path = path, DueUtc = dueUtc });
            if (!SaveFileReminders(updated)) return;
            PlayRow(8, true);
            Say("记进航海本了！我会在 " + dueUtc.ToLocalTime().ToString("MM-dd HH:mm") + " 提醒你。", 7);
        }

        private bool LoadFileReminders()
        {
            if (fileReminders != null) return true;
            if (fileReminderReadFailed) return false;
            try { fileReminders = FileActionData.Read(reminderPath); }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is XmlException || error is System.Security.SecurityException)) throw;
                fileReminderReadFailed = true;
                Say("没能读取文件提醒，原有的记录还在。", 8);
                return false;
            }
            UpdateFileReminderList();
            return true;
        }

        private bool SaveFileReminders(List<FileReminder> updated)
        {
            try { FileActionData.Write(reminderPath, updated); }
            catch (Exception error)
            {
                if (!(error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException)) throw;
                Say("这次没能保存文件提醒，请检查程序文件夹能否写入。", 8);
                return false;
            }
            fileReminders = updated;
            UpdateFileReminderList();
            return true;
        }

        private void UpdateFileReminderList()
        {
            nextFileReminder = fileReminders.Where(item => !item.Notified).Select(item => item.DueUtc).DefaultIfEmpty(DateTime.MaxValue).Min();
            if (fileReminderList == null) return;
            var selected = fileReminderList.SelectedItem;
            fileReminderList.ItemsSource = fileReminders.OrderBy(item => item.Notified).ThenBy(item => item.DueUtc).ToArray();
            fileReminderList.SelectedItem = selected;
        }

        private void TickFileReminders()
        {
            if (closing) return;
            DateTime now = DateTime.UtcNow;
            if (fileReminderPopup != null && fileReminderPopup.IsOpen && now >= fileReminderPopupUntil) fileReminderPopup.IsOpen = false;
            if (!LoadFileReminders() || now < nextFileReminder) return;
            var due = FileActionData.MarkDue(fileReminders, now);
            if (due.Count == 0) return;
            // Mark each due reminder once in memory even if the settings directory is read-only.
            if (!SaveFileReminders(fileReminders)) UpdateFileReminderList();
            string text = due.Count == 1 ? "到点啦！该看看「" + Path.GetFileName(due[0].Path) + "」了。" : "到点啦！有 " + due.Count + " 份文件等你看。";
            ShowFileReminderNotice(text, due.Count == 1 ? due[0].Path : null, now);
        }

        private void ShowFileReminderNotice(string text, string singlePath, DateTime now)
        {
            if (fileReminderPopup == null)
                fileReminderPopup = new Popup { PlacementTarget = sprite, Placement = PlacementMode.Top, VerticalOffset = -42, AllowsTransparency = true, StaysOpen = true, Focusable = false };
            var button = new Button
            {
                Content = new TextBlock { Text = text + "\n查看文件提醒", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White },
                MaxWidth = 265, Padding = new Thickness(12, 8, 12, 8), Background = Brush("#5F4387"), Focusable = false
            };
            button.Click += delegate { fileReminderPopup.IsOpen = false; OpenFileReminders(); };
            fileReminderPopup.Child = button;
            fileReminderPopupUntil = now.AddSeconds(12);
            fileReminderPopup.IsOpen = true;
            if (!settings.Quiet && !moving && !once && !down && !FileDragActive && !recycling && deletionScene == null && session.Kind == SessionKind.None)
            {
                PlayRow(3, true);
                if (singlePath != null) ShowFileHandoff(singlePath);
            }
        }

        private void OpenFileReminders()
        {
            if (!LoadFileReminders()) { Say("没能读取文件提醒，原有的记录还在。", 8); return; }
            if (fileReminderWindow != null)
            {
                if (fileReminderWindow.WindowState == WindowState.Minimized) fileReminderWindow.WindowState = WindowState.Normal;
                fileReminderWindow.Activate();
                return;
            }
            var layout = new DockPanel { Margin = new Thickness(14) };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            var open = new Button { Content = "打开所选文件", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
            var remove = new Button { Content = "移除提醒", Padding = new Thickness(9, 4, 9, 4), IsEnabled = false };
            buttons.Children.Add(open);
            buttons.Children.Add(remove);
            layout.Children.Add(buttons);
            fileReminderList = new ListBox { DisplayMemberPath = "Label" };
            fileReminderList.SelectionChanged += delegate { open.IsEnabled = remove.IsEnabled = fileReminderList.SelectedItem is FileReminder; };
            open.Click += delegate { var item = fileReminderList.SelectedItem as FileReminder; if (item != null) OpenDroppedFile(new[] { item.Path }); };
            remove.Click += delegate { var item = fileReminderList.SelectedItem as FileReminder; if (item != null) SaveFileReminders(fileReminders.Where(value => value != item).ToList()); };
            layout.Children.Add(fileReminderList);
            fileReminderWindow = new Window
            {
                Title = "小轨 · 文件提醒", Width = 390, Height = 260, MinHeight = 175, MinWidth = 300,
                Owner = this, Topmost = Topmost, ShowInTaskbar = false, Background = Brush("#FAF7FC"),
                WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = layout
            };
            fileReminderWindow.Closed += delegate { fileReminderWindow = null; fileReminderList = null; };
            UpdateFileReminderList();
            fileReminderWindow.Show();
        }

        private void CloseFileActions()
        {
            if (fileReminderPopup != null) fileReminderPopup.IsOpen = false;
            if (fileReminderWindow != null) fileReminderWindow.Close();
            if (fileHandoff != null) fileHandoff.IsOpen = false;
        }
    }
}
