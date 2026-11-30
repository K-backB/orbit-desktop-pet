using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace OrbitDesktop
{
    internal sealed class FileAttack
    {
        internal readonly string Animation, Name;
        internal readonly int ImpactMs, ContactX, ContactY, FlightRise;

        internal FileAttack(string animation, string name, int impactMs, int contactX, int contactY, int flightRise)
        {
            Animation = animation; Name = name; ImpactMs = impactMs;
            ContactX = contactX; ContactY = contactY; FlightRise = flightRise;
        }
    }

    internal sealed partial class PetWindow
    {
        private Border bubbleCard;
        private bool recycling;
        private Popup fileFlight;
        private DateTime suppressReplayUntil;
        private int previousFileAttack = -1;
        private static readonly FileAttack[] FileAttacks = {
            new FileAttack("kick", "侧踢", 300, 165, 136, 30),
            new FileAttack("stretch", "机械臂", 440, 172, 151, 15),
            new FileAttack("stomp", "跃起踏击", 450, 76, 190, 48)
        };
        private FileAttack NextFileAttack()
        {
            previousFileAttack = previousFileAttack < 0 ? random.Next(FileAttacks.Length) :
                (previousFileAttack + 1 + random.Next(FileAttacks.Length - 1)) % FileAttacks.Length;
            return FileAttacks[previousFileAttack];
        }

        private void InitBubble()
        {
            bubbleCard = new Border
            {
                Background = Brush("#654495"), CornerRadius = new CornerRadius(12),
                Padding = new Thickness(13), Child = bubbleText, IsHitTestVisible = false
            };
            bubbleCard.MouseLeftButtonUp += delegate
            {
                bubble.IsOpen = false;
                try { PetRecycle.Open(); }
                catch (Win32Exception) { Say("回收站窗口没能打开，可以从桌面打开它。", 6); }
                catch (InvalidOperationException) { Say("回收站窗口没能打开，可以从桌面打开它。", 6); }
            };
            bubble.Child = bubbleCard;
        }

        private void RecycleDroppedFiles(string[] paths, string fileLabel, ImageSource thumbnail)
        {
            if (closing) return;
            if (recycling) { Say("上一批还在回收，请稍等一下再拖进来。", 4); return; }
            CancelMovement();
            click.Stop();
            recycling = true;
            suppressReplayUntil = DateTime.UtcNow.AddSeconds(2);
            IntPtr owner = handle;
            if (paths.Length == 1 && thumbnail == null) thumbnail = GetFileTypeIcon(fileLabel);
            Say("交给我，我去把它送到回收站！", 4);
            var worker = new Thread(delegate()
            {
                RecycleResult result;
                try { result = PetRecycle.SendToBin(paths, owner); }
                catch (Exception)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        recycling = false;
                        suppressReplayUntil = DateTime.UtcNow.AddSeconds(2);
                        PlayRow(5, true);
                        Say("这次没能确认回收结果，请查看原位置和回收站。", 8, true);
                    }));
                    return;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    recycling = false;
                    suppressReplayUntil = DateTime.UtcNow.AddSeconds(2);
                    if (result.Recycled == 0)
                    {
                        PlayRow(5, true);
                        Say("这次踢不动，Windows 没有完成回收。", 7);
                        return;
                    }
                    var attack = NextFileAttack();
                    PlayExtra(attack.Animation);
                    ShowKickEffect(attack, result.Recycled, paths.Length == 1 ? thumbnail : null);
                    string message = result.Failed == 0 ? attack.Name + "！送进回收站 " + result.Recycled + " 项。" :
                        "回收了 " + result.Recycled + " 项，还有 " + result.Failed + " 项未回收。";
                    Say(message + "\n点这里打开回收站", 9, true);
                }));
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void ShowKickEffect(FileAttack attack, int count, ImageSource thumbnail)
        {
            CloseKickEffect();
            double s = settings.Scale;
            double contact = attack.ContactX * s;
            double fileTop = attack.ContactY * s - 11.5;
            double floor = 173 * s;
            const double fileWidth = 24;
            double binWidth = 36 * s;
            double binLeft = Width - binWidth - 2;
            double binCenter = binLeft + binWidth / 2;
            var canvas = new Canvas { Width = Width, Height = Height, IsHitTestVisible = false };
            var bin = new Border
            {
                Width = binWidth, Height = 25 * s, Background = Brush("#53416A"), CornerRadius = new CornerRadius(7),
                Child = new TextBlock { Text = "回收站", FontSize = Math.Max(9, 10 * s), Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Canvas.SetLeft(bin, binLeft);
            Canvas.SetTop(bin, floor);
            canvas.Children.Add(bin);

            UIElement picture = thumbnail != null
                ? (UIElement)new Image { Source = thumbnail, Width = 18, Height = 18, Stretch = Stretch.Uniform }
                : new TextBlock { Text = count == 1 ? "▤" : count.ToString(), FontWeight = FontWeights.SemiBold,
                    Foreground = Brush("#5F4387"), HorizontalAlignment = HorizontalAlignment.Center };
            var shift = new TranslateTransform();
            var parcel = new Border
            {
                Width = fileWidth, Height = 23, Child = picture, Background = Brushes.White,
                BorderThickness = new Thickness(1), BorderBrush = Brush("#C6B2E4"),
                CornerRadius = new CornerRadius(4), RenderTransform = shift
            };
            double fileLeft = Math.Min(binCenter - fileWidth / 2 - 10 * s, contact - fileWidth / 2);
            Canvas.SetLeft(parcel, fileLeft);
            Canvas.SetTop(parcel, fileTop);
            canvas.Children.Add(parcel);

            var visual = new Popup
            {
                PlacementTarget = sprite, Placement = PlacementMode.Relative, AllowsTransparency = true,
                StaysOpen = true, IsHitTestVisible = false, Child = canvas
            };
            fileFlight = visual;
            visual.IsOpen = true;
            var moveX = new DoubleAnimation(0, binCenter - fileWidth / 2 - fileLeft, TimeSpan.FromMilliseconds(390))
            {
                BeginTime = TimeSpan.FromMilliseconds(attack.ImpactMs), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            var moveY = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(attack.ImpactMs) };
            moveY.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            moveY.KeyFrames.Add(new EasingDoubleKeyFrame(-attack.FlightRise * s, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(135))));
            moveY.KeyFrames.Add(new EasingDoubleKeyFrame(floor - fileTop + 2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(390))));
            moveX.Completed += delegate { if (fileFlight == visual) CloseKickEffect(); };
            shift.BeginAnimation(TranslateTransform.XProperty, moveX);
            shift.BeginAnimation(TranslateTransform.YProperty, moveY);
        }

        private static ImageSource GetFileTypeIcon(string label)
        {
            const uint smallIconWithAttributes = 0x100 | 0x01 | 0x10;
            ShellFileInfo info;
            if (SHGetFileInfo(label, 0x80, out info, (uint)Marshal.SizeOf(typeof(ShellFileInfo)), smallIconWithAttributes) == IntPtr.Zero || info.Icon == IntPtr.Zero)
                return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally { DestroyIcon(info.Icon); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct ShellFileInfo
        {
            internal IntPtr Icon;
            internal int IconIndex;
            internal uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] internal string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] internal string TypeName;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string path, uint attributes, out ShellFileInfo info, uint size, uint flags);

        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr icon);

        private void CloseKickEffect()
        {
            if (fileFlight == null) return;
            fileFlight.IsOpen = false;
            fileFlight = null;
        }
    }
}
