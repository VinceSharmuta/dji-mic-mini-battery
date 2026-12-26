using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
class MicMiniTests {
 [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr CreateDesktop(string name,IntPtr dev,IntPtr mode,int flags,uint access,IntPtr sa);
 [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desk);
 [DllImport("user32.dll",SetLastError=true)] static extern bool CloseDesktop(IntPtr desk);
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr w,int msg,IntPtr wp,IntPtr lp);
 [StructLayout(LayoutKind.Sequential)] struct RECT { public int l,t,r,b; public Rectangle Rect(){return Rectangle.FromLTRB(l,t,r,b);} }
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT coords);
 [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out RECT coords,int size);
 static Rectangle Frame(Form panel,out bool compositor){
 RECT o,f;if(!GetWindowRect(panel.Handle,out o))throw new Exception("Native GetWindowRect failure");
 Rectangle outer=o.Rect();compositor=false;try{
 if(DwmGetWindowAttribute(panel.Handle,9,out f,Marshal.SizeOf(typeof(RECT)))==0){Rectangle vis=f.Rect();if(vis.Width>0&&vis.Height>0&&Math.Abs(vis.Left-outer.Left)<64&&Math.Abs(vis.Right-outer.Right)<64&&Math.Abs(vis.Top-outer.Top)<64&&Math.Abs(vis.Bottom-outer.Bottom)<64){compositor=true;return vis;}}
 }catch(DllNotFoundException){}catch(EntryPointNotFoundException){}
 return outer;
 }
 static bool Flush(Form panel,Rectangle area){
 Pump(500);bool dwm;Rectangle r=Frame(panel,out dwm);Console.WriteLine("frame="+r+" work="+area+" DWM="+dwm+" gap="+(area.Right-r.Right)+","+(area.Bottom-r.Bottom));
 return r.Right==area.Right&&r.Bottom==area.Bottom&&r.Left>=area.Left&&r.Top>=area.Top;
 }
 static int n;
 static void Check(bool v,string label){if(!v)throw new Exception("FAIL: "+label);Console.WriteLine("PASS "+(++n)+" "+label);}
 static byte[] Hex(string s){byte[] b=new byte[s.Length/2];for(int i=0;i<b.Length;i++)b[i]=Convert.ToByte(s.Substring(i*2,2),16);return b;}
 static BindingFlags inst=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
 static FieldInfo F(Type t,string name){return t.GetField(name,inst);}
 static object Field(object x,string name){return F(x.GetType(),name).GetValue(x);}
 static void Pump(int ms){var timer=Stopwatch.StartNew();do{Application.DoEvents();Thread.Sleep(6);}while(timer.ElapsedMilliseconds<ms);Application.DoEvents();}

 static readonly Assembly target=Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"DJI_Mic_Mini_Battery_v1.1.0.exe"));
 static readonly Type panelType=target.GetType("PanelMini",true);
 static int Rank(int v){return (int)panelType.GetMethod("Rank",BindingFlags.Public | BindingFlags.Static).Invoke(null,new object[]{v});}
 static Form NewPanel(EventWaitHandle signal){return (Form)Activator.CreateInstance(panelType,inst,null,new object[]{signal,false},null);}
 class R{object data;public R(object x){data=x;}
 public bool linked{get{return(bool)Field(data,"linked");}} public string info{get{return(string)Field(data,"info");}}
 public int[] value{get{return(int[])Field(data,"value");}}
 public bool[] charging{get{return(bool[])Field(data,"charging");}}
 public int Min{get{return(int)data.GetType().GetProperty("Min").GetValue(data,null);}}}
 class D{object decoder=Activator.CreateInstance(target.GetType("Decoder",true),true);
 public R Feed(byte[] b,int c){object result=decoder.GetType().GetMethod("Feed").Invoke(decoder,new object[]{b,c});return result==null?null:new R(result);}}

 static void Core(){
 var alerts=panelType.GetMethod("CriticalAlerts",BindingFlags.NonPublic|BindingFlags.Static);
 bool[] seen=new bool[2];
 Func<int,int,bool,int> step=delegate(int x,int y,bool charging){
 object rr=Activator.CreateInstance(target.GetType("Reading",true),inst,null,new object[]{"test",true},null);
 var values=(int[])Field(rr,"value");values[0]=x;values[1]=y;((bool[])Field(rr,"charging"))[0]=charging;
 return (int)alerts.Invoke(null,new object[]{rr,seen});
 };
 Check(step(20,-1,false)==0&&step(5,-1,false)==1&&step(5,20,false)==0,"Only first critical reading alerts");
 Check(step(-1,0,false)==0&&step(5,5,false)==2,"Reconnect does not repeat TX1, TX2 independent");
 Check(step(20,20,false)==0&&step(5,5,false)==3,"Both critical after recovery");
 Check(step(55,20,false)==0&&step(5,0,true)==0&&step(5,0,false)==1,"Charging suppresses alert until unplugged");
 byte[] pair=Hex("5576000000000000005b030300000000000000000000000000000000000000000000000000000000000000000000000000000000000100000000000a00000000000000000000000000000000000000000000000000020000000000180000000000000000000000000000000000000000000000008b29"), none=Hex("5536000000000000005b0303000000000000000000000000000000000000000000000000000000000000000000000000000000005102"),invalid=Hex("5576000000000000005b03030000000000000000000000000000000000000000000000000000000000000000000000000000000000090000000000040000000000000000000000000000000000000000000000000002000000000004000000000000000000000000000000000000000000000000c3a9"),unknown=Hex("5556000000000000005b0303000000000000000000000000000000000000000000000000000000000000000000000000000000000001000000000000000000000000000000000000000000000000000000000000577d");
 var decoder=new D();var a=new List<byte>{0x99,0x55,0xee};a.AddRange(new ArraySegment<byte>(pair,0,45));Check(decoder.Feed(a.ToArray(),a.Count)==null,"fragment without full frame is ignored");
 a.Clear();a.AddRange(new ArraySegment<byte>(pair,45,pair.Length-45)); var r=decoder.Feed(a.ToArray(),a.Count);
 Check(r!=null && r.linked && r.value[0]==85 && r.value[1]==20 && r.charging[0] && !r.charging[1],"fragmented dual transmitter frame decoded");
 Check(r.Min==20,"tray minimum follows lower known reading");Check(r.info=="Receiver (RX) connected","decoded connected status translated");
 byte[] corrupt=(byte[])pair.Clone();corrupt[59]^=1;Check(decoder.Feed(corrupt,corrupt.Length)==null,"damaged checksum rejected");
 a.Clear();a.AddRange(pair);a.AddRange(none);r=decoder.Feed(a.ToArray(),a.Count);
 Check(r.linked && r.value[0]==-1 && r.value[1]==-1,"latest frame wins and clears disconnected slots");Check(r.info=="Receiver (RX) connected; turn on TX","receiver without TX displays English message");
 r=decoder.Feed(invalid,invalid.Length);Check(r.linked && r.value[0]==-1 && r.value[1]==100,"unknown transmitter ID cannot mask another valid reading");
 r=decoder.Feed(unknown,unknown.Length);Check(r.linked && r.value[0]==0 && r.value[1]==-1 && Rank(r.value[0])==0,"missing level does not turn into a percentage");Check((string)panelType.GetMethod("Tip",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{0})=="No data","raw zero remains unknown, never Empty");
 int[] vs={-1,0,5,20,40,55,70,85,100,99};int[] want={0,0,1,2,3,3,4,4,5,0};
 for(int i=0;i<vs.Length;i++)if(Rank(vs[i])!=want[i])throw new Exception("bad battery band");
 Check(true,"all seven decoded estimates map to five requested status groups; arbitrary unknown stays unknown");
 using(var bitmap=new Bitmap(100,50))using(var graphics=Graphics.FromImage(bitmap)){
 var draw=panelType.GetMethod("Battery",BindingFlags.NonPublic|BindingFlags.Static);
 var segments=panelType.GetMethod("Segments",BindingFlags.NonPublic|BindingFlags.Static);
 var sum=target.GetType("Decoder",true).GetMethod("Sum",BindingFlags.Public|BindingFlags.Static);
 int[] expected={0,100,85,70,55,40,20,5};
 Color rawUnknown=Color.Empty;
 for(int code=0;code<=7;code++){
 byte[] packet=(byte[])pair.Clone();packet[59]=(byte)((packet[59]&~0x1c)|(code<<2));
 int crc=(int)sum.Invoke(null,new object[]{new List<byte>(packet),0,packet.Length-2,0x3692});
 packet[packet.Length-2]=(byte)crc;packet[packet.Length-1]=(byte)(crc>>8);
 R reading=new D().Feed(packet,packet.Length);
 int count=code==0?0:8-code;
 Check(reading!=null&&reading.linked&&reading.value[0]==expected[code]&&(int)segments.Invoke(null,new object[]{reading.value[0]})==count,"valid decoder raw "+code+" maps to "+count+" segments");
 graphics.Clear(Color.Transparent);draw.Invoke(null,new object[]{graphics,reading.value[0],0f,0f});
 bool exact=true;for(int j=0;j<7;j++){Color col=bitmap.GetPixel(8+10*j,12);bool lit=col.A>180;if(lit!=(j<count))exact=false;}
 Check(exact,"rendered raw "+code+" has exactly "+count+" of seven filled segments");
 if(code==0)rawUnknown=bitmap.GetPixel(8,12);
 }
 graphics.Clear(Color.Transparent);draw.Invoke(null,new object[]{graphics,-1,0f,0f});
 bool empty=true;for(int j=0;j<7;j++)empty&=bitmap.GetPixel(8+10*j,12).A<100;
 Check(empty&&bitmap.GetPixel(8,12).ToArgb()!=rawUnknown.ToArgb(),"disconnected has zero filled segments and distinct muted style from unknown raw zero");
 }
 }
 static string ExpectedStatus(int v,bool linked){
 if(v<0)return linked?"Not connected":"No data";
 switch(v){case 100:return "Full 100%";case 85:case 70:return "High \u2248"+v+"%";
 case 55:case 40:return "Medium \u2248"+v+"%";case 20:return "Low \u224820%";case 5:return "Critical low \u22485%";
 default:return "No data";}
 }
 static void TrayTooltipTests(){
 var rt=target.GetType("Reading",true);var tip=panelType.GetMethod("TrayTooltip",BindingFlags.NonPublic|BindingFlags.Static);
 int[] estimates={-1,0,5,20,40,55,70,85,100};int checkedCount=0,maxLength=0;
 Func<int,int,bool,string> format=delegate(int a,int b,bool linked){
 object reading=Activator.CreateInstance(rt,inst,null,new object[]{"test",linked},null);int[] values=(int[])Field(reading,"value");values[0]=a;values[1]=b;
 return (string)tip.Invoke(null,new object[]{reading});
 };
 foreach(bool linked in new[]{false,true})foreach(int a in estimates)foreach(int b in estimates){
 string actual=format(a,b,linked);maxLength=Math.Max(maxLength,actual.Length);
 string aExpected=ExpectedStatus(a,linked),bExpected=ExpectedStatus(b,linked);
 Func<string,string,bool> contains=delegate(string tx,string state){
 return actual.Contains(tx+state)||actual.Contains(tx+state.Replace("Critical low","Crit low"))||
 actual.Contains(tx+state.Replace("Not connected","Offline"));
 };
 if(actual.Length>63||!actual.StartsWith("DJI Mic Mini Battery v1.1")||actual.Contains("Lower bound")||actual.Contains("Approx.")||
 !contains("TX1 ",aExpected)||!contains("TX2 ",bExpected))throw new Exception("Invalid tray tooltip: "+actual+" ("+actual.Length+")");
 checkedCount++;
 }
 Check(checkedCount==162,"all 162 combination and connection-state tooltips fit; no truncation; full title and both TX values/statuses");
 Check(format(85,-1,true)=="DJI Mic Mini Battery v1.1 | TX1 High \u224885% | TX2 Not connected","user's preferred tooltip wording matches exactly");
 Console.WriteLine("Longest generated tray tooltip: "+maxLength+" chars");
 }
 static void DockGeometry(){
 var method=panelType.GetMethod("DockLocation",BindingFlags.NonPublic|BindingFlags.Static);
 var outer=new Rectangle(1492,662,360,291);
 var visible=new Rectangle(1494,662,356,289);
 var work=new Rectangle(0,0,1920,1040);
 var anchor=(Point)method.Invoke(null,new object[]{work,outer,visible});
 Check(anchor==new Point(1562,751),"physical DWM compensation aligns the measured 2px invisible borders to work edge");
 var outer2=new Rectangle(-1000,100,540,435);var frame2=new Rectangle(-996,100,532,431);var work2=new Rectangle(-1920,0,1920,1040);
 anchor=(Point)method.Invoke(null,new object[]{work2,outer2,frame2});
 Check(anchor==new Point(-536,609),"compensation supports negative monitor coordinates and larger DPI border");
 anchor=(Point)method.Invoke(null,new object[]{work,outer,Rectangle.Empty});
 Check(anchor==new Point(1560,749),"missing or invalid compositor frame falls back to nominal zero margin");
 anchor=(Point)method.Invoke(null,new object[]{work,outer,new Rectangle(-9999,-9999,100,100)});
 Check(anchor==new Point(1560,749),"stale offscreen DWM rectangle rejected");
 }
 static void AppIconTests(){
 using(var stream=target.GetManifestResourceStream("MicMini.BatteryLogo.ico")){
 Check(stream!=null,"original battery ICO embedded as managed application resource");
 using(var file=File.OpenRead(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"..\assets\BatteryLogo.ico"))){
 using(var a=System.Security.Cryptography.SHA256.Create())using(var b=System.Security.Cryptography.SHA256.Create()){
 Check(Convert.ToBase64String(a.ComputeHash(stream))==Convert.ToBase64String(b.ComputeHash(file)),"embedded ICO matches delivered multiresolution source byte-for-byte");
 }
 }
 stream.Position=0;using(var rd=new BinaryReader(stream,System.Text.Encoding.UTF8,true)){
 Check(rd.ReadUInt16()==0&&rd.ReadUInt16()==1&&rd.ReadUInt16()==9,"ICO contains nine distinct native size frames");
 int[] sizes={16,20,24,32,40,48,64,128,256};bool ok=true;
 for(int i=0;i<9;i++){int x=rd.ReadByte(),y=rd.ReadByte();ok&=(x==0?256:x)==sizes[i]&&(y==0?256:y)==sizes[i];rd.ReadBytes(14);}
 Check(ok,"multi-resolution frames cover 16 through 256 pixels");
 }
 stream.Position=0;using(var ico=new Icon(stream,new Size(16,16)))using(var b=ico.ToBitmap()){
 int green=0;for(int y=0;y<b.Height;y++)for(int x=0;x<b.Width;x++){Color c=b.GetPixel(x,y);if(c.G>140&&c.G>c.R+50&&c.G>c.B+20&&c.A>100)green++;}
 Check(b.Width==16&&b.Height==16&&b.GetPixel(0,0).A<20&&green>18,"16px static battery logo is transparent and visibly green");
 }
 }
 using(var native=Icon.ExtractAssociatedIcon(target.Location))using(var bmp=native.ToBitmap()){
 int green=0;for(int y=0;y<bmp.Height;y++)for(int x=0;x<bmp.Width;x++){Color c=bmp.GetPixel(x,y);if(c.G>140&&c.G>c.R+50&&c.G>c.B+20&&c.A>100)green++;}
 Check(green>18,"Windows extracts the green battery logo from the actual executable Win32 icon resource");
 }
 }
 [StructLayout(LayoutKind.Sequential)] struct NativeIconInfo{
 [MarshalAs(UnmanagedType.Bool)]public bool icon;public uint x,y;public IntPtr mask,color;
 }
 [StructLayout(LayoutKind.Sequential)] struct NativeBitmap{
 public int type,width,height,widthBytes;public ushort planes,bitsPixel;public IntPtr bits;
 }
 [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out NativeIconInfo ii);
 [DllImport("gdi32.dll",EntryPoint="GetObjectW")] static extern int GetObject(IntPtr handle,int count,out NativeBitmap bmp);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
 static Size HiconSize(Icon ico){
 NativeIconInfo ii;if(!GetIconInfo(ico.Handle,out ii))throw new Exception("GetIconInfo failed");
 try{NativeBitmap b;if(ii.color==IntPtr.Zero||GetObject(ii.color,Marshal.SizeOf(typeof(NativeBitmap)),out b)==0)throw new Exception("Cannot read icon color bitmap");return new Size(b.width,b.height);}
 finally{if(ii.color!=IntPtr.Zero)DeleteObject(ii.color);if(ii.mask!=IntPtr.Zero)DeleteObject(ii.mask);}
 }
 static bool White(Color c){return c.ToArgb()==Color.White.ToArgb();}
 static void IconTests(){
 var text=panelType.GetMethod("TrayNumber",BindingFlags.NonPublic|BindingFlags.Static);
 var build=panelType.GetMethod("BuildTrayBitmap",BindingFlags.NonPublic|BindingFlags.Static);
 var buildAt=panelType.GetMethod("BuildTrayBitmapAt",BindingFlags.NonPublic|BindingFlags.Static);
 int[] estimates={0,5,20,40,55,70,85,100};string[] labels={"?","5","20","40","55","70","85","100"};
 bool good=true;for(int i=0;i<labels.Length;i++)good&=(string)text.Invoke(null,new object[]{estimates[i]})==labels[i];
 Check(good,"tray numerals are all seven decoded estimates; unknown is not a number and full alone is 100");
 int native=Math.Max(16,Math.Min(64,SystemInformation.SmallIconSize.Width));
 using(var sample=(Bitmap)build.Invoke(null,new object[]{85}))Check(sample.Size==new Size(native,native),"default rendered bitmap uses actual native small-icon dimensions "+native);
 using(var sheet=new Bitmap(8*100,100))
 using(var canvas=Graphics.FromImage(sheet)){
 canvas.Clear(Color.FromArgb(25,25,25));
 for(int i=0;i<8;i++)using(var small=(Bitmap)buildAt.Invoke(null,new object[]{estimates[i],16})){
 Check(small.GetPixel(0,0).A==0&&small.GetPixel(8,0).A==255,"dynamic "+labels[i]+" icon has fully transparent corners and sharp terminal at 16px");
 int columns=0;bool old=false;int count=0,xmin=16,xmax=-1,ymin=16,ymax=-1;bool opaque=true;
 for(int x=0;x<16;x++){bool white=false;for(int y=0;y<16;y++){Color c=small.GetPixel(x,y);opaque&=(c.A==0||c.A==255);if(White(c)){white=true;count++;xmin=Math.Min(xmin,x);xmax=Math.Max(xmax,x);ymin=Math.Min(ymin,y);ymax=Math.Max(ymax,y);}}if(white&&!old)columns++;old=white;}
 Check(opaque&&count>0&&columns==labels[i].Length&&ymin==5&&ymax==13&&xmin>=1&&xmax<=14&&Math.Abs(xmin-(15-xmax))<=1,"native "+labels[i]+" has crisp opaque pixel strokes, centered, same baseline, no border overlap");
 if(labels[i]=="85"){
 bool symmetrical=true;for(int y=5;y<=13;y++)for(int x=0;x<5;x++)symmetrical&=White(small.GetPixel(xmin+x,y))==White(small.GetPixel(xmin+4-x,y));
 Check(symmetrical,"8 of 85 has symmetrical pixel strokes");
 }
 canvas.DrawImageUnscaled(small,i*100+10,5);
 canvas.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
 canvas.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.Half;
 canvas.DrawImage(small,new Rectangle(i*100+10,30,64,64),0,0,16,16,GraphicsUnit.Pixel);
 }
 sheet.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tray-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
 }
 foreach(int size in new[]{20,24,32,48})using(var b=(Bitmap)buildAt.Invoke(null,new object[]{85,size})){
 bool pure=true;for(int y=0;y<size;y++)for(int x=0;x<size;x++){int a=b.GetPixel(x,y).A;if(a!=0&&a!=255)pure=false;}
 Check(b.Size==new Size(size,size)&&pure,"native "+size+"px variant uses integer pixels without anti-aliased resampling");
 }
 }
 static void ChangeReading(Form panel,int a,int b,bool c){
 var receiver=Field(panel,"rx");Type rt=target.GetType("Reading",true);
 object reading=Activator.CreateInstance(rt,inst,null,new object[]{"Receiver (RX) connected",true},null);
 int[] vv=(int[])Field(reading,"value");vv[0]=a;vv[1]=b;((bool[])Field(reading,"charging"))[0]=c;
 F(receiver.GetType(),"current").SetValue(receiver,reading);
 panelType.GetMethod("RefreshState",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,null);
 }
 static void CompactLayout(Form panel){
 float scale=(float)Field(panel,"scale");
 Check(panel.ClientSize==new Size((int)(254*scale),(int)(185*scale)),"client 254x185 with footer removed and width unchanged");
 var receiver=Field(panel,"rx");Type rt=target.GetType("Reading",true);
 object reading=Activator.CreateInstance(rt,inst,null,new object[]{"Receiver (RX) connected",true},null);
 int[] r=(int[])Field(reading,"value");r[0]=100;r[1]=70;((bool[])Field(reading,"charging"))[0]=true;((bool[])Field(reading,"charging"))[1]=true;
 F(receiver.GetType(),"current").SetValue(receiver,reading);
 panelType.GetMethod("RefreshState",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,null);
 using(var b=new Bitmap(panel.ClientSize.Width,panel.ClientSize.Height))
 using(var g=Graphics.FromImage(b)){
 g.Clear(panel.BackColor);
 using(var p=new PaintEventArgs(g,new Rectangle(Point.Empty,b.Size)))panelType.GetMethod("OnPaint",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,new object[]{p});
 int x=(int)(8*scale),y1=(int)(48*scale),y2=(int)(120*scale);
 Color card=Color.FromArgb(32,42,55);
 Check(b.GetPixel(x,y1).ToArgb()==card.ToArgb()&&b.GetPixel(x,y2).ToArgb()==card.ToArgb(),"TX1 and TX2 cards moved upward and both remain fully inside content");
 Color dot=b.GetPixel((int)(14*scale),(int)(23*scale));
 Check(dot.ToArgb()==Color.FromArgb(43,210,113).ToArgb(),"connected RX dot exactly matches Full/High green RGB 43,210,113");
 int cardBottom=(int)(182*scale),padding=b.Height-cardBottom;
 Check(padding>=Math.Max(1,(int)(2*scale))&&padding<=Math.Max(5,(int)(5*scale))&&b.GetPixel(x,(int)(181*scale)).ToArgb()==card.ToArgb()&&b.GetPixel(x,(int)(183*scale)).ToArgb()==panel.BackColor.ToArgb(),"TX2 card fully rendered with only three px client bottom padding; no footer block");
 bool secondCharging=false;for(int y=(int)(165*scale);y<(int)(182*scale);y++)for(int xx=(int)(24*scale);xx<(int)(85*scale);xx++){Color col=b.GetPixel(xx,y);if(col.G>170&&col.B>110&&col.R<140){secondCharging=true;break;}}
 Check(secondCharging,"TX2 Charging text fully fits above compact bottom edge");
 b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"compact-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
 r[0]=85;r[1]=-1;((bool[])Field(reading,"charging"))[0]=false;
 g.Clear(panel.BackColor);using(var p2=new PaintEventArgs(g,new Rectangle(Point.Empty,b.Size)))panelType.GetMethod("OnPaint",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,new object[]{p2});
 b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"mockup-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
 object offline=Activator.CreateInstance(rt,inst,null,new object[]{"Receiver (RX) disconnected",false},null);
 F(receiver.GetType(),"current").SetValue(receiver,offline);panelType.GetMethod("RefreshState",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,null);
 g.Clear(panel.BackColor);using(var p3=new PaintEventArgs(g,new Rectangle(Point.Empty,b.Size)))panelType.GetMethod("OnPaint",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,new object[]{p3});
 Color offlineDot=b.GetPixel((int)(14*scale),(int)(23*scale));
 Check(offlineDot.ToArgb()==Color.Orange.ToArgb(),"disconnected/no-data RX dot remains orange, not falsely green");
 b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"rx-offline-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
 }
 }
 [StructLayout(LayoutKind.Sequential)] struct TITLEBARINFOEX {
 public int cb;public RECT bar;
 [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public int[] state;
 [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public RECT[] buttons;
 }
 [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int message,IntPtr wp,ref TITLEBARINFOEX lp);
 static void CheckWidth(Form panel){
 var flags=BindingFlags.NonPublic|BindingFlags.Static;
 var fmt=panelType.GetMethod("ApproxPercent",flags);int[] vals={5,20,40,55,70,85,100};string[] ranges=Array.ConvertAll(vals,k=>(string)fmt.Invoke(null,new object[]{k}));Check(String.Join("|",ranges)=="\u22485%|\u224820%|\u224840%|\u224855%|\u224870%|\u224885%|100%","all seven estimates formatted with approximate marker except Full");
 string[] labels=(string[])panelType.GetField("names",flags).GetValue(null);Check(String.Join("|",labels)=="Charge unknown|Critical low|Low|Medium|High|Full","all battery level labels exactly match English request");
 using(var b=new Bitmap(254,229))using(var g=Graphics.FromImage(b))
 using(var rangeFont=new Font("Segoe UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
 using(var stateFont=new Font("Segoe UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
 using(var normalFont=new Font("Segoe UI",13,FontStyle.Regular,GraphicsUnit.Pixel)){
 float longest=0;foreach(string r in ranges)longest=Math.Max(longest,g.MeasureString(r,rangeFont).Width);
 float charging=g.MeasureString("Charging",normalFont).Width;
 float longestLabel=0;foreach(string label in labels)longestLabel=Math.Max(longestLabel,g.MeasureString(label,stateFont).Width);
 string[] statuses={"Receiver (RX) connected","Receiver (RX) connected; turn on TX","Searching for receiver (RX)...","USB access denied","USB device list error: 4294967295","MI_06 missing: reconnect USB","Connect receiver (RX) via USB","Reconnect receiver (RX)","WinUSB required: MI_06 (code 28)","MI_06 error: code 9999","WinUSB path missing: MI_06","USB busy or access denied","USB access error: 2147483647","WinUSB error: 2147483647","USB timeout error","Receiver (RX): waiting for data...","Receiver (RX) disconnected","USB read error: 2147483647","Receiver (RX): no data","Receiver (RX): no data; reconnecting..."};
 float statusMax=0;using(var sf=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel))foreach(string status in statuses)statusMax=Math.Max(statusMax,g.MeasureString(status,sf).Width);
 
 Console.WriteLine("Measured range max="+longest+" charging="+charging+" label max="+longestLabel+" status max="+statusMax);
 float tx=g.MeasureString("TX 1",rangeFont).Width;Console.WriteLine("TX label width="+tx);Check(98+tx<138&&138+longest<247-4&&24+charging<94,"TX label followed immediately by longest range; charging fits below battery");
 Check(98+longestLabel<247-2&&98+g.MeasureString("Not connected",stateFont).Width<247-2&&98+g.MeasureString("No data",stateFont).Width<247-2 ,"longest English battery label, disconnected label and no data fit compact width"); using(var sf=new Font("Segoe UI",14,FontStyle.Regular,GraphicsUnit.Pixel))using(var format=new StringFormat(StringFormat.GenericDefault)){format.Trimming=StringTrimming.Word;foreach(string status in statuses){int chars,lines;g.MeasureString(status,sf,new SizeF(178,36),format,out chars,out lines);if(chars!=status.Length||lines>2)throw new Exception("long receiver status does not fit: "+status+" chars="+chars+" lines="+lines);}Check(true,"every long receiver state fits in two lines and ends before the About button");}
 }
 var tb=new TITLEBARINFOEX();tb.cb=Marshal.SizeOf(typeof(TITLEBARINFOEX));tb.state=new int[6];tb.buttons=new RECT[6];
 SendMessage(panel.Handle,0x33f,IntPtr.Zero,ref tb);
 int left=tb.bar.l+24,right=tb.buttons[2].l;
 int measured=TextRenderer.MeasureText(panel.Text,SystemFonts.CaptionFont).Width;
 Console.WriteLine("Caption native bar "+tb.bar.Rect()+" minimize "+tb.buttons[2].Rect()+" measured text="+measured+" available="+(right-left));
 if(right>left)Check(tb.buttons[2].Rect().Width>0&&tb.buttons[3].Rect().Width>0&&tb.buttons[5].Rect().Width>0&&tb.buttons[2].l<tb.buttons[3].l&&tb.buttons[3].l<tb.buttons[5].l,"native minimize, dock and close buttons remain intact; narrow title is system-ellipsized");
 else Check(panel.Width>=3*SystemInformation.CaptionButtonSize.Width+24,"all three titlebar buttons fit compact native window");
 }
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr h,int index);
 static IntPtr NativeTip(Form panel){
 Form hint=Field(panel,"titleHint") as Form;
 return hint!=null&&!hint.IsDisposed&&hint.IsHandleCreated&&IsWindowVisible(hint.Handle)?hint.Handle:IntPtr.Zero;
 }
 static IntPtr MouseLParam(Point p){return new IntPtr(unchecked((int)((uint)(ushort)p.X|((uint)(ushort)p.Y<<16))));}
 static void CaptionTooltip(Form panel){
 object[] args={Rectangle.Empty,Rectangle.Empty};
 var method=panelType.GetMethod("TryTitleArea",BindingFlags.NonPublic|BindingFlags.Instance);
 Check((bool)method.Invoke(panel,args),"native caption text rectangle resolved");
 Rectangle text=(Rectangle)args[0],bar=(Rectangle)args[1];Point at=new Point(text.Left+text.Width/2,text.Top+text.Height/2);
 Console.WriteLine("Caption text region="+text+" bar="+bar);
 SendMessage(panel.Handle,0xA0,new IntPtr(2),MouseLParam(at));Check(((System.Windows.Forms.Timer)Field(panel,"titleHover")).Enabled,"native WM_NCMOUSEMOVE over title schedules hover");
 SendMessage(panel.Handle,0x2a2,IntPtr.Zero,IntPtr.Zero);Pump(50);
 // The private desktop is not the physical input desktop. Exercise the timer via the same handler,
 // with explicitly simulated nonclient leave, avoiding real cursor movement or spontaneous OS leave.
 Action hover=delegate{F(panelType,"titleTracking").SetValue(panel,true);panelType.GetMethod("TrackTitleHover",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,new object[]{at});};
 IntPtr foreground=GetForegroundWindow();
 hover();Pump(240);Console.WriteLine("after 240 pending="+((System.Windows.Forms.Timer)Field(panel,"titleHover")).Enabled+" tracking="+Field(panel,"titleTracking"));Check(!(bool)Field(panel,"titleTipVisible")&&NativeTip(panel)==IntPtr.Zero,"caption tooltip respects 500ms hover delay");
 Pump(440);Form hint=Field(panel,"titleHint") as Form;IntPtr popup=NativeTip(panel);
 Console.WriteLine("TOOLTIP FLAG="+Field(panel,"titleTipVisible")+" HWND="+popup+" label="+(hint==null?"":hint.Text));
 Check((bool)Field(panel,"titleTipVisible")&&popup!=IntPtr.Zero&&hint!=null&&IsWindowVisible(popup),"actual visible nonactivating tooltip-style window appears after hover");
 Check(hint.Text==panel.Text&&hint.Text=="DJI Mic Mini Battery v1.1","normal tooltip contains only complete product and version");
 RECT r;Check(GetWindowRect(popup,out r),"native tooltip window rectangle available");
 var frame=r.Rect();var work=Screen.FromPoint(at).WorkingArea;Console.WriteLine("Tooltip rect="+frame+" work="+work+" title="+bar);
 Check(frame.Left>=work.Left&&frame.Right<=work.Right&&frame.Top>=work.Top&&frame.Bottom<=bar.Top,"tooltip is above caption and within working area");
 Check(GetForegroundWindow()==foreground,"tooltip does not activate or steal focus");
 int ex=GetWindowLong(popup,-20);
 Check((ex&0x08000000)!=0&&(ex&0x20)!=0&&SendMessage(popup,0x84,IntPtr.Zero,MouseLParam(new Point(frame.Left+2,frame.Top+2))).ToInt64()==-1&&SendMessage(popup,0x21,IntPtr.Zero,IntPtr.Zero).ToInt64()==3,"native no-activate and transparent hit-test flags verified");
 SendMessage(panel.Handle,0x2a2,IntPtr.Zero,IntPtr.Zero);Pump(80);
 Check(!(bool)Field(panel,"titleTipVisible")&&NativeTip(panel)==IntPtr.Zero,"native nonclient leave hides tooltip");
 SendMessage(panel.Handle,0xA0,new IntPtr(3),MouseLParam(new Point(bar.Left+5,at.Y)));Pump(650);Check(!(bool)Field(panel,"titleTipVisible")&&NativeTip(panel)==IntPtr.Zero,"system icon hover never shows title tooltip");
 SendMessage(panel.Handle,0xA0,new IntPtr(20),MouseLParam(new Point(bar.Right-5,at.Y)));Pump(650);Check(!(bool)Field(panel,"titleTipVisible")&&NativeTip(panel)==IntPtr.Zero,"close-button hover never shows title tooltip");
 hover();Pump(650);Check(NativeTip(panel)!=IntPtr.Zero,"tooltip can reopen on next title hover");
 SendMessage(panel.Handle,0x1f,IntPtr.Zero,IntPtr.Zero);Pump(70);Check(NativeTip(panel)==IntPtr.Zero&&!(bool)Field(panel,"titleTipVisible"),"cancel-mode hides tooltip before drag/click");
 hover();Pump(100);SendMessage(panel.Handle,0x2a2,IntPtr.Zero,IntPtr.Zero);Pump(550);Check(NativeTip(panel)==IntPtr.Zero,"leaving caption before delay cancels pending popup");
 hover();Pump(650);panel.Hide();Pump(80);Check(NativeTip(panel)==IntPtr.Zero&&!(bool)Field(panel,"titleTipVisible"),"hiding panel removes title tooltip");
 panel.Show();Pump(100);
 }
 static bool Normal(Form f){return f.Visible&&f.WindowState==FormWindowState.Normal;}

 static void AboutTests(Form panel){
 var button=(Button)Field(panel,"aboutButton");var size=panel.ClientSize;
 Check(button.Visible&&button.Enabled&&button.TabStop&&button.AccessibleName=="About DJI Mic Mini Battery","About icon is visible, accessible and keyboard focusable");
 float scale=(float)Field(panel,"scale");
 Check(button.Left>=228*scale-1&&button.Right<=247*scale&&button.Top>=5*scale&&button.Bottom<=25*scale&&button.Left>224*scale&&panel.GetChildAtPoint(new Point(button.Left+button.Width/2,button.Top+button.Height/2))==button,"About icon is hit-testable at extreme upper right and clear of all receiver text and TX cards");
 ChangeReading(panel,85,-1,false);
 using(var screenshot=new Bitmap(panel.Width,panel.Height)){
 panel.DrawToBitmap(screenshot,new Rectangle(0,0,panel.Width,panel.Height));
 screenshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"about-button-preview.png"),System.Drawing.Imaging.ImageFormat.Png);
 }
 bool saw=false,looked=false,closed=false,fit=false,credit=false,name=false,version=false,author=false,repo=false;
 string expected=(string)panelType.GetField("RepositoryUrl",BindingFlags.NonPublic|BindingFlags.Static).GetRawConstantValue();
 using(var watch=new System.Windows.Forms.Timer{Interval=100}){
 int ticks=0;
 watch.Tick+=delegate{
 ticks++;
 foreach(Form dlg in Application.OpenForms){
 if(dlg.Text!="About DJI Mic Mini Battery")continue;
 saw=dlg.Visible&&dlg.Modal&&dlg.Owner==panel;var stack=dlg.Controls[0] as TableLayoutPanel;
 if(stack!=null){
 name=stack.GetControlFromPosition(0,0).Text=="DJI Mic Mini Battery";
 version=stack.GetControlFromPosition(0,1).Text=="Version 1.1";
 author=stack.GetControlFromPosition(0,2).Text=="By VinceSharmuta";
 var link=stack.GetControlFromPosition(0,3) as LinkLabel;
 repo=link!=null&&link.Links.Count>0&&(string)link.Links[0].LinkData==expected&&(expected.Length==0||link.Text==expected);
 credit=stack.GetControlFromPosition(0,4).Text=="Protocol reference: Hogan (MIT)";
 var upstream=stack.GetControlFromPosition(0,5) as LinkLabel;
 credit=credit&&upstream!=null&&upstream.Text=="https://github.com/hogancv/dji-mic-mini-monitor"&&(string)upstream.Links[0].LinkData==upstream.Text;
 var close=stack.GetControlFromPosition(0,6) as Button;
 fit=true;
 foreach(Control c in stack.Controls){if(!stack.ClientRectangle.Contains(c.Bounds)||c.Height<=0)fit=false;}
 fit&=close!=null&&close.Height>=20&&close.Bottom<=stack.Height-4;
 if(link!=null){using(var g=link.CreateGraphics()){fit&=TextRenderer.MeasureText(g,link.Text,link.Font,new Size(Int32.MaxValue,Int32.MaxValue),TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width<=link.Width+5;}}
 using(var screenshot=new Bitmap(dlg.Width,dlg.Height)){dlg.DrawToBitmap(screenshot,new Rectangle(0,0,dlg.Width,dlg.Height));screenshot.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"about-preview.png"),System.Drawing.Imaging.ImageFormat.Png);}
 looked=true;watch.Stop();if(close!=null){close.PerformClick();closed=true;}else dlg.Close();return;
 }
 if(ticks>20){watch.Stop();dlg.Close();return;}
 }
 if(ticks>20){watch.Stop();}
 };
 watch.Start();button.PerformClick();watch.Stop();
 }
 Check(saw&&looked&&name&&version&&author&&repo&&credit,"information button opens actual modal About with version, author, GitHub link and upstream credit");
 Check(fit&&closed&&Application.OpenForms.Count==1,"About contents fit and actual Close button dismisses the modal");
 Check(panel.ClientSize==size&&Normal(panel)&&panel.Icon!=null,"About closure preserves main layout, window and battery icon");
 }

 static void UI(){
 Application.EnableVisualStyles();
 using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset))
 using(var panel=NewPanel(signal)){
 panel.Show();Pump(100);Check(panel.Text.Contains("DJI Mic Mini Battery")&&panel.Text.Contains("v1.1"),"final product and version in title");CompactLayout(panel);CheckWidth(panel);CaptionTooltip(panel);AboutTests(panel);
 var bell=(Button)Field(panel,"bell");var testAlert=(ToolStripMenuItem)Field(panel,"testAlert");
 Check(testAlert.Enabled&&bell.Right<=((Button)Field(panel,"aboutButton")).Left,"Bell enabled and next to About");
 bell.PerformClick();Check(!testAlert.Enabled&&bell.AccessibleName.EndsWith("off"),"Mute disables notifications");
 bell.PerformClick();Check(testAlert.Enabled&&bell.AccessibleName.EndsWith("on"),"Bell restores notifications");
 var mainIcon=panel.Icon;Check(mainIcon!=null&&Object.ReferenceEquals(mainIcon,Field(panel,"appIcon")),"actual window uses its static battery Icon");Check(SendMessage(panel.Handle,0x7f,new IntPtr(0),IntPtr.Zero)!=IntPtr.Zero||SendMessage(panel.Handle,0x7f,new IntPtr(1),IntPtr.Zero)!=IntPtr.Zero,"native window icon assigned");
 var tray=(NotifyIcon)Field(panel,"tray");NativeWindow nw=null;
 foreach(FieldInfo f in typeof(NotifyIcon).GetFields(inst)){if(typeof(NativeWindow).IsAssignableFrom(f.FieldType)){nw=(NativeWindow)f.GetValue(tray);if(nw!=null)break;}}
 if(nw==null || nw.Handle==IntPtr.Zero)throw new Exception("No WinForms NotifyIcon native handle");
 int callback=0x800;
 foreach(FieldInfo f in typeof(NotifyIcon).GetFields(BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)){
 if(f.IsLiteral&&f.FieldType==typeof(int)&&f.Name.IndexOf("TRAYMOUSE",StringComparison.OrdinalIgnoreCase)>=0){callback=(int)f.GetRawConstantValue();break;}}
 Console.WriteLine("notify callback="+callback);
 int left=0,doubles=0;tray.MouseClick+=delegate(object x,MouseEventArgs ev){if(ev.Button==MouseButtons.Left){left++;if(left<4)Console.WriteLine("left MouseClick.Clicks="+ev.Clicks);}};tray.MouseDoubleClick+=delegate(object x,MouseEventArgs ev){if(ev.Button==MouseButtons.Left)doubles++;};
 Action<int> send=delegate(int msg){SendMessage(nw.Handle,callback,IntPtr.Zero,new IntPtr(msg));};
 Action single=delegate{send(0x201);send(0x202);};Action dbl=delegate{single();send(0x203);send(0x202);Pump(25);};
 int interval=SystemInformation.DoubleClickTime+155;
 panel.Hide();dbl();Pump(interval);Check(left==1&&doubles==1,"native tray message sequence fires real WinForms MouseClick + MouseDoubleClick");
 Check(Normal(panel),"double-click restores hidden window and does not re-hide");
 dbl();Pump(interval);Check(Normal(panel),"double-click never hides an already visible window");
 panel.WindowState=FormWindowState.Minimized;Pump(35);Check(!panel.Visible,"minimize hides to tray");
 dbl();Pump(interval);Check(Normal(panel),"double-click restores minimized window to Normal");
 single();Pump(interval);Check(Normal(panel),"single click never hides visible panel"); panel.Hide();
 single();Pump(100);Check(Normal(panel),"single click immediately opens hidden panel"); panel.Hide(); send(0x202);Pump(100);Check(Normal(panel),"mouse-up alone restores hidden window");
 panel.Close();Pump(25);Check(!panel.Visible&&!panel.IsDisposed,"X retains tray app");
 dbl();Pump(interval);Check(Normal(panel),"double-click restores from X");
 panel.TopMost=true;panel.Hide();dbl();Pump(interval);Check(panel.TopMost&&Normal(panel),"restore preserves always-on-top preference");
 panel.TopMost=false;panel.Location=new Point(-50000,-50000);panel.Hide();dbl();Pump(interval);Check(Screen.FromControl(panel).WorkingArea.IntersectsWith(panel.Bounds),"orphaned off-screen window returns to usable screen");
 var menu=(ContextMenuStrip)Field(panel,"menu");Check(menu.Items[0].Text=="Open DJI Mic Mini Battery"&&menu.Items[1].Text=="Always on top"&&menu.Items[2].Text=="Pin bottom-right"&&menu.Items[menu.Items.Count-1].Text=="Exit","all tray menu labels translated");panel.Hide();((ToolStripMenuItem)menu.Items[0]).PerformClick();Pump(60);Check(Normal(panel),"Show menu action restores");
 panel.Hide();signal.Set();Pump(450);Check(Normal(panel),"existing-instance wake signal restores within refresh tick");
 // Repeated fast reads / repeated foreground requests should leave a single usable window.
 for(int i=0;i<7;i++)dbl();Pump(interval);Check(Normal(panel),"rapid consecutive double clicks leave form visible");
 var screens=Screen.AllScreens;Console.WriteLine("Monitors in test desktop="+screens.Length);
 foreach(var mon in screens)Console.WriteLine(mon.DeviceName+" "+mon.WorkingArea);
 var current=screens[screens.Length-1];var work=current.WorkingArea;var size=panel.Size;var previousTopMost=panel.TopMost;
 panel.Location=new Point(work.Left+10,work.Top+10);Pump(50);
 Action middle=delegate{SendMessage(panel.Handle,0x112,new IntPtr(0xF030),IntPtr.Zero);Pump(80);};
 middle();Check(Flush(panel,work),"visible frame aligns with exact right/bottom working area edges on current monitor");Point pinned=panel.Location;
 Check(Normal(panel)&&panel.Size==size&&panel.Location==pinned&&(bool)Field(panel,"docked"),"middle button's native SC_MAXIMIZE pins compact window to current monitor work area");
 var di=(ToolStripMenuItem)Field(panel,"dockItem");
  Check(di.Checked&&di.Text=="Unpin window"&&panel.TopMost==previousTopMost&&panel.Text==((string)Field(panel,"normalTitle")),"docked mode is indicated by checked menu; title stays unchanged and always-on-top is preserved");
 object[] dockArgs={Rectangle.Empty,Rectangle.Empty};
 var tryTitle=panelType.GetMethod("TryTitleArea",BindingFlags.NonPublic|BindingFlags.Instance);
 Check((bool)tryTitle.Invoke(panel,dockArgs),"docked title text region still present");
 var ta=(Rectangle)dockArgs[0];F(panelType,"titleHoverPoint").SetValue(panel,new Point(ta.Left+ta.Width/2,ta.Top+ta.Height/2));
 panelType.GetMethod("ShowTitleTooltip",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,null);Pump(70);
 var dockHint=Field(panel,"titleHint") as Form;
 Check(dockHint!=null&&NativeTip(panel)!=IntPtr.Zero&&dockHint.Text=="DJI Mic Mini Battery v1.1","pinned tooltip displays only product and version, without suffix");
 panelType.GetMethod("CancelTitleTooltip",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(panel,null);Pump(50);
 panel.Location=new Point(work.Left+30,work.Top+30);Pump(100);
 Check(panel.Location==pinned,"docked window cannot be repositioned");
 SendMessage(panel.Handle,0x112,new IntPtr(0xF010),IntPtr.Zero);Pump(30);Check(panel.Location==pinned,"docked system Move command ignored");
 panel.WindowState=FormWindowState.Minimized;Pump(80);Check(!panel.Visible,"docked window still minimizes to tray");
 dbl();Pump(100);Check(Normal(panel)&&Flush(panel,work)&&panel.Location==pinned&&di.Checked,"double click restores docked window flush at same location");
 F(panelType,"dockDevice").SetValue(panel,"non-existent monitor");Pump(500);
 Check(panel.Location==pinned&&(string)Field(panel,"dockDevice")==current.DeviceName,"disappearing saved monitor falls back to surviving current monitor");
 middle();Check(!(bool)Field(panel,"docked")&&!di.Checked&&panel.Size==size,"second middle button click releases dock and preserves window size");
 Point free=new Point(work.Left+40,work.Top+40);panel.Location=free;Pump(100);Check(panel.Location==free,"undocked window can move freely");
 SendMessage(panel.Handle,0xA3,new IntPtr(2),IntPtr.Zero);Pump(60);Check(Normal(panel)&&!(bool)Field(panel,"docked"),"titlebar double click does not maximize or toggle pin");
 di.PerformClick();Pump(80);Check(panel.Location==pinned&&di.Checked,"tray menu offers equivalent pin action");
 di.PerformClick();Check(!di.Checked,"tray menu also unpins");
 if(screens.Length>1){
 var other=screens[0];var a2=other.WorkingArea;panel.Location=new Point(a2.Left+20,a2.Top+20);middle();
 Check(Flush(panel,a2),"visible frame aligns with exact working area edges on the other monitor");Point p2=panel.Location;
 Check(panel.Location==p2&&(string)Field(panel,"dockDevice")==other.DeviceName,"pin after moving to other monitor uses its own working area");
 middle();
 }
 ChangeReading(panel,100,85,false);var icon1=tray.Icon;int expectedNative=Math.Max(16,Math.Min(64,SystemInformation.SmallIconSize.Width));Check(icon1.Size==new Size(expectedNative,expectedNative)&&HiconSize(icon1)==new Size(expectedNative,expectedNative),"live NotifyIcon uses exact native HICON dimensions, not scaled 32px bitmap");
 Check((int)Field(panel,"lastIconRank")==4&&(int)Field(panel,"lastIconValue")==85&&tray.Text.Contains("TX2 High \u224885%")&&tray.Text.Contains("TX1 Full 100%")&&!tray.Text.Contains("Approx."),"two TXs use the smaller decoded estimate and approximate tooltip for both");
 ChangeReading(panel,85,100,true);Check(Object.ReferenceEquals(icon1,tray.Icon),"same minimum estimate reuses icon even when other reading or charging status changes");
 ChangeReading(panel,70,100,false);Check((int)Field(panel,"lastIconRank")==4&&(int)Field(panel,"lastIconValue")==70&&!Object.ReferenceEquals(icon1,tray.Icon)&&tray.Text.Contains("\u224870%"),"same High group redraws tray when 85 changes to 70");
 var icon2=tray.Icon;
 ChangeReading(panel,100,100,false);Check((int)Field(panel,"lastIconRank")==5&&(int)Field(panel,"lastIconValue")==100&&!Object.ReferenceEquals(icon2,tray.Icon),"confirmed Full redraws numeric 100");
 ChangeReading(panel,-1,0,false);Check((int)Field(panel,"lastIconRank")==0&&(int)Field(panel,"lastIconValue")==0&&tray.Text.Length<=63&&tray.Text.Contains("DJI Mic Mini Battery")&&tray.Text.Contains("TX1 Not connected")&&tray.Text.Contains("TX2 No data")&&!tray.Text.Contains("Approx."),"unknown readings show question mark, tooltip stays within NotifyIcon limit");
 ChangeReading(panel,85,-1,false);Check((int)Field(panel,"lastIconRank")==4&&(int)Field(panel,"lastIconValue")==85&&tray.Text=="DJI Mic Mini Battery v1.1 | TX1 High \u224885% | TX2 Not connected","one known TX uses exact preferred tray tooltip with absent TX");
 ChangeReading(panel,20,5,false);Check((int)Field(panel,"lastIconRank")==1&&(int)Field(panel,"lastIconValue")==5&&tray.Text.Contains("\u22485%")&&tray.Text.Contains("\u224820%"),"Critical low uses decoded estimate 5, never false zero");
 panel.Hide();dbl();Pump(100);Check(Normal(panel),"tray events still open the window after many icon replacements");Check(Object.ReferenceEquals(mainIcon,panel.Icon)&&!Object.ReferenceEquals(mainIcon,tray.Icon),"application/window icon remains static while tray estimate changes");
 ((ToolStripMenuItem)menu.Items[menu.Items.Count-1]).PerformClick();Pump(70);Check(panel.IsDisposed&&!tray.Visible,"Exit disposes window and removes test tray icon");
 }
 }

 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct SI{
 public int cb;public string reserved,desktop,title;public int x,y,cx,cy,xb,yb,attr,flags;public short show,cb2;public IntPtr p2,hIn,hOut,hErr;
 }
 [StructLayout(LayoutKind.Sequential)] struct PI{public IntPtr process,thread;public uint pid,tid;}
 [DllImport("kernel32",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcess(string app,System.Text.StringBuilder cmd,IntPtr psa,IntPtr tsa,bool inherit,int flags,IntPtr env,string cwd,ref SI si,out PI pi);
 [DllImport("kernel32",SetLastError=true)] static extern uint WaitForSingleObject(IntPtr handle,uint ms);
 [DllImport("kernel32",SetLastError=true)] static extern bool GetExitCodeProcess(IntPtr h,out uint code);
 [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
 [STAThread] static int Main(string[] args){
 string dir=AppDomain.CurrentDomain.BaseDirectory;string log=Path.Combine(dir,"isolated-v100-ui.log");
 if(args.Length==1 && args[0]=="--ui-child"){
 using(var w=new StreamWriter(log,false)){w.AutoFlush=true;Console.SetOut(w);
 try{UI();Console.WriteLine("UI TOTAL "+n);return 0;} catch(Exception e){Console.WriteLine(e);return 1;}}
 }
 try{Core();AppIconTests();IconTests();TrayTooltipTests();DockGeometry();string id="MicMiniQA_"+Guid.NewGuid().ToString("N");var desk=CreateDesktop(id,IntPtr.Zero,IntPtr.Zero,0,0x000F01FF,IntPtr.Zero);if(desk==IntPtr.Zero)throw new Exception("Cannot create isolated test desktop "+Marshal.GetLastWin32Error());
 try{
 string exe=Process.GetCurrentProcess().MainModule.FileName;var cmd=new System.Text.StringBuilder("\""+exe+"\" --ui-child");
 var si=new SI();si.cb=Marshal.SizeOf(typeof(SI));si.desktop="WinSta0\\"+id;PI pi;
 if(!CreateProcess(exe,cmd,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,dir,ref si,out pi))throw new Exception("Cannot start private-desktop test: "+Marshal.GetLastWin32Error());
 try{if(WaitForSingleObject(pi.process,35000)!=0)throw new Exception("Private-desktop test timed out");uint exit;if(!GetExitCodeProcess(pi.process,out exit))throw new Exception("Cannot query child");
 if(File.Exists(log))Console.Write(File.ReadAllText(log));if(exit!=0)throw new Exception("UI test exit "+exit);}
 finally{CloseHandle(pi.thread);CloseHandle(pi.process);}
 }finally{CloseDesktop(desk);}
 Console.WriteLine("CORE TOTAL "+n);return 0;
 }catch(Exception e){Console.WriteLine(e);return 1;}
 }
}