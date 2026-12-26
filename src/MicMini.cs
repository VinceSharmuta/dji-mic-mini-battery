// USB status decoding adapted from Hogan (MIT): see THIRD_PARTY_NOTICES.txt.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32.SafeHandles;

[assembly: System.Reflection.AssemblyTitle("DJI Mic Mini Battery")]
[assembly: System.Reflection.AssemblyProduct("DJI Mic Mini Battery")]
[assembly: System.Reflection.AssemblyDescription("DJI Mic Mini transmitter battery monitor")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

class Reading {
 public int[] value={-1,-1};
 public bool[] charging=new bool[2];
 public readonly string info;
 public readonly bool linked;
 public Reading(string s):this(s,false){}
 public Reading(string s,bool connected){info=s;linked=connected;}
 public int Min {get {return value[0]<=0?value[1]:value[1]<=0?value[0]:Math.Min(value[0],value[1]);}}
}
class Decoder {
 List<byte> data=new List<byte>();
 static int[] levels={0,100,85,70,55,40,20,5};
 public static int Sum(List<byte> b,int start,int length,int state){
 for(int i=start;i<start+length;i++){
 state^=b[i];
 for(int j=0;j<8;j++)state=(state>>1)^((state&1)==1?0x8408:0);
 }return state;
 }
 public Reading Feed(byte[] input,int count){
 for(int i=0;i<count;i++)data.Add(input[i]);
 Reading last=null;
 for(int k=0;k+54<=data.Count;k++){
 if(data[k]!=85)continue;
 int n=data[k+1];
 if((n!=54&&n!=86&&n!=118)||k+n>data.Count||data[k+9]!=91||data[k+10]!=3||data[k+11]!=3)continue;
 if(Sum(data,k,n,0x3692)!=0&&Sum(data,k,n,0)!=0xbb01)continue;
 last=new Reading(n==54?"Receiver (RX) connected; turn on TX":"Receiver (RX) connected",true);
 for(int t=k+52;t<k+n-2;t+=32){
 int id=data[t+1]-1;
 if(id<0||id>1)continue; // Unknown IDs must not hide valid TX slots in the same packet.
 int status=data[t+7];
 last.value[id]=levels[(status>>2)&7];
 last.charging[id]=(status&2)!=0;
 }
 data.RemoveRange(0,k+n);k=-1;
 }
 if(data.Count>117)data.RemoveRange(0,data.Count-117);
 return last;
 }
}
class Receiver {
 const string id=@"USB\VID_2CA3&PID_4011&MI_06";
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_ID_List(string filter,[Out] char[] buf,int size,int flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Locate_DevNode(out int dev,string name,int flags);
 [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out int status,out int problem,int dev,int flags);
 [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_List(ref Guid g,string name,[Out] char[] buf,int size,int flags);
 [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string name,uint access,int share,IntPtr security,int mode,int flags,IntPtr template);
 [DllImport("winusb",SetLastError=true)] static extern bool WinUsb_Initialize(SafeFileHandle h,out IntPtr usb);
 [DllImport("winusb")] static extern bool WinUsb_Free(IntPtr usb);
 [DllImport("winusb",SetLastError=true)] static extern bool WinUsb_SetPipePolicy(IntPtr usb,byte ep,int policy,int size,ref int timeout);
 [DllImport("winusb",SetLastError=true)] static extern bool WinUsb_ReadPipe(IntPtr usb,byte ep,[Out] byte[] b,int len,out int read,IntPtr ov);
 public volatile Reading current=new Reading("Searching for receiver (RX)...");
 volatile bool stop;
 readonly object gate=new object();
 Thread worker;
 public void Start(){
 if(worker!=null)return;
 worker=new Thread(Loop){IsBackground=true,Name="MicMini USB"};
 worker.Start();
 }
 void Pause(int ms){lock(gate){if(!stop)Monitor.Wait(gate,ms);}}
 public void Stop(){
 lock(gate){stop=true;Monitor.PulseAll(gate);}
 if(worker!=null && worker!=Thread.CurrentThread)worker.Join(1600);
 }
 void Loop(){
 while(!stop){
 try{string message=Session();if(!stop)current=new Reading(message);}
 catch(Exception e){if(!stop)current=new Reading(e is UnauthorizedAccessException?"USB access denied":"USB error: "+e.GetType().Name);}
 if(!stop)Pause(1800);
 }}
 string Session(){
 char[] ids=new char[262144];
 int rc=CM_Get_Device_ID_List("USB",ids,ids.Length,0x101);
 if(rc!=0)return "USB device list error: "+rc;
 string name=Array.Find(new string(ids).Split('\0'),s=>s.StartsWith(id+"\\",StringComparison.OrdinalIgnoreCase));
 if(name==null){
 bool other=Array.Exists(new string(ids).Split((char)0),s=>s.StartsWith(@"USB\VID_2CA3&PID_4011\",StringComparison.OrdinalIgnoreCase));
 return other?"MI_06 missing: reconnect USB":"Connect receiver (RX) via USB";
 }
 int dev,status,problem;
 if(CM_Locate_DevNode(out dev,name,0)!=0||CM_Get_DevNode_Status(out status,out problem,dev,0)!=0)return "Reconnect receiver (RX)";
 if(problem==28)return "WinUSB required: MI_06 (code 28)";
 if(problem!=0)return "MI_06 error: code "+problem;
 Guid guid=new Guid("a5dcbf10-6530-11d2-901f-00c04fb951ed");
 char[] paths=new char[8192];
 if(CM_Get_Device_Interface_List(ref guid,name,paths,paths.Length,0)!=0||paths[0]==0)return "WinUSB path missing: MI_06";
 using(var file=CreateFile(new string(paths).Split('\0')[0],0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)){
 if(file.IsInvalid){int code=Marshal.GetLastWin32Error();return code==5||code==32?"USB busy or access denied":"USB access error: "+code;}
 IntPtr usb;
 if(!WinUsb_Initialize(file,out usb))return "WinUSB error: "+Marshal.GetLastWin32Error();
 try{
 int timeout=1200;
 if(!WinUsb_SetPipePolicy(usb,134,3,4,ref timeout))return "USB timeout error";
 var decoder=new Decoder();byte[] buffer=new byte[512];int length;
 var age=System.Diagnostics.Stopwatch.StartNew();
 current=new Reading("Receiver (RX): waiting for data...");
 bool stale=false;
 while(!stop){
 if(WinUsb_ReadPipe(usb,134,buffer,512,out length,IntPtr.Zero)){
 Reading r=decoder.Feed(buffer,length);
 if(r!=null){current=r;age.Restart();stale=false;}
 if(length==0)Pause(30);
 }else{
 int err=Marshal.GetLastWin32Error();
 if(stop)return "";
 if(err==995 || err==1167)return "Receiver (RX) disconnected";
 if(err!=121&&err!=1460)return "USB read error: "+err;
 }
 if(!stale && age.ElapsedMilliseconds>6500){current=new Reading("Receiver (RX): no data");stale=true;}
 if(age.ElapsedMilliseconds>15000)return "Receiver (RX): no data; reconnecting...";
 }
 return "";
 }finally{WinUsb_Free(usb);}
 }}
}
 // Lightweight tooltip-style popup using standard Windows tooltip colors and font.
 // Unlike a normal dialog it is non-activating, ignored by hit testing and never in the taskbar.
 sealed class CaptionHint:Form {
 public CaptionHint(string text){
 Text=text;FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
 ShowInTaskbar=false;TopMost=true;BackColor=SystemColors.Info;ForeColor=SystemColors.InfoText;
 Font=SystemFonts.StatusFont;
 Size measured=TextRenderer.MeasureText(text,Font,Size.Empty,TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
 ClientSize=new Size(measured.Width+12,measured.Height+8);
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
 get{CreateParams p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}
 }
 protected override void WndProc(ref Message m){
 if(m.Msg==0x84){m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
 if(m.Msg==0x21){m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
 base.WndProc(ref m);
 }
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);
 ControlPaint.DrawBorder(e.Graphics,ClientRectangle,SystemColors.InfoText,ButtonBorderStyle.Solid);
 TextRenderer.DrawText(e.Graphics,Text,Font,new Rectangle(5,3,Math.Max(1,Width-10),Math.Max(1,Height-6)),ForeColor,
 TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
 }
 }

 // Compact, keyboard-accessible information button at the upper-right of the receiver status row.
 sealed class AboutInfoButton:Button {
 readonly Color card=Color.FromArgb(19,25,34);
 public AboutInfoButton(){
 Text="";FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
 BackColor=card;ForeColor=Color.FromArgb(153,170,191);Cursor=Cursors.Hand;TabStop=true;
 AccessibleName="About DJI Mic Mini Battery";AccessibleDescription="Show version, author, GitHub repository and credits.";
 }
 protected override void OnPaint(PaintEventArgs e){
 e.Graphics.Clear(card);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
 float u=Math.Min(Width,Height)/18f;
 Color c=ClientRectangle.Contains(PointToClient(Cursor.Position))?Color.White:ForeColor;
 using(var pen=new Pen(c,Math.Max(1f,1.3f*u)))
 using(var ink=new SolidBrush(c)){
 e.Graphics.DrawEllipse(pen,3*u,3*u,12*u,12*u);
 e.Graphics.FillEllipse(ink,8.2f*u,6.1f*u,1.6f*u,1.6f*u);
 e.Graphics.FillRectangle(ink,8.2f*u,8.7f*u,1.6f*u,4.0f*u);
 }
 if(Focused && ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,ClientRectangle);
 }
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
 }

sealed class BellButton:Button {
 public bool Active=true;
 public BellButton(){
 FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;
 BackColor=Color.FromArgb(19,25,34);AccessibleRole=AccessibleRole.PushButton;
 }
 protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Invalidate();}
 protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);Invalidate();}
 protected override void OnPaint(PaintEventArgs e){
 Graphics g=e.Graphics;g.Clear(BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
 var state=g.Save();g.ScaleTransform(Width/20f,Height/20f);
 Color c=ClientRectangle.Contains(PointToClient(Cursor.Position))?Color.White:
 Active?Color.FromArgb(89,228,187):Color.FromArgb(153,170,191);
 using(var p=new Pen(c,1.5f)){
 p.StartCap=p.EndCap=LineCap.Round;
 g.DrawLine(p,10,2,10,3);
 g.DrawArc(p,5,3,10,10,180,180);
 g.DrawBezier(p,5,8,5,12,4,12,3,14);
 g.DrawBezier(p,15,8,15,12,16,12,17,14);
 g.DrawLine(p,3,14,17,14);
 g.DrawArc(p,8,14,4,4,20,140);
 if(!Active){
 using(var gap=new Pen(BackColor,4))g.DrawLine(gap,3,3,17,17);
 g.DrawLine(p,3,3,17,17);
 }
 }
 g.Restore(state);if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
 }
}
class PanelMini:Form {
 readonly BellButton bell=new BellButton();
 readonly ToolTip bellTip=new ToolTip();
 readonly ToolStripMenuItem testAlert=new ToolStripMenuItem("Test battery notification");
 readonly string muteFile;
 void SetBell(bool active){
 bell.Active=active;testAlert.Enabled=active;
 bell.AccessibleName="Critical battery notifications: "+(active?"on":"off");
 bellTip.SetToolTip(bell,bell.AccessibleName+(active?" (click to mute)":" (click to enable)"));
 bell.Invalidate();
 }
 void ToggleBell(object sender,EventArgs args){
 bool active=!bell.Active;
 if(muteFile!=null){
 try{
 if(active)System.IO.File.Delete(muteFile);
 else{
 System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(muteFile));
 System.IO.File.WriteAllText(muteFile,"muted");
 }
 }catch(Exception ex){MessageBox.Show(this,"Could not save notification settings.\r\n"+ex.Message,Text);return;}
 }
 SetBell(active);
 if(active && now!=null){
 Array.Clear(criticalReported,0,2);
 int mask=CriticalAlerts(now,criticalReported);
 if(mask!=0 && tray.Visible)ShowBatteryWarning(mask,false);
 }
 }
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
 [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int command);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window,IntPtr insertAfter,int x,int y,int cx,int cy,uint flags);
 [StructLayout(LayoutKind.Sequential)] struct NativeRect {
 public int left,top,right,bottom;
 public Rectangle ToRectangle(){return Rectangle.FromLTRB(left,top,right,bottom);}
 }
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out NativeRect bounds);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr window,int attribute,out NativeRect bounds,int size);
 [StructLayout(LayoutKind.Sequential)] struct TitleBarInfoEx{
 public int cb;public NativeRect bar;
 [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public int[] states;
 [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public NativeRect[] buttons;
 }
 [StructLayout(LayoutKind.Sequential)] struct TrackMouse{
 public int cb,flags;public IntPtr window;public int hoverTime;
 }
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window,int message,IntPtr wp,ref TitleBarInfoEx lp);
 [DllImport("user32.dll")] static extern bool TrackMouseEvent(ref TrackMouse track);
 readonly Receiver rx=new Receiver();
 readonly AboutInfoButton aboutButton;
 NotifyIcon tray=new NotifyIcon();
 Reading now;
 Icon owned,appIcon; int lastIconRank=-1,lastIconValue=-2;
 Color muted=Color.FromArgb(153,170,191),mint=Color.FromArgb(89,228,187);
 readonly System.Windows.Forms.Timer clock=new System.Windows.Forms.Timer();
 readonly System.Windows.Forms.Timer titleHover=new System.Windows.Forms.Timer();
 readonly System.Windows.Forms.Timer titleAutoHide=new System.Windows.Forms.Timer();
 CaptionHint titleHint;
 bool titleTracking,titleTipVisible;
 Point titleHoverPoint;

 readonly ContextMenuStrip menu=new ContextMenuStrip();
 readonly EventWaitHandle revealRequest;
 bool revealQueued,cleaned,restoring,docked,adjustingDock; string dockDevice=""; readonly ToolStripMenuItem dockItem; string normalTitle;
 float scale;
 bool quitting;
 public static int Rank(int v){switch(v){case 100:return 5;case 85:case 70:return 4;case 55:case 40:return 3;case 20:return 2;case 5:return 1;default:return 0;}}
 static string[] names={"Charge unknown","Critical low","Low","Medium","High","Full"};

 static Color[] colors={Color.FromArgb(110,127,148),Color.FromArgb(255,87,91),Color.FromArgb(255,190,39),Color.FromArgb(155,215,48),Color.FromArgb(43,210,113),Color.FromArgb(43,210,113)};
 static string ApproxPercent(int v){return Rank(v)==0?"?":(v==100?"":"\u2248")+v.ToString(System.Globalization.CultureInfo.InvariantCulture)+"%";}
 static string Tip(int v){return v<0?"Not connected":Rank(v)==0?"No data":names[Rank(v)]+" "+ApproxPercent(v);}
 static string TrayTooltip(Reading reading){
 const string title="DJI Mic Mini Battery v1.1";
 string a=reading.value[0]<0&&!reading.linked?"No data":Tip(reading.value[0]);
 string b=reading.value[1]<0&&!reading.linked?"No data":Tip(reading.value[1]);
 string tip=title+" | TX1 "+a+" | TX2 "+b;
 if(tip.Length<=63)return tip;
 // The .NET Framework NotifyIcon limits tooltips to 63 characters. Keep both TXs and full title;
 // compact separators and only abbreviate the longest label when needed.
 tip=title+"|TX1 "+a+"|TX2 "+b;
 if(tip.Length<=63)return tip;
 a=a.Replace("Critical low","Crit low");b=b.Replace("Critical low","Crit low");
 tip=title+"|TX1 "+a+"|TX2 "+b;
 if(tip.Length<=63)return tip;
 a=a.Replace("Not connected","Offline");b=b.Replace("Not connected","Offline");
 return title+"|TX1 "+a+"|TX2 "+b;
 }
 // The protocol reports seven coarse levels. These values are the original decoder estimates, not measured percentages.
 
 static string TrayNumber(int v){return Rank(v)==0?"?":v.ToString(System.Globalization.CultureInfo.InvariantCulture);}
 // A hand-rasterized 3x5 digit set remains legible at the native 16x16 notification-area size.
 // Original integer-pixel digits. Wide glyphs share a 5x9 grid and one baseline.
 // 100 uses the narrower 3x9 grid so all three digits have the same baseline and stroke weight.
 static readonly string[] wideDigits={
 "01110"+"10001"+"10001"+"10001"+"10001"+"10001"+"10001"+"10001"+"01110",
 "00100"+"01100"+"00100"+"00100"+"00100"+"00100"+"00100"+"00100"+"01110",
 "01110"+"10001"+"00001"+"00001"+"00010"+"00100"+"01000"+"10000"+"11111",
 "11110"+"00001"+"00001"+"00001"+"01110"+"00001"+"00001"+"00001"+"11110",
 "00010"+"00110"+"01010"+"10010"+"11111"+"00010"+"00010"+"00010"+"00010",
 "11111"+"10000"+"10000"+"10000"+"11110"+"00001"+"00001"+"00001"+"11110",
 "01111"+"10000"+"10000"+"10000"+"11110"+"10001"+"10001"+"10001"+"01110",
 "11111"+"00001"+"00010"+"00010"+"00100"+"00100"+"01000"+"01000"+"01000",
 "01110"+"10001"+"10001"+"10001"+"01110"+"10001"+"10001"+"10001"+"01110",
 "01110"+"10001"+"10001"+"10001"+"01111"+"00001"+"00001"+"00001"+"11110",
 "01110"+"10001"+"00001"+"00010"+"00100"+"00100"+"00000"+"00000"+"00100"
 };
 static readonly string narrowZero="111"+"101"+"101"+"101"+"101"+"101"+"101"+"101"+"111";
 static readonly string narrowOne="010"+"110"+"010"+"010"+"010"+"010"+"010"+"010"+"111";
 // The same original multiresolution battery logo is also embedded as the executable's Win32 icon.
 static Icon LoadAppIcon(){
 try{
 using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("MicMini.BatteryLogo.ico"))
 if(stream!=null)using(var icon=new Icon(stream))return (Icon)icon.Clone();
 }catch(ArgumentException){}
 return (Icon)SystemIcons.Application.Clone();
 }
 static Bitmap BuildTrayBitmap(int v){
 // Native system small-icon pixel size instead of a 32px HICON downsampled by Explorer.
 int size=Math.Max(16,Math.Min(64,SystemInformation.SmallIconSize.Width));
 return BuildTrayBitmapAt(v,size);
 }
 static Bitmap BuildTrayBitmapAt(int v,int size){
 int rank=Rank(v),unit=Math.Max(1,size/16),top=3*unit,border=unit;
 var bmp=new Bitmap(size,size,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
 Color outline=colors[rank],bg=rank==0?Color.FromArgb(38,48,61):rank==1?Color.FromArgb(149,26,34):
 rank==2?Color.FromArgb(119,78,8):rank==3?Color.FromArgb(74,101,15):Color.FromArgb(16,112,65);
 // Full-width, upright battery body with a top terminal; transparent rounded corners.
 int cap=(size-4*unit)/2;
 for(int y=0;y<top;y++)for(int x=cap;x<cap+4*unit;x++)bmp.SetPixel(x,y,outline);
 for(int y=top;y<size;y++)for(int x=0;x<size;x++){
 bool side=x<border||x>=size-border,edge=y<top+border||y>=size-border;
 if(side&&edge)continue;
 bmp.SetPixel(x,y,side||edge?outline:bg);
 }
 string label=TrayNumber(v);bool narrow=label.Length==3;int glyphWidth=narrow?3:5,gap=(narrow?1:2)*unit;
 string[] glyphs=new string[label.Length];int[] left=new int[label.Length],right=new int[label.Length];int total=0;
 for(int i=0;i<label.Length;i++){
 char c=label[i];
 glyphs[i]=narrow?(c=='1'?narrowOne:narrowZero):wideDigits[c=='?'?10:c-'0'];
 left[i]=glyphWidth;right[i]=-1;
 for(int k=0;k<glyphs[i].Length;k++)if(glyphs[i][k]=='1'){left[i]=Math.Min(left[i],k%glyphWidth);right[i]=Math.Max(right[i],k%glyphWidth);}
 total+=(right[i]-left[i]+1)*unit;
 }
 total+=(label.Length-1)*gap;
 int startX=(size-total)/2,innerHeight=size-top-border*2,startY=top+border+(innerHeight-9*unit)/2;
 for(int i=0;i<label.Length;i++){
 string glyph=glyphs[i];
 for(int k=0;k<glyph.Length;k++)if(glyph[k]=='1'){
 int px=startX+(k%glyphWidth-left[i])*unit,py=startY+(k/glyphWidth)*unit;
 for(int dy=0;dy<unit;dy++)for(int dx=0;dx<unit;dx++)bmp.SetPixel(px+dx,py+dy,Color.White);
 }
 startX+=(right[i]-left[i]+1)*unit+gap;
 }
 return bmp;
 }
 // Exact seven visual states from Decoder's existing raw gauge mapping:
 // 1/full through 7/about-to-shut-off. Zero is unspecified, not proven empty.
 static int Segments(int v){
 switch(v){case 100:return 7;case 85:return 6;case 70:return 5;case 55:return 4;case 40:return 3;case 20:return 2;case 5:return 1;default:return 0;}
 }
 static void Battery(Graphics g,int v,float x,float y){
 int level=Rank(v),segments=Segments(v);var c=v<0?Color.FromArgb(78,93,110):colors[level];
 using(var outline=new Pen(c,1.7f))
 using(var fill=new SolidBrush(c))
 using(var empty=new SolidBrush(Color.FromArgb(44,c)))
 using(var path=new GraphicsPath()){
 path.AddArc(x,y,8,8,180,90);path.AddArc(x+72,y,8,8,270,90);
 path.AddArc(x+72,y+22,8,8,0,90);path.AddArc(x,y+22,8,8,90,90);path.CloseFigure();
 g.SmoothingMode=SmoothingMode.AntiAlias;if(v==0)outline.DashStyle=DashStyle.Dot;g.DrawPath(outline,path);
 g.FillRectangle(fill,x+83,y+9,4,12);
 for(int j=0;j<7;j++)g.FillRectangle(j<segments?fill:empty,x+5+10*j,y+5,8,20);
 }}
 public PanelMini():this(null,true){}
 internal PanelMini(EventWaitHandle request,bool readReceiver){
 revealRequest=request;
 Text="DJI Mic Mini Battery v1.1";BackColor=Color.FromArgb(19,25,34);DoubleBuffered=true;
 FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=true;normalTitle=Text;appIcon=LoadAppIcon();Icon=appIcon;
 using(var g=CreateGraphics())scale=g.DpiX/96f;
 ClientSize=new Size((int)(254*scale),(int)(185*scale));
 StartPosition=FormStartPosition.Manual;
 var area=Screen.PrimaryScreen.WorkingArea;Location=new Point(area.Right-Width-18,area.Bottom-Height-18);
 if(readReceiver)muteFile=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DJI Mic Mini Battery","alerts.muted");
 bell.Location=new Point((int)(204*scale),(int)(5*scale));bell.Size=new Size((int)(20*scale),(int)(20*scale));
 bell.Click+=ToggleBell;SetBell(!System.IO.File.Exists(muteFile));Controls.Add(bell);
 aboutButton=new AboutInfoButton{Location=new Point((int)(228*scale),(int)(6*scale)),Size=new Size((int)(18*scale),(int)(18*scale))};
 aboutButton.Click+=delegate{ShowAbout();};Controls.Add(aboutButton);

 menu.Items.Add("Open DJI Mic Mini Battery",null,delegate{QueueReveal();});
 menu.Items.Add("Always on top",null,delegate(object s,EventArgs e){TopMost=!TopMost;((ToolStripMenuItem)s).Checked=TopMost;});
 dockItem=new ToolStripMenuItem("Pin bottom-right");
 dockItem.Click+=delegate{ToggleDock();};menu.Items.Add(dockItem);
 menu.Items.Add(new ToolStripSeparator());
 menu.Items.Add("Exit",null,delegate{quitting=true;Close();});
 titleHover.Interval=500;titleHover.Tick+=delegate{titleHover.Stop();ShowTitleTooltip();};
 titleAutoHide.Interval=5000;titleAutoHide.Tick+=delegate{CancelTitleTooltip();};
 testAlert.Click+=delegate{ShowBatteryWarning(1,true);};menu.Items.Insert(menu.Items.Count-1,testAlert);
 tray.BalloonTipClicked+=delegate{QueueReveal();};
 tray.ContextMenuStrip=menu;
 tray.MouseUp+=TrayOpen;
 tray.MouseClick+=TrayOpen;
 tray.MouseDoubleClick+=TrayOpen;
 Resize+=delegate{if(!restoring && WindowState==FormWindowState.Minimized)Hide();};
 RefreshState();tray.Visible=true;
 clock.Interval=350;clock.Tick+=delegate{if(revealRequest!=null && revealRequest.WaitOne(0))Reveal();if(docked&&Visible&&WindowState==FormWindowState.Normal)ApplyDock();RefreshState();};clock.Start();
 if(readReceiver)rx.Start();
 }

 const string AboutAuthor="VinceSharmuta";
 const string RepositoryUrl="https://github.com/VinceSharmuta/dji-mic-mini-battery";
 Form BuildAboutDialog(){
 var dlg=new Form{Text="About DJI Mic Mini Battery",FormBorderStyle=FormBorderStyle.FixedDialog,
 MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,
 AutoScaleMode=AutoScaleMode.Font,Font=new Font("Segoe UI",9f),ClientSize=new Size(364,232),
 BackColor=Color.FromArgb(19,25,34),ForeColor=Color.White,Icon=appIcon};
 var stack=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16,12,16,12),
 ColumnCount=1,RowCount=7,BackColor=dlg.BackColor};
 stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
 foreach(float h in new float[]{30,24,24,28,30,28})stack.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
 stack.RowStyles.Add(new RowStyle(SizeType.Percent,100));
 stack.Controls.Add(new Label{Text="DJI Mic Mini Battery",Font=new Font("Segoe UI",12f,FontStyle.Bold),
 AutoSize=true,ForeColor=Color.White,UseMnemonic=false,Anchor=AnchorStyles.Left},0,0);
 stack.Controls.Add(new Label{Text="Version 1.1",AutoSize=true,ForeColor=muted,Anchor=AnchorStyles.Left},0,1);
 stack.Controls.Add(new Label{Text="By "+AboutAuthor,AutoSize=true,UseMnemonic=false,ForeColor=Color.White,Anchor=AnchorStyles.Left},0,2);
 var tip=new ToolTip();dlg.Disposed+=delegate{tip.Dispose();};
 Func<string,LinkLabel> makeLink=delegate(string url){
 var link=new LinkLabel{Text=url,AutoSize=false,AutoEllipsis=true,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft,LinkColor=colors[5],
 ActiveLinkColor=Color.White,VisitedLinkColor=colors[5],
 LinkBehavior=LinkBehavior.HoverUnderline,AccessibleDescription=url,UseMnemonic=false};
 tip.SetToolTip(link,url);
 link.Links[0].LinkData=url;
 link.LinkClicked+=delegate(object sender,LinkLabelLinkClickedEventArgs e){
 Uri uri;
 if(!Uri.TryCreate((string)e.Link.LinkData,UriKind.Absolute,out uri)||uri.Scheme!="https"||!String.Equals(uri.Host,"github.com",StringComparison.OrdinalIgnoreCase))return;
 try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}
 catch(Exception){MessageBox.Show(dlg,"Could not open the repository. Open this URL in your browser:\r\n"+uri.AbsoluteUri,"GitHub repository",MessageBoxButtons.OK,MessageBoxIcon.Information);}
 };
 return link;
 };
 stack.Controls.Add(makeLink(RepositoryUrl),0,3);
 stack.Controls.Add(new Label{Text="Protocol reference: Hogan (MIT)",AutoSize=true,ForeColor=muted,
 UseMnemonic=false,Anchor=AnchorStyles.Left},0,4);
 stack.Controls.Add(makeLink("https://github.com/hogancv/dji-mic-mini-monitor"),0,5);
 var close=new Button{Text="Close",DialogResult=DialogResult.OK,AutoSize=true,FlatStyle=FlatStyle.Flat,
 ForeColor=Color.White,BackColor=Color.FromArgb(32,42,55),Anchor=AnchorStyles.Right};
 close.FlatAppearance.BorderColor=muted;stack.Controls.Add(close,0,6);
 Font headerFont=stack.GetControlFromPosition(0,0).Font,dialogFont=dlg.Font;dlg.Disposed+=delegate{headerFont.Dispose();dialogFont.Dispose();};
 dlg.AcceptButton=close;dlg.CancelButton=close;dlg.Controls.Add(stack);
 return dlg;
 }
 void ShowAbout(){
 if(quitting||IsDisposed||Disposing)return;
 CancelTitleTooltip();
 using(Form dlg=BuildAboutDialog())dlg.ShowDialog(this);
 }

 void TrayOpen(object s,MouseEventArgs e){
 // Explorer can emit a click, a double click, and a mouse-up in different orders.
 // Every left activation uses the same idempotent open operation; only X/minimize hides.
 if(e.Button==MouseButtons.Left)QueueReveal();
 }
 void QueueReveal(){
 if(quitting || IsDisposed || Disposing || !IsHandleCreated || revealQueued)return;
 revealQueued=true;
 BeginInvoke(new MethodInvoker(delegate{revealQueued=false;Reveal();}));
 }
 void Reveal(){
 if(quitting || IsDisposed || Disposing || restoring)return;
 restoring=true;
 try{
 // Restore managed and native state independently; hiding a minimized window can preserve WS_MINIMIZE.
 if(!Visible)Show();
 if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
 if(IsIconic(Handle))ShowWindow(Handle,9); // SW_RESTORE
 if(!IsWindowVisible(Handle))ShowWindow(Handle,5); // SW_SHOW
 if(!Visible)Show();
 if(docked)ApplyDock();else EnsureOnScreen();
 BringToFront();Activate();SetForegroundWindow(Handle);
 if(GetForegroundWindow()!=Handle){
 // The foreground lock may refuse focus. Make the requested window visible above ordinary windows
 // without changing the user's TopMost preference or making the window topmost.
 const uint flags=0x0001|0x0002|0x0010|0x0040; // NOSIZE | NOMOVE | NOACTIVATE | SHOWWINDOW
 SetWindowPos(Handle,TopMost?new IntPtr(-1):IntPtr.Zero,0,0,0,0,flags);
 }
 }finally{restoring=false;}
 }
 void ToggleDock(){
 if(quitting||IsDisposed||Disposing)return;
 if(docked){
 docked=false;dockDevice="";dockItem.Checked=false;Text=normalTitle;
 dockItem.Text="Pin bottom-right";
 return;
 }
 dockDevice=Screen.FromRectangle(Bounds).DeviceName;docked=true;
 dockItem.Checked=true;Text=normalTitle;
 dockItem.Text="Unpin window";
 ApplyDock();
 }
 void ApplyDock(){
 if(!docked||adjustingDock||quitting||IsDisposed||Disposing||WindowState!=FormWindowState.Normal||!Visible)return;
 adjustingDock=true;
 try{
 Screen chosen=null;
 foreach(Screen screen in Screen.AllScreens){if(String.Equals(screen.DeviceName,dockDevice,StringComparison.OrdinalIgnoreCase)){chosen=screen;break;}}
 if(chosen==null){chosen=Screen.FromRectangle(Bounds);dockDevice=chosen.DeviceName;}
 Rectangle a=chosen.WorkingArea;
 // GetWindowRect includes invisible system borders. Anchor the visible DWM frame, not those borders.
 // Screen.WorkingArea excludes the taskbar; the process is DPI-aware from Main().
 Rectangle outer=Bounds,visible=outer;
 NativeRect nr,vr;
 if(GetWindowRect(Handle,out nr)){
 Rectangle r=nr.ToRectangle();
 if(r.Width>0&&r.Height>0){outer=r;visible=r;}
 }
 try{
 if(DwmGetWindowAttribute(Handle,9,out vr,Marshal.SizeOf(typeof(NativeRect)))==0)visible=vr.ToRectangle();
 }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
 Point anchor=DockLocation(a,outer,visible);
 int x=anchor.X,y=anchor.Y;
 if(Location.X!=x||Location.Y!=y)Location=new Point(x,y);
 }finally{adjustingDock=false;}
 }
 static Point DockLocation(Rectangle work,Rectangle outer,Rectangle visible){
 // Reject invalid or stale compositor geometry (e.g. after monitor disconnection).
 // A later UI tick retries, while the fallback is still flush with a zero nominal margin.
 int left=visible.Left-outer.Left,top=visible.Top-outer.Top,right=outer.Right-visible.Right,bottom=outer.Bottom-visible.Bottom;
 if(visible.Width<=0||visible.Height<=0||
 Math.Abs(left)>64||Math.Abs(top)>64||Math.Abs(right)>64||Math.Abs(bottom)>64){left=top=right=bottom=0;}
 return new Point(Math.Max(work.Left-left,work.Right-outer.Width+right),
 Math.Max(work.Top-top,work.Bottom-outer.Height+bottom));
 }
 protected override void OnLocationChanged(EventArgs e){
 base.OnLocationChanged(e);
 if(docked&&!adjustingDock&&!restoring)ApplyDock();
 }
 bool TryTitleArea(out Rectangle textArea,out Rectangle titleBar){
 textArea=Rectangle.Empty;titleBar=Rectangle.Empty;
 if(!IsHandleCreated || IsDisposed || Disposing)return false;
 var info=new TitleBarInfoEx{cb=Marshal.SizeOf(typeof(TitleBarInfoEx)),states=new int[6],buttons=new NativeRect[6]};
 SendMessage(Handle,0x33f,IntPtr.Zero,ref info); // WM_GETTITLEBARINFOEX
 titleBar=info.bar.ToRectangle();
 if(titleBar.Width<=0 || titleBar.Height<=0)return false;
 int left=titleBar.Left+Math.Max(22,(int)(24*scale)),right=info.buttons[2].left;
 if(right<=left)return false; // no verified text region; never include the caption buttons.
 int labelWidth=TextRenderer.MeasureText(Text,SystemFonts.CaptionFont).Width;
 right=Math.Min(right,left+labelWidth);
 textArea=Rectangle.FromLTRB(left,titleBar.Top,right,titleBar.Bottom);
 return textArea.Width>0&&textArea.Height>0;
 }
 void CancelTitleTooltip(){
 if(titleHover==null||titleAutoHide==null)return;
 titleHover.Stop();
  titleAutoHide.Stop();
 CaptionHint hint=titleHint;titleHint=null;titleTipVisible=false;
 if(hint!=null){hint.Hide();hint.Dispose();}
 }
 void TrackTitleHover(Point point){
 Rectangle textArea,titleBar;
 if(quitting||!Visible||WindowState==FormWindowState.Minimized||!TryTitleArea(out textArea,out titleBar)||!textArea.Contains(point)){CancelTitleTooltip();return;}
 titleHoverPoint=point;
 if(!titleTracking){var track=new TrackMouse{cb=Marshal.SizeOf(typeof(TrackMouse)), flags=0x12,window=Handle,hoverTime=0};titleTracking=TrackMouseEvent(ref track);} // TME_NONCLIENT | TME_LEAVE
 if(!titleTipVisible&&!titleHover.Enabled)titleHover.Start();
 }
 void ShowTitleTooltip(){
 Rectangle textArea,titleBar;
 if(quitting||IsDisposed||Disposing||!Visible||WindowState==FormWindowState.Minimized||Control.MouseButtons!=MouseButtons.None||
 !TryTitleArea(out textArea,out titleBar)||!textArea.Contains(titleHoverPoint))return;
 Rectangle area=Screen.FromPoint(titleHoverPoint).WorkingArea;
 CaptionHint hint=new CaptionHint(Text);
 int w=hint.Width,h=hint.Height;
 int x=Math.Max(area.Left,Math.Min(textArea.Left,area.Right-w));
 int y=titleBar.Top-h-3;
 if(y<area.Top)y=Math.Min(area.Bottom-h,titleBar.Bottom+3);
 y=Math.Max(area.Top,Math.Min(y,area.Bottom-h));
 hint.Location=new Point(x,y);titleHint=hint;
 hint.Show(this);
 titleTipVisible=hint.IsHandleCreated&&IsWindowVisible(hint.Handle);
 if(titleTipVisible)titleAutoHide.Start();else CancelTitleTooltip();
 }
 protected override void WndProc(ref Message m){
 const int WM_SYSCOMMAND=0x112,WM_NCLBUTTONDBLCLK=0xA3,HTCAPTION=2;
 if(titleHover!=null && titleAutoHide!=null){
 if(m.Msg==0xA0){ // WM_NCMOUSEMOVE
 if(m.WParam.ToInt64()==HTCAPTION){
 int packed=unchecked((int)m.LParam.ToInt64());
 TrackTitleHover(new Point(unchecked((short)(packed&0xffff)),unchecked((short)((packed>>16)&0xffff))));
 }else CancelTitleTooltip();
 }else if(m.Msg==0x2A2){titleTracking=false;CancelTitleTooltip();} // WM_NCMOUSELEAVE
 else if(m.Msg==0x200 || (m.Msg>=0xA1&&m.Msg<=0xAD) || (m.Msg>=0x201&&m.Msg<=0x20D) ||
 m.Msg==0x231 || m.Msg==0x1F || m.Msg==0x215 || m.Msg==WM_SYSCOMMAND ||
 (m.Msg==0x18&&m.WParam==IntPtr.Zero) || (m.Msg==0x05&&m.WParam.ToInt64()==1)){CancelTitleTooltip();}
 }
 const int SC_MAXIMIZE=0xF030,SC_MOVE=0xF010;
 if(m.Msg==WM_SYSCOMMAND){
 int cmd=(int)(m.WParam.ToInt64()&0xFFF0);
 if(cmd==SC_MAXIMIZE){ToggleDock();m.Result=IntPtr.Zero;return;}
 if(cmd==SC_MOVE&&docked){m.Result=IntPtr.Zero;return;}
 }
 // A titlebar double click normally maximizes. Reserve the middle button for the docking toggle.
 if(m.Msg==WM_NCLBUTTONDBLCLK&&m.WParam.ToInt64()==HTCAPTION){m.Result=IntPtr.Zero;return;}
 base.WndProc(ref m);
 }
 void EnsureOnScreen(){
 var caption=new Rectangle(Left,Top,Width,Math.Min(32,Height));
 foreach(Screen screen in Screen.AllScreens){
 var visible=Rectangle.Intersect(screen.WorkingArea,caption);
 if(visible.Width>=Math.Min(80,Width) && visible.Height>=Math.Min(16,Height))return;
 }
 var area=Screen.FromPoint(Cursor.Position).WorkingArea;
 Location=new Point(Math.Max(area.Left,area.Right-Width-18),Math.Max(area.Top,area.Bottom-Height-18));
 }
 protected override void OnFormClosing(FormClosingEventArgs e){
 if(e.CloseReason==CloseReason.UserClosing&&!quitting){e.Cancel=true;Hide();}
 base.OnFormClosing(e);
 }
 protected override void Dispose(bool disposing){
 if(disposing && !cleaned){cleaned=true;quitting=true;clock.Stop();CancelTitleTooltip();titleHover.Dispose();titleAutoHide.Dispose();bellTip.Dispose();
 tray.Visible=false;tray.Dispose();menu.Dispose();clock.Dispose();rx.Stop();
 Icon=null;if(appIcon!=null){appIcon.Dispose();appIcon=null;}if(owned!=null){owned.Dispose();owned=null;}}
 base.Dispose(disposing);
 }
 readonly bool[] criticalReported=new bool[2];
 internal static int CriticalAlerts(Reading reading,bool[] reported){
 int alerts=0;
 if(!reading.linked)return 0;
 for(int i=0;i<2;i++){
 int rank=Rank(reading.value[i]);
 if(rank==0)continue; // A lost signal is not a recharge.
 if(rank>1){reported[i]=false;continue;}
 if(reported[i]||reading.charging[i])continue;
 reported[i]=true;
 alerts|=1<<i;
 }
 return alerts;
 }
 void ShowBatteryWarning(int mask,bool test){
 if(!bell.Active)return;
 string tx=mask==3?"TX 1 and TX 2":mask==1?"TX 1":"TX 2";
 string title=(test?"TEST - ":"")+"DJI Mic Mini Battery";
 string message=tx+ " \u2014 Critical low ("+ApproxPercent(5)+"). "+(test?"This is a test.":mask==3?"Charge both microphones.":"Charge the microphone.");
 tray.ShowBalloonTip(10000,title,message,ToolTipIcon.Warning);
 }
 void RefreshState(){
 var v=rx.current;
 if(now!=null&&now.info==v.info&&now.linked==v.linked&&now.value[0]==v.value[0]&&now.value[1]==v.value[1]&&now.charging[0]==v.charging[0]&&now.charging[1]==v.charging[1])return;
 now=v;Invalidate();
 tray.Text=TrayTooltip(v);
 int alerts=CriticalAlerts(v,criticalReported);
 if(alerts!=0 && tray.Visible)ShowBatteryWarning(alerts,false);
 int rank=Rank(v.Min),iconValue=rank==0?0:v.Min;
 if(iconValue==lastIconValue)return;
 using(var bmp=BuildTrayBitmap(iconValue)){
 IntPtr ptr=bmp.GetHicon();var old=owned;
 try{using(var tmp=Icon.FromHandle(ptr))owned=(Icon)tmp.Clone();}
 finally{DestroyIcon(ptr);}
 tray.Icon=owned;lastIconRank=rank;lastIconValue=iconValue;if(old!=null)old.Dispose();
 }}
 void LabelAt(Graphics g,string text,int x,int y,int size,Color c,bool bold){
 using(var font=new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
 using(var brush=new SolidBrush(c))g.DrawString(text,font,brush,x,y);
 }
 void DrawStatus(Graphics g,string status){
 // Keep the full receiver message in the compact panel; a long USB status can use two lines.
 using(var font=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel))
 using(var brush=new SolidBrush(muted))
 using(var format=new StringFormat(StringFormat.GenericDefault)){
 format.Trimming=StringTrimming.Word;
 g.DrawString(status,font,brush,new RectangleF(24,10,178,36),format);
 }
 }
 protected override void OnPaint(PaintEventArgs e){
 base.OnPaint(e);if(now==null || cleaned)return;
 var g=e.Graphics;g.ScaleTransform(scale,scale);g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

 bool linked=now.linked;
 using(var dot=new SolidBrush(linked?colors[5]:Color.Orange))g.FillEllipse(dot,10,19,8,8);
 DrawStatus(g,now.info);
 for(int i=0;i<2;i++){
 int y=47+i*72,v=now.value[i];
 using(var bg=new SolidBrush(Color.FromArgb(32,42,55)))g.FillRectangle(bg,7,y,240,63);
 int level=Rank(v);
 GraphicsState batteryState=g.Save();try{g.TranslateTransform(12,y+16);g.ScaleTransform(0.94f,1f);Battery(g,v,0,0);}finally{g.Restore(batteryState);}
 LabelAt(g,"TX "+(i+1),98,y+10,14,muted,true);
 LabelAt(g,v<0?(linked?"Not connected":"No data"):names[level],98,y+30,15,v>0?Color.White:muted,true);
 if(level>0)LabelAt(g,ApproxPercent(v),138,y+9,14,colors[level],true);
 if(now.charging[i])LabelAt(g,"Charging",24,y+46,13,mint,false);
 }

 }
 [STAThread] static void Main(){
 bool first;
 const string wake=@"Local\MicMiniChargeRU_ShowWindow";
 using(var m=new Mutex(false,@"Local\MicMiniChargeRU",out first)){
 if(!first){
 // A second launch should open the existing instance, not replace or stop it.
 for(int i=0;i<8;i++){
 try{using(var e=EventWaitHandle.OpenExisting(wake)){e.Set();return;}}
 catch(WaitHandleCannotBeOpenedException){Thread.Sleep(60);}
 catch(UnauthorizedAccessException){break;}
 }
 MessageBox.Show("Another version of the monitor is already running. Choose Exit from its tray menu, then start this version again.","DJI Mic Mini Battery");
 return;
 }
 using(var request=new EventWaitHandle(false,EventResetMode.AutoReset,wake)){
 SetProcessDPIAware();Application.EnableVisualStyles();
 using(var panel=new PanelMini(request,true)){Application.Run(panel);}
 }
 }}
}


