using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace OrbitDesktop
{
    internal sealed class PetOutfit
    {
        internal static readonly PetOutfit Default = new PetOutfit("aurora", "极光青", "青绿色机身 · 深蓝面板", "#E7DDF6");
        internal static readonly PetOutfit[] All = {
            Default,
            new PetOutfit("sunset", "落日橙", "珊瑚橙机身 · 暖黄灯", "#F8DDD4"),
            new PetOutfit("orchid", "兰花紫", "柔紫色机身 · 粉紫灯", "#EDDBE7"),
            new PetOutfit("midnight", "午夜蓝", "深蓝色机身 · 浅蓝灯", "#DDE5F3")
        };

        internal readonly string Id, Name, Description, Color;
        private PetOutfit(string id, string name, string description, string color)
        {
            Id = id; Name = name; Description = description; Color = color;
        }

        internal static bool IsKnown(string id) { return All.Any(outfit => outfit.Id == id); }

        internal static string ArtworkFolder(string id)
        {
            string assets = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets");
            return id == Default.Id ? assets : Path.Combine(assets, "wardrobe", id);
        }
    }

    internal sealed partial class PetWindow
    {
        private Window wardrobe;
        private bool wardrobeChanging;

        private bool TryLoadWardrobe(string id)
        {
            if (id == PetOutfit.Default.Id) { LoadArtwork(id); return true; }
            try { LoadArtwork(id); return true; }
            catch (Exception error)
            {
                if (!(error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                    error is FileFormatException || error is NotSupportedException)) throw;
                if (rows == null) LoadArtwork(PetOutfit.Default.Id);
                return false;
            }
        }

        private void ShowWardrobe()
        {
            if (wardrobe != null) { wardrobe.Activate(); return; }
            wardrobe = MakeWardrobeWindow();
            wardrobe.Owner = this;
            wardrobe.Closed += delegate { wardrobe = null; };
            wardrobe.Show();
            wardrobe.Activate();
        }

        private Window MakeWardrobeWindow()
        {
            var window = new Window
            {
                Title = "小轨的衣柜", Width = 462, SizeToContent = SizeToContent.Height,
                MaxHeight = SystemParameters.WorkArea.Height - 20, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterScreen, ShowInTaskbar = false,
                Background = Brush("#F6F1FA"), FontFamily = new FontFamily("Microsoft YaHei UI")
            };
            var layout = new StackPanel { Margin = new Thickness(18, 14, 18, 18) };
            layout.Children.Add(new TextBlock { Text = "小轨的衣柜", FontSize = 23, FontWeight = FontWeights.Bold, Foreground = Brush("#342447") });
            var current = new TextBlock { FontSize = 13, Margin = new Thickness(0, 4, 0, 9), Foreground = Brush("#685278") };
            layout.Children.Add(current);
            var grid = new UniformGrid { Columns = 2 };
            layout.Children.Add(grid);

            Action updateSelection = delegate
            {
                foreach (Button button in grid.Children)
                {
                    var outfit = (PetOutfit)button.Tag;
                    bool selected = outfit.Id == settings.Outfit;
                    button.BorderBrush = Brush(selected ? "#7650A8" : "#DFD4E8");
                    button.Background = Brush(selected ? "#EFDEF9" : "#FFFFFF");
                    System.Windows.Automation.AutomationProperties.SetName(button, outfit.Name + (selected ? "，当前造型" : ""));
                    if (selected) current.Text = "当前造型 · " + outfit.Name;
                }
            };

            foreach (var outfit in PetOutfit.All)
            {
                var style = outfit;
                var card = new Button { Tag = style, Margin = new Thickness(4), Padding = new Thickness(7), BorderThickness = new Thickness(2), HorizontalContentAlignment = HorizontalAlignment.Stretch, Cursor = System.Windows.Input.Cursors.Hand };
                var content = new StackPanel();
                var art = new Border { Background = Brush(style.Color), CornerRadius = new CornerRadius(9), Height = 122, Margin = new Thickness(0, 0, 0, 7) };
                art.Child = new Image { Source = WardrobePreview(style), Stretch = Stretch.Uniform, Margin = new Thickness(2, 0, 2, 3) };
                content.Children.Add(art);
                content.Children.Add(new TextBlock { Text = style.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Brush("#342447"), TextAlignment = TextAlignment.Center });
                content.Children.Add(new TextBlock { Text = style.Description, FontSize = 11, Foreground = Brush("#685278"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 3, 0, 2) });
                card.Content = content;
                card.Click += async delegate
                {
                    if (style.Id == settings.Outfit || wardrobeChanging) return;
                    current.Text = "帘子拉上啦，换件衣服！";
                    bool changed = await ChangeOutfit(style.Id);
                    if (changed) updateSelection();
                    else if (!closing) current.Text = "这套衣服的素材缺了一部分。";
                };
                grid.Children.Add(card);
            }
            updateSelection();
            window.Content = new ScrollViewer { Content = layout, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            return window;
        }

        private async Task<bool> ChangeOutfit(string id)
        {
            wardrobeChanging = true;
            double scale = settings.Scale;
            double halfWidth = 76 * scale;
            var curtain = new Grid
            {
                Width = 2 * halfWidth, Height = 179 * scale, VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 4 * scale), ClipToBounds = true, IsHitTestVisible = false
            };
            var leaves = new Grid { Margin = new Thickness(0, 4 * scale, 0, 0) };
            leaves.ColumnDefinitions.Add(new ColumnDefinition());
            leaves.ColumnDefinitions.Add(new ColumnDefinition());
            var shift = new TranslateTransform();
            leaves.RenderTransform = shift;
            var left = new TranslateTransform(-halfWidth, 0);
            var right = new TranslateTransform(halfWidth, 0);
            leaves.Children.Add(CurtainLeaf(left, scale));
            var rightLeaf = CurtainLeaf(right, scale);
            Grid.SetColumn(rightLeaf, 1);
            leaves.Children.Add(rightLeaf);
            curtain.Children.Add(leaves);
            curtain.Children.Add(new Border
            {
                Height = 7 * scale, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(4 * scale),
                Background = Brush("#F5CD78"), BorderBrush = Brush("#A66A3E"), BorderThickness = new Thickness(scale)
            });
            if (FileDragActive) SetFileDrag(false);
            bubble.IsOpen = false;
            fileSurface.Children.Add(curtain);
            try
            {
                SlideCurtain(left, 0, 220);
                SlideCurtain(right, 0, 220);
                await Task.Delay(240);
                if (closing) return false;
                sprite.Opacity = 0;
                var rustle = new DoubleAnimationUsingKeyFrames();
                rustle.KeyFrames.Add(new EasingDoubleKeyFrame(-3.4 * scale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(65))));
                rustle.KeyFrames.Add(new EasingDoubleKeyFrame(3.4 * scale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
                rustle.KeyFrames.Add(new EasingDoubleKeyFrame(-1.8 * scale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(215))));
                rustle.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(290))));
                shift.BeginAnimation(TranslateTransform.XProperty, rustle);
                await Task.Delay(335);
                if (closing) return false;
                bool loaded = TryLoadWardrobe(id);
                if (loaded) { settings.Outfit = id; SaveSettings(); }
                sprite.Opacity = 1;
                SlideCurtain(left, -halfWidth, 240);
                SlideCurtain(right, halfWidth, 240);
                await Task.Delay(250);
                return loaded;
            }
            finally
            {
                sprite.Opacity = 1;
                fileSurface.Children.Remove(curtain);
                wardrobeChanging = false;
            }
        }

        private static Border CurtainLeaf(TranslateTransform slide, double scale)
        {
            var folds = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
            var shades = new[] { "#422653", "#9A648F", "#684174", "#AD789E", "#633963", "#93608E", "#4D2F5C" };
            for (int index = 0; index < shades.Length; index++)
                folds.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(shades[index]), (double)index / (shades.Length - 1)));
            return new Border
            {
                RenderTransform = slide, Background = folds, BorderBrush = Brush("#D6A262"),
                BorderThickness = new Thickness(scale, 0, scale, 3 * scale), CornerRadius = new CornerRadius(0, 0, 5 * scale, 5 * scale),
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 9 * scale, ShadowDepth = 1, Opacity = .3 }
            };
        }

        private static void SlideCurtain(TranslateTransform leaf, double to, int duration)
        {
            leaf.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(duration))
                { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        }

        private BitmapSource WardrobePreview(PetOutfit outfit)
        {
            if (settings.Outfit == outfit.Id) return rows[0][0].Image;
            string root = PetOutfit.ArtworkFolder(outfit.Id);
            if (outfit == PetOutfit.Default)
                return new CroppedBitmap(ReadBitmap(Path.Combine(root, "pet.png")), new Int32Rect(0, 0, 192, 208));
            string preview = Path.Combine(root, "preview.png");
            return File.Exists(preview) ? ReadBitmap(preview) : null;
        }
    }
}
