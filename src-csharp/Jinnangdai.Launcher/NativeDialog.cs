using System.Runtime.InteropServices;

namespace Jinnangdai.Launcher;

internal static unsafe class NativeDialog
{
    // commctrl.h wraps TASKDIALOG_BUTTON and TASKDIALOGCONFIG in pshpack1.h.
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Button { public int Id; public char* Text; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Config
    {
        public uint Size; public nint Parent; public nint Instance; public uint Flags; public uint CommonButtons;
        public char* Title; public nint Icon; public char* Instruction; public char* Content;
        public uint ButtonCount; public Button* Buttons; public int DefaultButton;
        public uint RadioCount; public nint Radios; public int DefaultRadio;
        public nint Verification; public nint Expanded; public nint ExpandedControl; public nint CollapsedControl;
        public nint FooterIcon; public nint Footer; public nint Callback; public nint CallbackData; public uint Width;
    }
    [DllImport("comctl32.dll", ExactSpelling = true)]
    private static extern int TaskDialogIndirect(in Config config, out int button, nint radio, nint verification);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(nint owner, string text, string caption, uint type);

    internal static DependencyAction Show(DependencyPrompt prompt)
    {
        const string title = "锦囊妙计 - 运行环境提示", instruction = "请下载对应的依赖环境";
        fixed (char* titlePtr = title, instructionPtr = instruction, contentPtr = prompt.Message,
            downloadPtr = DependencyPrompt.DownloadButton, closePtr = DependencyPrompt.CloseButton)
        {
            var buttons = stackalloc Button[2];
            buttons[0] = new Button { Id = 100, Text = downloadPtr };
            buttons[1] = new Button { Id = 2, Text = closePtr };
            var config = new Config { Size = (uint)sizeof(Config), Title = titlePtr, Instruction = instructionPtr,
                Content = contentPtr, ButtonCount = 2, Buttons = buttons, DefaultButton = 100, Flags = 8, Width = 340, Icon = (nint)(-3) };
            if (TaskDialogIndirect(in config, out int button, 0, 0) >= 0)
                return button == 100 ? DependencyAction.Download : DependencyAction.Close;
        }
        return MessageBoxW(0, prompt.Message + "\n\n点击“确定”下载对应的依赖环境，点击“取消”关闭。", title, 0x41) == 1
            ? DependencyAction.Download : DependencyAction.Close;
    }

    internal static void ShowError(string message) => MessageBoxW(0, message, "锦囊妙计 - 启动提示", 0x10);
}
