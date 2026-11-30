using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace OrbitDesktop
{
    internal sealed class RecycleResult
    {
        internal string[] RecycledPaths { get; private set; }
        internal int Recycled { get { return RecycledPaths.Length; } }
        internal int Failed { get; private set; }

        internal RecycleResult(string[] recycledPaths, int failed)
        {
            RecycledPaths = recycledPaths;
            Failed = failed;
        }
    }

    internal static class PetRecycle
    {
        private static readonly Guid BinFolderId = new Guid("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
        private static readonly Guid TransferHandler = new Guid("D5E346A1-F753-4932-B403-4574800E2498");

        internal static RecycleResult SendToBin(string[] paths, IntPtr owner)
        {
            int failed;
            string[] targets = SelectTargets(paths, out failed);
            if (targets.Length == 0) return new RecycleResult(new string[0], failed);

            var recycled = new List<string>();
            IShellItem bin = null;
            try
            {
                Guid folder = BinFolderId;
                Guid iid = typeof(IShellItem).GUID;
                if (SHGetKnownFolderItem(ref folder, 0, IntPtr.Zero, ref iid, out bin) < 0 || bin == null)
                    return new RecycleResult(new string[0], failed + targets.Length);
                foreach (string path in targets)
                {
                    try
                    {
                        if (RecycleOne(path, bin)) recycled.Add(path);
                        else failed++;
                    }
                    catch (COMException) { failed++; }
                    catch (InvalidCastException) { failed++; }
                }
            }
            finally { Release(bin); }
            return new RecycleResult(recycled.ToArray(), failed);
        }

        internal static void Open()
        {
            Process.Start(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true });
        }

        internal static string[] SelectTargets(string[] paths, out int failed)
        {
            failed = 0;
            var candidates = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string input in paths ?? new string[0])
            {
                string path = NormalizeLocalPath(input);
                if (!seen.Add(path ?? input)) continue;
                if (path == null || (!File.Exists(path) && !Directory.Exists(path))) failed++;
                else candidates.Add(path);
            }

            var parentFolders = new HashSet<string>(candidates.Where(Directory.Exists), StringComparer.OrdinalIgnoreCase);
            return candidates.Where(path => !CoveredBySelectedFolder(path, parentFolders)).ToArray();
        }

        private static bool CoveredBySelectedFolder(string path, HashSet<string> folders)
        {
            for (string parent = Path.GetDirectoryName(path); !String.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                if (folders.Contains(parent)) return true;
            return false;
        }

        private static string NormalizeLocalPath(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return null;
            string path = value.Replace('/', '\\');
            if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 || path.IndexOfAny(new[] { '*', '?' }) >= 0) return null;
            try
            {
                path = Path.GetFullPath(path).TrimEnd('\\');
                if (path.Length < 4 || new DriveInfo(path.Substring(0, 3)).DriveType != DriveType.Fixed) return null;
                // Leave the recycle store itself and paths routed through mounted/junction folders alone.
                if (path.Substring(3).Split('\\').Any(part => part.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase))) return null;
                for (string parent = Path.GetDirectoryName(path); !String.IsNullOrEmpty(parent); parent = Path.GetDirectoryName(parent))
                    if ((File.GetAttributes(parent) & FileAttributes.ReparsePoint) != 0) return null;
                return path;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (IOException) { return null; }
        }

        private static bool RecycleOne(string path, IShellItem bin)
        {
            IShellItem item = null, parent = null, newItem = null;
            object source = null;
            try
            {
                Guid iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item) < 0 || item == null) return false;
                if (item.GetParent(out parent) < 0 || parent == null) return false;
                Guid handler = TransferHandler;
                Guid transferSourceId = typeof(ITransferSource).GUID;
                if (parent.BindToHandler(IntPtr.Zero, ref handler, ref transferSourceId, out source) < 0) return false;
                var transfer = source as ITransferSource;
                // This operation targets the Recycle Bin explicitly. No delete fallback is performed.
                return transfer != null && transfer.RecycleItem(item, bin, 0, out newItem) >= 0 && newItem != null;
            }
            finally
            {
                Release(newItem);
                Release(source);
                Release(parent);
                Release(item);
            }
        }

        private static void Release(object instance)
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, out IShellItem item);

        [DllImport("shell32.dll", ExactSpelling = true)]
        private static extern int SHGetKnownFolderItem(ref Guid folder, uint flags, IntPtr token, ref Guid iid, out IShellItem item);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
            [PreserveSig] int GetParent(out IShellItem parent);
        }

        [ComImport, Guid("00ADB003-BDE9-45C6-8E29-D09F9353E108"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITransferSource
        {
            [PreserveSig] int Advise(IntPtr sink, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetProperties(IntPtr propertyChanges);
            [PreserveSig] int OpenItem(IShellItem item, uint flags, ref Guid iid, out IntPtr result);
            [PreserveSig] int MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string name, uint flags, out IShellItem result);
            [PreserveSig] int RecycleItem(IShellItem item, IShellItem destination, uint flags, out IShellItem result);
        }
    }
}
