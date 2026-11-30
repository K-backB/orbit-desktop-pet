using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace OrbitDesktop
{
    internal sealed partial class PetWindow
    {
        private DesktopDeletionWatcher deletionWatcher;
        private DeletionScene deletionScene;

        private sealed class DeletionScene
        {
            internal Window Ghost;
            internal Border Card;
            internal FileAttack Attack;
            internal Point Start, End;
            internal DateTime Started, StrikeStarted;
            internal double TravelMs;
            internal bool Arrived, Impacted;
        }

        private void ToggleDeletionReplay()
        {
            settings.ReplayDeletion = !settings.ReplayDeletion;
            if (settings.ReplayDeletion)
            {
                RefreshDeletionWatcher();
                if (settings.ReplayDeletion) Say("删除回放开好了！等我认准桌面图标再出手。", 6);
            }
            else
            {
                CloseDeletionWatcher();
                Say("好，先收起删除回放。", 5);
            }
            SaveSettings();
        }

        private void RefreshDeletionWatcher()
        {
            if (!settings.ReplayDeletion || deletionWatcher != null) return;
            try { deletionWatcher = new DesktopDeletionWatcher(HwndSource.FromHwnd(handle), ReplayDesktopDeletion); }
            catch (InvalidOperationException)
            {
                settings.ReplayDeletion = false;
                Say("这次没能接上桌面的删除通知，稍后可以再试。", 7);
            }
        }

        private void CloseDeletionWatcher()
        {
            CancelDeletionReplay();
            if (deletionWatcher == null) return;
            deletionWatcher.Dispose();
            deletionWatcher = null;
        }

        private bool CanReplayDeletion()
        {
            if (closing || !settings.ReplayDeletion || settings.Quiet || session.Kind != SessionKind.None || down ||
                FileDragActive || recycling || DateTime.UtcNow < suppressReplayUntil || sprite.ContextMenu.IsOpen ||
                (tray != null && tray.ContextMenuStrip.Visible)) return false;
            var name = new StringBuilder(128);
            GetClassName(GetForegroundWindow(), name, name.Capacity);
            return name.ToString() == "Progman" || name.ToString() == "WorkerW";
        }

        private void ReplayDesktopDeletion(string path, Rect physicalBounds)
        {
            if (!CanReplayDeletion() || deletionScene != null || physicalBounds.IsEmpty ||
                File.Exists(path) || Directory.Exists(path)) return;
            var iconCenter = DeviceToDip(new Point(physicalBounds.Left + physicalBounds.Width / 2,
                physicalBounds.Top + Math.Min(physicalBounds.Width, physicalBounds.Height) / 2));
            Rect area = WorkArea(iconCenter);
            if (!area.Contains(iconCenter)) return;
            CancelMovement();
            click.Stop();
            bubble.IsOpen = false;
            var attack = NextFileAttack();
            var end = Clamped(new Point(iconCenter.X - attack.ContactX * settings.Scale,
                iconCenter.Y - attack.ContactY * settings.Scale), area);
            var label = DroppedFileName(path);
            var card = MakeDeletionGhost(label);
            var ghost = new Window
            {
                Owner = this, WindowStyle = WindowStyle.None, AllowsTransparency = true, ShowInTaskbar = false,
                ShowActivated = false, Topmost = true, Focusable = false, ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Transparent, Width = 104, Height = 46, Content = card,
                Left = Math.Max(area.Left, Math.Min(area.Right - 104, iconCenter.X - 52)),
                Top = Math.Max(area.Top, Math.Min(area.Bottom - 46, iconCenter.Y - 15))
            };
            ghost.SourceInitialized += delegate
            {
                IntPtr window = new WindowInteropHelper(ghost).Handle;
                const int extendedStyle = -20, clickThrough = 0x20, noActivate = 0x08000000;
                SetWindowLong(window, extendedStyle, GetWindowLong(window, extendedStyle) | clickThrough | noActivate);
            };
            var start = new Point(Left, Top);
            deletionScene = new DeletionScene
            {
                Ghost = ghost, Card = card, Attack = attack, Start = start, End = end,
                Started = DateTime.UtcNow, TravelMs = Math.Max(220, Math.Min(1400, (end - start).Length * 1.8))
            };
            ghost.Show();
            PlayRow(end.X >= start.X ? 1 : 2, false);
        }

        private Border MakeDeletionGhost(string label)
        {
            var icon = GetFileTypeIcon(label);
            var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (icon != null) content.Children.Add(new Image { Source = icon, Width = 18, Height = 18 });
            content.Children.Add(new TextBlock
            {
                Text = label, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center,
                Foreground = Brushes.White, FontSize = 11, MaxWidth = 94
            });
            return new Border
            {
                Background = Brush("#BE594477"), BorderBrush = Brush("#D5BBF2"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9), Padding = new Thickness(3), Child = content, IsHitTestVisible = false
            };
        }

        private bool TickDeletionReplay()
        {
            var scene = deletionScene;
            if (scene == null) return false;
            if (!CanReplayDeletion()) { CancelDeletionReplay(); return true; }
            DateTime now = DateTime.UtcNow;
            if (!scene.Arrived)
            {
                double t = Math.Max(0, Math.Min(1, (now - scene.Started).TotalMilliseconds / scene.TravelMs));
                double eased = t * t * (3 - 2 * t);
                Left = scene.Start.X + (scene.End.X - scene.Start.X) * eased;
                Top = scene.Start.Y + (scene.End.Y - scene.Start.Y) * eased - Math.Sin(Math.PI * t) * 18 * settings.Scale;
                Clamp();
                if (t >= 1)
                {
                    scene.Arrived = true;
                    scene.StrikeStarted = now;
                    PlayExtra(scene.Attack.Animation, false);
                }
                return true;
            }

            double elapsed = (now - scene.StrikeStarted).TotalMilliseconds;
            if (!scene.Impacted && elapsed >= scene.Attack.ImpactMs)
            {
                scene.Impacted = true;
                var recoil = new TranslateTransform();
                scene.Card.RenderTransform = recoil;
                recoil.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, 24, TimeSpan.FromMilliseconds(280)));
                recoil.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(0, -scene.Attack.FlightRise, TimeSpan.FromMilliseconds(280)));
                scene.Card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(280)));
                Say(scene.Attack.Name + "！回放完成。", 3);
            }
            if (elapsed >= scene.Attack.ImpactMs + 320)
            {
                deletionScene = null;
                scene.Ghost.Close();
                nextPatrol = now.AddSeconds(8);
            }
            return true;
        }

        private void CancelDeletionReplay()
        {
            var scene = deletionScene;
            if (scene == null) return;
            deletionScene = null;
            scene.Ghost.Close();
            if (!closing) PlayBase();
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        private static extern int SetWindowLong(IntPtr window, int index, int value);
    }
}
