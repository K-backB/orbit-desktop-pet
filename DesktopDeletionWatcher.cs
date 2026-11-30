using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace OrbitDesktop
{
    internal sealed class DesktopDeletionWatcher : IDisposable
    {
        private const int ChangeMessage = 0x8000 + 143;
        private const int ItemDeleted = 0x0004, DirectoryRemoved = 0x0010;
        private const int ShellLevelNewDelivery = 0x0002 | 0x8000;
        private const uint FileSystemPath = 0x80058000;
        private static readonly TimeSpan MaximumPositionAge = TimeSpan.FromSeconds(8);

        private readonly HwndSource source;
        private readonly Action<string, Rect> onDeleted;
        private readonly string[] folders;
        private readonly List<uint> registrations = new List<uint>();
        private readonly Dictionary<string, Position> positions = new Dictionary<string, Position>(StringComparer.OrdinalIgnoreCase);
        private DateTime refreshAfter;
        private int revision;
        private bool refreshing, disposed;

        private struct Position
        {
            internal Rect Bounds;
            internal DateTime SampledAt;
        }

        internal DesktopDeletionWatcher(HwndSource source, Action<string, Rect> onDeleted)
        {
            this.source = source;
            this.onDeleted = onDeleted;
            folders = new[] {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            }.Where(path => !String.IsNullOrEmpty(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            try
            {
                source.AddHook(ReceiveNotification);
                foreach (string folder in folders) Register(folder);
                if (registrations.Count == 0) throw new InvalidOperationException("Windows 未能订阅桌面的文件变化。");
                RefreshPositions();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void Register(string folder)
        {
            IntPtr pidl;
            uint attributes;
            if (SHParseDisplayName(folder, IntPtr.Zero, out pidl, 0, out attributes) < 0 || pidl == IntPtr.Zero) return;
            try
            {
                var entry = new NotifyEntry { Pidl = pidl, Recursive = false };
                uint token = SHChangeNotifyRegister(source.Handle, ShellLevelNewDelivery, ItemDeleted | DirectoryRemoved, ChangeMessage, 1, ref entry);
                if (token != 0) registrations.Add(token);
            }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }

        // The caller is on the UI thread. Cross-process UI Automation stays on an MTA worker.
        internal void RefreshPositions()
        {
            DateTime sampledAt = DateTime.UtcNow;
            if (disposed || refreshing || sampledAt < refreshAfter) return;
            refreshAfter = sampledAt.AddMilliseconds(1600);
            refreshing = true;
            int sampleRevision = revision;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, Rect> matched = null;
                HashSet<string> existing = null;
                try
                {
                    var icons = IconLocator.GetNamedTargets();
                    existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string folder in folders)
                    {
                        try { existing.UnionWith(Directory.EnumerateFileSystemEntries(folder)); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    matched = MatchPositions(icons, existing, Directory.Exists);
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException || e is COMException || e is InvalidOperationException)) throw;
                }

                if (source.Dispatcher.HasShutdownStarted) return;
                source.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate
                {
                    refreshing = false;
                    if (disposed || matched == null || revision != sampleRevision) return;
                    // Retain a disappearing item briefly: Explorer can update the view before its
                    // asynchronous Shell notification arrives. Invalidate existing unmatched items.
                    foreach (string path in positions.Keys.ToArray())
                    {
                        if (sampledAt - positions[path].SampledAt > MaximumPositionAge || (existing.Contains(path) && !matched.ContainsKey(path)))
                            positions.Remove(path);
                    }
                    foreach (var pair in matched)
                        positions[pair.Key] = new Position { Bounds = pair.Value, SampledAt = sampledAt };
                }));
            });
        }

        internal static Dictionary<string, Rect> MatchPositions(IEnumerable<KeyValuePair<string, Rect>> icons, IEnumerable<string> entries, Func<string, bool> isDirectory)
        {
            var candidates = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in entries)
            {
                string name = Path.GetFileName(path);
                AddCandidate(candidates, name, path);
                if (!isDirectory(path)) AddCandidate(candidates, Path.GetFileNameWithoutExtension(name), path);
            }

            var result = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);
            var ambiguousPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var icon in icons)
            {
                HashSet<string> paths;
                if (!candidates.TryGetValue(icon.Key, out paths) || paths.Count != 1) continue;
                string path = paths.First();
                if (ambiguousPaths.Contains(path)) continue;
                if (result.ContainsKey(path))
                {
                    ambiguousPaths.Add(path);
                    result.Remove(path);
                }
                else result.Add(path, icon.Value);
            }
            return result;
        }

        private static void AddCandidate(Dictionary<string, HashSet<string>> candidates, string name, string path)
        {
            if (String.IsNullOrEmpty(name)) return;
            HashSet<string> paths;
            if (!candidates.TryGetValue(name, out paths))
                candidates.Add(name, paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            paths.Add(path);
        }

        private IntPtr ReceiveNotification(IntPtr hwnd, int message, IntPtr wparam, IntPtr lparam, ref bool handled)
        {
            if (message != ChangeMessage || disposed) return IntPtr.Zero;
            handled = true;
            IntPtr list;
            int eventId;
            IntPtr locked = SHChangeNotification_Lock(wparam, unchecked((uint)lparam.ToInt64()), out list, out eventId);
            if (locked == IntPtr.Zero) return IntPtr.Zero;
            string path = null;
            try
            {
                if ((eventId == ItemDeleted || eventId == DirectoryRemoved) && list != IntPtr.Zero)
                {
                    IntPtr pidl = Marshal.ReadIntPtr(list);
                    IntPtr name;
                    if (pidl != IntPtr.Zero && SHGetNameFromIDList(pidl, FileSystemPath, out name) >= 0 && name != IntPtr.Zero)
                    {
                        try { path = Marshal.PtrToStringUni(name); }
                        finally { Marshal.FreeCoTaskMem(name); }
                    }
                }
            }
            finally { SHChangeNotification_Unlock(locked); }
            Position position;
            if (path != null && positions.TryGetValue(path, out position))
            {
                positions.Remove(path);
                revision++;
                if (DateTime.UtcNow - position.SampledAt <= MaximumPositionAge) onDeleted(path, position.Bounds);
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (uint token in registrations) SHChangeNotifyDeregister(token);
            registrations.Clear();
            if (!source.IsDisposed) source.RemoveHook(ReceiveNotification);
            positions.Clear();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NotifyEntry
        {
            internal IntPtr Pidl;
            [MarshalAs(UnmanagedType.Bool)] internal bool Recursive;
        }

        [DllImport("shell32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int SHParseDisplayName(string path, IntPtr bindContext, out IntPtr pidl, uint requested, out uint attributes);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern uint SHChangeNotifyRegister(IntPtr hwnd, int sources, int events, int message, int count, ref NotifyEntry entries);

        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SHChangeNotifyDeregister(uint token);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern IntPtr SHChangeNotification_Lock(IntPtr change, uint process, out IntPtr items, out int eventId);

        [DllImport("shell32.dll", ExactSpelling = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SHChangeNotification_Unlock(IntPtr notification);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetNameFromIDList(IntPtr pidl, uint kind, out IntPtr name);
    }
}
