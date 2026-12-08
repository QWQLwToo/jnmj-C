using System;
using System.Runtime.InteropServices;

namespace Jinnangdai.Shell.Helpers;

// Win32 对话框与设置 HWND 绑定，避免 WinRT Picker 在提升权限/非打包窗口中失效。
internal static class ScriptFilePicker
{
    internal static string? Pick(IntPtr owner) => Pick(owner, "锦囊妙计 · 选择 JavaScript 插件", "JavaScript 脚本 (*.js)", "*.js", "js");
    internal static string? PickBackground(IntPtr owner) => Pick(owner, "锦囊妙计 · 选择牌局背景", "图片或视频（视频不超过 300 MB）", "*.jpg;*.jpeg;*.png;*.webp;*.bmp;*.gif;*.mp4;*.webm", "");
    private static string? Pick(IntPtr owner, string title, string filterName, string pattern, string extension)
    {
        if (owner == IntPtr.Zero) throw new InvalidOperationException("设置窗口尚未就绪，请重新打开后重试。");
        var dialog = (IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7"))!)!;
        IShellItem? item = null;
        try
        {
            dialog.SetOptions(0x40 | 0x1000 | 0x800 | 0x8 | 0x02000000);
            dialog.SetFileTypes(1, new[] { new FilterSpec { Name = filterName, Pattern = pattern } });
            dialog.SetTitle(title);
            if (extension.Length > 0) dialog.SetDefaultExtension(extension);
            int result = dialog.Show(owner);
            if (result == unchecked((int)0x800704C7)) return null;
            Marshal.ThrowExceptionForHR(result);
            dialog.GetResult(out item);
            item.GetDisplayName(0x80058000, out IntPtr path); // SIGDN_FILESYSPATH
            try { return Marshal.PtrToStringUni(path); }
            finally { Marshal.FreeCoTaskMem(path); }
        }
        finally
        {
            if (item != null) Marshal.FinalReleaseComObject(item);
            Marshal.FinalReleaseComObject(dialog);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FilterSpec
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string Name;
        [MarshalAs(UnmanagedType.LPWStr)] public string Pattern;
    }
    [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileDialog
    {
        [PreserveSig] int Show(IntPtr owner);
        void SetFileTypes(uint count, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] FilterSpec[] filters);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem item);
        void SetFolder(IShellItem item);
        void GetFolder(out IShellItem item);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName(out IntPtr name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, uint placement);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
        void Close(int result);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr filter);
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
        void GetParent(out IShellItem item);
        void GetDisplayName(uint name, out IntPtr value);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }
}
