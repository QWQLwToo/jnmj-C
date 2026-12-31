param([ValidateSet('prepare','menu-open','menu-escape','capture','measure','system-menu')][string]$Mode,[int]$ClientPid,[double]$X,[double]$Y,[double]$Scale,[string]$Target,[string]$Other)
$ErrorActionPreference='Stop'
Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
public static class NativeFeedbackProbe {
 [StructLayout(LayoutKind.Sequential)] struct Point { public int X,Y; }
 [StructLayout(LayoutKind.Sequential)] struct Input { public uint Type; public Union Data; }
 [StructLayout(LayoutKind.Explicit)] struct Union { [FieldOffset(0)] public Mouse Mouse; [FieldOffset(0)] public Keyboard Keyboard; }
 [StructLayout(LayoutKind.Sequential)] struct Keyboard { public ushort Virtual,Scan; public uint Flags,Time; public UIntPtr Extra; }
 [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
 [StructLayout(LayoutKind.Sequential)] struct GuiInfo {public uint Size,Flags;public IntPtr Active,Focus,Capture,MenuOwner,MoveSize,Caret;public Rect CaretRect;}
 [StructLayout(LayoutKind.Sequential)] struct Mouse { public int X,Y; public uint Data,Flags,Time; public UIntPtr Extra; }
 [StructLayout(LayoutKind.Sequential)] struct Header { public uint Size; public int Width,Height; public ushort Planes,Bits; public uint Compression,Image; public int XPels,YPels; public uint Used,Important; }
 [StructLayout(LayoutKind.Sequential)] struct Info { public Header Header; public uint Color; }
 [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
 [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref Info info,uint usage,out IntPtr bits,IntPtr section,uint offset);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr o);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint flags);
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref Point p);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
 [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action,uint param,out Rect rect,uint flags);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool attach);
 [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
 [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
 [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h,uint f);
 [DllImport("user32.dll")] static extern uint SendInput(uint n,Input[] input,int size);
 [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint id,ref GuiInfo info);
 [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h,uint message,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
 static Input Key(ushort key,bool up){return new Input{Type=1,Data=new Union{Keyboard=new Keyboard{Virtual=key,Flags=up?2u:0u}}};}
 static void FocusTarget(IntPtr h){
  uint ignored,current=GetCurrentThreadId(),front=GetWindowThreadProcessId(GetForegroundWindow(),out ignored),target=GetWindowThreadProcessId(h,out ignored);
  bool a=front!=current&&AttachThreadInput(current,front,true),b=target!=current&&target!=front&&AttachThreadInput(current,target,true);
  try{BringWindowToTop(h);SetForegroundWindow(h);}finally{if(b)AttachThreadInput(current,target,false);if(a)AttachThreadInput(current,front,false);}
 }
 public static string Run(string mode,int pid,double x,double y,double scale,string target64,string other64) {
  SetThreadDpiAwarenessContext(new IntPtr(-4));
  var proc=Process.GetProcessById(pid); IntPtr h=proc.MainWindowHandle;
  if(h==IntPtr.Zero)throw new Exception("No main HWND");
  if(mode=="prepare"){
   Rect area,bounds;if(!SystemParametersInfo(0x30,0,out area,0))throw new Exception("No primary work area");
   int width=Math.Min(1900,area.Right-area.Left-40),height=Math.Min(1000,area.Bottom-area.Top-40);
   if(!SetWindowPos(h,IntPtr.Zero,area.Left+20,area.Top+20,width,height,0x40))throw new Exception("Test HWND positioning failed");
   FocusTarget(h);Thread.Sleep(500);GetWindowRect(h,out bounds);
   return "{\"hwnd\":"+h.ToInt64()+",\"left\":"+bounds.Left+",\"top\":"+bounds.Top+",\"width\":"+(bounds.Right-bounds.Left)+",\"height\":"+(bounds.Bottom-bounds.Top)+",\"workWidth\":"+(area.Right-area.Left)+",\"workHeight\":"+(area.Bottom-area.Top)+"}";
  }
  FocusTarget(h); Thread.Sleep(150);
  if(mode=="menu-open"||mode=="menu-escape"){
   if(GetForegroundWindow()!=h)throw new Exception("Menu focus refused");
   if(mode=="menu-open")SendInput(4,new[]{Key(0x12,false),Key(0x20,false),Key(0x20,true),Key(0x12,true)},Marshal.SizeOf(typeof(Input)));
   else {SendInput(1,new[]{Key(0x1b,false)},Marshal.SizeOf(typeof(Input)));Thread.Sleep(80);SendInput(1,new[]{Key(0x1b,true)},Marshal.SizeOf(typeof(Input)));}
   Thread.Sleep(500);var state=new GuiInfo{Size=(uint)Marshal.SizeOf(typeof(GuiInfo))};GetGUIThreadInfo(0,ref state);
   return "{\"mode\":\""+mode+"\",\"flags\":"+state.Flags+",\"menuOwner\":"+state.MenuOwner.ToInt64()+",\"hwnd\":"+h.ToInt64()+"}";
  }
  if(mode=="system-menu"){
   if(GetForegroundWindow()!=h)throw new Exception("System menu focus refused");
   var keys=new[]{Key(0x12,false),Key(0x20,false),Key(0x20,true),Key(0x12,true)};
   if(SendInput(4,keys,Marshal.SizeOf(typeof(Input)))!=4)throw new Exception("System menu input refused");
   Thread.Sleep(200);var gui=new GuiInfo{Size=(uint)Marshal.SizeOf(typeof(GuiInfo))};
   bool read=GetGUIThreadInfo(0,ref gui),shown=read&&(gui.Flags&4)!=0;
   uint down=SendInput(1,new[]{Key(0x1b,false)},Marshal.SizeOf(typeof(Input)));Thread.Sleep(50);
   uint up=SendInput(1,new[]{Key(0x1b,true)},Marshal.SizeOf(typeof(Input)));
   var after=new GuiInfo{Size=(uint)Marshal.SizeOf(typeof(GuiInfo))};bool closed=false;var wait=Stopwatch.StartNew();
   while(wait.ElapsedMilliseconds<2000){Thread.Sleep(20);after.Size=(uint)Marshal.SizeOf(typeof(GuiInfo));if(GetGUIThreadInfo(0,ref after)&&(after.Flags&4)==0){closed=true;break;}}
   uint firstAfterFlags=after.Flags;bool finallyClosed=closed;int extraEscapes=0;
   while(!finallyClosed&&extraEscapes<2){extraEscapes++;SendInput(1,new[]{Key(0x1b,false)},Marshal.SizeOf(typeof(Input)));Thread.Sleep(50);SendInput(1,new[]{Key(0x1b,true)},Marshal.SizeOf(typeof(Input)));Thread.Sleep(250);after.Size=(uint)Marshal.SizeOf(typeof(GuiInfo));finallyClosed=GetGUIThreadInfo(0,ref after)&&(after.Flags&4)==0;}
   bool cancelMode=false;if(!finallyClosed){IntPtr ignored;SendMessageTimeout(h,0x1f,IntPtr.Zero,IntPtr.Zero,2,1000,out ignored);Thread.Sleep(250);after.Size=(uint)Marshal.SizeOf(typeof(GuiInfo));cancelMode=GetGUIThreadInfo(0,ref after)&&(after.Flags&4)==0;}
   return "{\"shown\":"+(shown?"true":"false")+",\"closedByEscape\":"+(closed?"true":"false")+",\"flags\":"+gui.Flags+",\"afterFlags\":"+firstAfterFlags+",\"escapeDownAccepted\":"+down+",\"escapeUpAccepted\":"+up+",\"extraEscapes\":"+extraEscapes+",\"closedAfterExtraEscape\":"+(finallyClosed?"true":"false")+",\"cancelModeCleanup\":"+(cancelMode?"true":"false")+",\"menuOwner\":"+gui.MenuOwner.ToInt64()+",\"hwnd\":"+h.ToInt64()+"}";
  }
  var point=new Point {X=(int)Math.Round(x*scale),Y=(int)Math.Round(y*scale)};
  ClientToScreen(h,ref point); Point saved; GetCursorPos(out saved);
  SetCursorPos(point.X,point.Y); Thread.Sleep(350);
  if(GetForegroundWindow()!=h||GetAncestor(WindowFromPoint(point),2)!=h){SetCursorPos(saved.X,saved.Y);throw new Exception("Test point not in foreground target HWND; input refused");}
  int size=Math.Max(16,(int)Math.Round(22*scale)),length=size*size*4;
  IntPtr dc=GetDC(IntPtr.Zero),mem=CreateCompatibleDC(dc),bits;
  var info=new Info {Header=new Header {Size=(uint)Marshal.SizeOf(typeof(Header)),Width=size,Height=-size,Planes=1,Bits=32}};
  IntPtr bitmap=CreateDIBSection(dc,ref info,0,out bits,IntPtr.Zero,0),previous=SelectObject(mem,bitmap);
  Func<byte[]> capture=()=>{if(!BitBlt(mem,0,0,size,size,dc,point.X-size/2,point.Y-size/2,0x40CC0020))throw new Exception("Desktop BitBlt failed");var b=new byte[length];Marshal.Copy(bits,b,0,length);return b;};
  try {
   if(mode=="capture")return "{\"pixels\":\""+Convert.ToBase64String(capture())+"\",\"size\":"+size+",\"hwnd\":"+h.ToInt64()+"}";
   var target=Convert.FromBase64String(target64);var other=Convert.FromBase64String(other64);
   if(target.Length!=length||other.Length!=length)throw new Exception("Template geometry changed");
   var mask=new System.Collections.Generic.List<int>();
   for(int i=0;i<length;i+=4)if(Math.Abs(target[i]-other[i])+Math.Abs(target[i+1]-other[i+1])+Math.Abs(target[i+2]-other[i+2])>100)mask.Add(i);
   if(mask.Count<12)throw new Exception("Insufficient changed icon pixels; no timing claim");
   Func<byte[],double> error=b=>{double sum=0;foreach(int i in mask)for(int c=0;c<3;c++)sum+=Math.Abs(b[i+c]-target[i+c]);return sum/(mask.Count*3);};
   double contrast=error(other),preError=error(capture());
   if(preError<contrast*.65)throw new Exception("Before frame already matches target; not a measurable transition");
   var watch=Stopwatch.StartNew();
   var inputs=new[]{new Input{Data=new Union{Mouse=new Mouse{Flags=2}}},new Input{Data=new Union{Mouse=new Mouse{Flags=4}}}};
   if(SendInput(2,inputs,Marshal.SizeOf(typeof(Input)))!=2)throw new Exception("SendInput rejected");
   double first=-1,lastError=0;int polls=0,stable=0;
   while(watch.ElapsedMilliseconds<3000){lastError=error(capture());polls++;if(lastError<contrast*.28){if(stable++==0)first=watch.Elapsed.TotalMilliseconds;if(stable>=2)break;}else{stable=0;first=-1;}Thread.Sleep(4);}
   return "{\"matched\":"+(stable>=2?"true":"false")+",\"firstObservedMs\":"+first.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"confirmedMs\":"+watch.Elapsed.TotalMilliseconds.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"polls\":"+polls+",\"maskPixels\":"+mask.Count+",\"templateContrast\":"+contrast.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"finalError\":"+lastError.ToString(System.Globalization.CultureInfo.InvariantCulture)+",\"hwnd\":"+h.ToInt64()+"}";
  } finally {SelectObject(mem,previous);DeleteObject(bitmap);DeleteDC(mem);ReleaseDC(IntPtr.Zero,dc);SetCursorPos(saved.X,saved.Y);}
 }
}
'@
[NativeFeedbackProbe]::Run($Mode,$ClientPid,$X,$Y,$Scale,$Target,$Other)
