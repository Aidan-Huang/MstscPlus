using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MstscPlus
{
    public class DesktopInfo
    {
        public int Index { get; private set; }
        public Guid Id { get; private set; }
        public string CustomName { get; private set; }
        public string DisplayName { get; private set; }

        public DesktopInfo(int index, Guid id, string customName, string displayName)
        {
            Index = index;
            Id = id;
            CustomName = customName ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
        }

        public override string ToString()
        {
            return DisplayName;
        }
    }

    /// <summary>
    /// Queries Windows Virtual Desktops and moves owned top-level windows using the documented
    /// IVirtualDesktopManager COM interface.
    /// </summary>
    public static class VirtualDesktopHelper
    {
        private static readonly Guid ClsidVirtualDesktopManager = new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a");

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b")]
        private interface IVirtualDesktopManager
        {
            [PreserveSig]
            int IsWindowOnCurrentVirtualDesktop(IntPtr topLevelWindow, [MarshalAs(UnmanagedType.Bool)] out bool onCurrentDesktop);

            [PreserveSig]
            int GetWindowDesktopId(IntPtr topLevelWindow, out Guid desktopId);

            [PreserveSig]
            int MoveWindowToDesktop(IntPtr topLevelWindow, [In] ref Guid desktopId);
        }

        public static List<DesktopInfo> GetDesktops(IntPtr referenceHwnd)
        {
            List<DesktopInfo> result = new List<DesktopInfo>();
            try
            {
                using (RegistryKey vdKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops"))
                {
                    if (vdKey != null)
                    {
                        byte[] rawIds = vdKey.GetValue("VirtualDesktopIDs") as byte[];
                        if (rawIds != null && rawIds.Length >= 16)
                        {
                            int count = rawIds.Length / 16;
                            for (int i = 0; i < count; i++)
                            {
                                byte[] slice = new byte[16];
                                Array.Copy(rawIds, i * 16, slice, 0, 16);
                                Guid id = new Guid(slice);
                                string customName = ReadDesktopName(vdKey, id);
                                string display = string.IsNullOrEmpty(customName)
                                    ? string.Format("桌面 {0}", i + 1)
                                    : string.Format("桌面 {0} ({1})", i + 1, customName);
                                result.Add(new DesktopInfo(i + 1, id, customName, display));
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore registry read issues and fall back below.
            }

            if (result.Count == 0)
            {
                Guid singleId = Guid.Empty;
                if (referenceHwnd != IntPtr.Zero)
                {
                    TryGetWindowDesktopId(referenceHwnd, out singleId);
                }
                result.Add(new DesktopInfo(1, singleId, string.Empty, "桌面 1 (当前唯一桌面)"));
            }

            return result;
        }

        private static string ReadDesktopName(RegistryKey vdKey, Guid id)
        {
            try
            {
                string subPath = @"Desktops\" + id.ToString("B");
                using (RegistryKey sub = vdKey.OpenSubKey(subPath))
                {
                    if (sub != null)
                    {
                        string name = sub.GetValue("Name") as string;
                        return name != null ? name.Trim() : string.Empty;
                    }
                }
            }
            catch
            {
                // Ignore missing custom name.
            }
            return string.Empty;
        }

        public static bool CanInstantiateManager()
        {
            object comObj = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(ClsidVirtualDesktopManager, false);
                if (t == null)
                {
                    return false;
                }
                comObj = Activator.CreateInstance(t);
                return (comObj as IVirtualDesktopManager) != null;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (comObj != null && Marshal.IsComObject(comObj))
                {
                    Marshal.FinalReleaseComObject(comObj);
                }
            }
        }

        public static bool TryGetWindowDesktopId(IntPtr hwnd, out Guid desktopId)
        {
            desktopId = Guid.Empty;
            if (hwnd == IntPtr.Zero)
            {
                return false;
            }

            object comObj = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(ClsidVirtualDesktopManager, false);
                if (t == null)
                {
                    return false;
                }
                comObj = Activator.CreateInstance(t);
                IVirtualDesktopManager mgr = comObj as IVirtualDesktopManager;
                if (mgr == null)
                {
                    return false;
                }
                int hr = mgr.GetWindowDesktopId(hwnd, out desktopId);
                return (hr == 0 && desktopId != Guid.Empty);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (comObj != null && Marshal.IsComObject(comObj))
                {
                    Marshal.FinalReleaseComObject(comObj);
                }
            }
        }

        public static bool MoveWindowToDesktopIndex(IntPtr hwnd, int oneBasedIndex)
        {
            if (hwnd == IntPtr.Zero || oneBasedIndex < 1)
            {
                return false;
            }

            List<DesktopInfo> desktops = GetDesktops(hwnd);
            if (oneBasedIndex > desktops.Count)
            {
                return false;
            }

            Guid targetId = desktops[oneBasedIndex - 1].Id;
            if (targetId == Guid.Empty)
            {
                return false;
            }

            object comObj = null;
            try
            {
                Type t = Type.GetTypeFromCLSID(ClsidVirtualDesktopManager, false);
                if (t == null)
                {
                    return false;
                }
                comObj = Activator.CreateInstance(t);
                IVirtualDesktopManager mgr = comObj as IVirtualDesktopManager;
                if (mgr == null)
                {
                    return false;
                }
                int hr = mgr.MoveWindowToDesktop(hwnd, ref targetId);
                return hr == 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (comObj != null && Marshal.IsComObject(comObj))
                {
                    Marshal.FinalReleaseComObject(comObj);
                }
            }
        }
    }
}
