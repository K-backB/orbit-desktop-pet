using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace OrbitDesktop
{
    internal sealed partial class PetWindow
    {
        private Grid fileSurface;
        private Grid fileTargets;
        private Border hoveredFileTarget;
        private Point dragRevealPoint;
        private bool FileDragActive { get; set; }
        private int fileDragRevision;

        private void InitFileDrop()
        {
            fileSurface = new Grid { AllowDrop = true };
            fileSurface.Children.Add(sprite);

            fileTargets = new Grid
            {
                Height = 34, MaxWidth = 180, Margin = new Thickness(3, 4, 3, 0),
                VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed
            };
            fileTargets.ColumnDefinitions.Add(new ColumnDefinition());
            fileTargets.ColumnDefinitions.Add(new ColumnDefinition());
            fileTargets.ColumnDefinitions.Add(new ColumnDefinition());
            AddFileTarget(0, "打开", "#454E78", OpenDroppedFile);
            AddFileTarget(1, "稍后看", "#634D77", ScheduleDroppedFile);
            AddFileTarget(2, "回收站", "#8A344B", paths =>
            {
                string label = paths.Length == 1 ? DroppedFileName(paths[0]) : paths.Length + " 项";
                RecycleDroppedFiles(paths, label, null);
            });
            fileSurface.Children.Add(fileTargets);

            fileSurface.PreviewDragEnter += FileDragOver;
            fileSurface.PreviewDragOver += FileDragOver;
            fileSurface.PreviewDragLeave += delegate
            {
                // Moving between child controls can leave one child and immediately enter the next.
                int revision = ++fileDragRevision;
                Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    if (revision == fileDragRevision) SetFileDrag(false);
                }));
            };
            fileSurface.PreviewDrop += FileDropped;
            Content = fileSurface;
        }

        private void AddFileTarget(int column, string label, string color, Action<string[]> onDrop)
        {
            var target = new Border
            {
                Background = Brush(color), BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(7), Margin = new Thickness(2, 2, 2, 2), Tag = onDrop,
                Child = new TextBlock
                {
                    Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(target, column);
            fileTargets.Children.Add(target);
        }

        private void SetFileDrag(bool active)
        {
            if (FileDragActive == active) return;
            FileDragActive = active;
            if (active)
            {
                CancelMovement();
                click.Stop();
                bubble.IsOpen = false;
            }
            // A faint hit surface bridges the sprite and the targets in a layered window.
            fileSurface.Background = active ? Brush("#084C3B5F") : null;
            fileTargets.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            SetHoveredFileTarget(null);
        }

        private void SetHoveredFileTarget(Border target)
        {
            if (hoveredFileTarget == target) return;
            if (hoveredFileTarget != null) hoveredFileTarget.BorderBrush = Brushes.Transparent;
            hoveredFileTarget = target;
            if (target != null) target.BorderBrush = Brushes.White;
        }

        private static bool OverFileControl(FrameworkElement control, Point position)
        {
            return control.IsVisible && new Rect(new Point(), control.RenderSize).Contains(position);
        }

        private bool HitFileDrop(Point local)
        {
            return FileDragActive && OverFileControl(fileSurface, TranslatePoint(local, fileSurface));
        }

        private Border FileTargetAt(DragEventArgs e)
        {
            foreach (Border target in fileTargets.Children)
                if (OverFileControl(target, e.GetPosition(target))) return target;
            return null;
        }

        private void FileDragOver(object sender, DragEventArgs e)
        {
            ++fileDragRevision;
            bool valid = (e.AllowedEffects & DragDropEffects.Copy) != 0 && (FileDragActive || HasFiles(e.Data));
            if (valid && !FileDragActive) dragRevealPoint = e.GetPosition(fileSurface);
            SetFileDrag(valid);
            // A target appearing under a stationary cursor must not arm an action.
            var target = valid && (e.GetPosition(fileSurface) - dragRevealPoint).Length >= 3 ? FileTargetAt(e) : null;
            SetHoveredFileTarget(target);
            e.Effects = target != null ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private static bool HasFiles(IDataObject data)
        {
            try { return data.GetDataPresent(DataFormats.FileDrop, false); }
            catch (ExternalException) { return false; }
        }

        private void FileDropped(object sender, DragEventArgs e)
        {
            ++fileDragRevision;
            bool copyAllowed = (e.AllowedEffects & DragDropEffects.Copy) != 0;
            var target = copyAllowed && FileDragActive ? FileTargetAt(e) : null;
            var action = target != null && target == hoveredFileTarget ? (Action<string[]>)target.Tag : null;
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            SetFileDrag(false);
            if (action == null) return;

            string[] paths;
            try { paths = e.Data.GetData(DataFormats.FileDrop, false) as string[]; }
            catch (ExternalException) { return; }
            if (paths == null || paths.Length == 0) return;

            // The drop source must never perform a move. The pet handles the chosen action later.
            e.Effects = DragDropEffects.Copy;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
            {
                if (!closing) action(paths);
            }));
        }

        private static string DroppedFileName(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return "文件";
            path = path.TrimEnd('\\', '/');
            int separator = path.LastIndexOfAny(new[] { '\\', '/' });
            return path.Substring(separator + 1);
        }
    }
}
