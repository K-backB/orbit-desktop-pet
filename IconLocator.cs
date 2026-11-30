using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;

namespace OrbitDesktop
{
    public static class IconLocator
    {
        // UI Automation returns physical screen pixels, not WPF device-independent units.
        // Call infrequently on a worker thread; do not put shell-provider calls in an animation tick.
        public static List<Rect> GetTargets()
        {
            List<Rect> targets = new List<Rect>();
            VisitTargets((item, bounds) => targets.Add(bounds));
            return targets;
        }

        internal static List<KeyValuePair<string, Rect>> GetNamedTargets()
        {
            List<KeyValuePair<string, Rect>> targets = new List<KeyValuePair<string, Rect>>();
            VisitTargets(delegate(AutomationElement item, Rect bounds)
            {
                try
                {
                    string name = item.Current.Name;
                    if (!String.IsNullOrEmpty(name)) targets.Add(new KeyValuePair<string, Rect>(name, bounds));
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
                catch (COMException) { }
            });
            return targets;
        }

        private static void VisitTargets(Action<AutomationElement, Rect> addTarget)
        {
            List<IntPtr> desktopLists = FindDesktopLists();
            foreach (IntPtr listHandle in desktopLists)
            {
                try
                {
                    AutomationElement list = AutomationElement.FromHandle(listHandle);
                    if (list == null || list.Current.IsOffscreen)
                        continue;

                    Rect desktopBounds = list.Current.BoundingRectangle;
                    AutomationElementCollection items = list.FindAll(
                        TreeScope.Children,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                    foreach (AutomationElement item in items)
                    {
                        Rect bounds = ReadBounds(item);
                        if (!bounds.IsEmpty && !desktopBounds.IsEmpty && desktopBounds.IntersectsWith(bounds))
                            addTarget(item, bounds);
                    }
                }
                catch (ElementNotAvailableException) { }
                catch (InvalidOperationException) { }
                catch (COMException) { }
            }
        }

        private static Rect ReadBounds(AutomationElement item)
        {
            try
            {
                AutomationElement.AutomationElementInformation current = item.Current;
                Rect bounds = current.BoundingRectangle;
                if (current.IsOffscreen || bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0 ||
                    Double.IsNaN(bounds.X) || Double.IsNaN(bounds.Y) ||
                    Double.IsInfinity(bounds.X) || Double.IsInfinity(bounds.Y) ||
                    Double.IsInfinity(bounds.Width) || Double.IsInfinity(bounds.Height))
                    return Rect.Empty;
                return bounds;
            }
            catch (ElementNotAvailableException) { return Rect.Empty; }
            catch (InvalidOperationException) { return Rect.Empty; }
            catch (COMException) { return Rect.Empty; }
        }

        private static List<IntPtr> FindDesktopLists()
        {
            List<IntPtr> result = new List<IntPtr>();
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                StringBuilder className = new StringBuilder(64);
                GetClassName(window, className, className.Capacity);
                string name = className.ToString();
                if (name != "Progman" && name != "WorkerW")
                    return true;

                IntPtr desktopView = IntPtr.Zero;
                while ((desktopView = FindWindowEx(window, desktopView, "SHELLDLL_DefView", null)) != IntPtr.Zero)
                {
                    IntPtr list = FindWindowEx(desktopView, IntPtr.Zero, "SysListView32", null);
                    if (list != IntPtr.Zero && IsWindowVisible(list) && !result.Contains(list))
                        result.Add(list);
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr window, StringBuilder className, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr window);
    }
}
