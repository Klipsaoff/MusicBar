using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using AE=System.Windows.Automation.AutomationElement;

[assembly: System.Reflection.AssemblyTitle("MusicBar")]
[assembly: System.Reflection.AssemblyProduct("MusicBar")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
class MusicBar : Form {
 [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls,string name);
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr mode);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Box b);
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int ht,int flags);
 [StructLayout(LayoutKind.Sequential)] struct Box {public int l,t,r,b;}
 [STAThread] static void Main(){
  bool first;
  using(var mutex=new Mutex(true,@"Local\MusicBar.SingleInstance",out first)){
   if(!first)return;
   SetProcessDpiAwarenessContext(new IntPtr(-4));
   Application.EnableVisualStyles();
   var p=new MusicBar(); var h=p.Handle;
   Application.Run();
   GC.KeepAlive(p);
  }
 }
 protected override bool ShowWithoutActivation {get{return true;}}
 protected override CreateParams CreateParams {get{var c=base.CreateParams;c.ExStyle|=0x08080080;return c;}}
 protected override void WndProc(ref Message m){
  if(m.Msg==0x21){m.Result=new IntPtr(3);return;}
  base.WndProc(ref m);
 }
 static T Read<T>(Windows.Foundation.IAsyncOperation<T> op){
  for(int n=0;(int)op.Status==0;n++){if(n>300){op.Cancel();throw new TimeoutException();} Thread.Sleep(10);}
  try{return op.GetResults();}finally{op.Close();}
 }
 static Bitmap Cover(IRandomAccessStreamReference art){
  if(art==null)return null;
  try{
   using(var stream=Read(art.OpenReadAsync())){
    if(stream.Size>8000000 || stream.Size==0)return null;
    using(var reader=new DataReader(stream)){
     var data=new byte[Read(reader.LoadAsync((uint)stream.Size))];
     reader.ReadBytes(data);
     using(var ms=new MemoryStream(data))
     using(var img=Image.FromStream(ms))return new Bitmap(img,96,96);
    }
   }
  }catch{return null;}
 }
 class Track{
  public Session session;
  public string name="Нет воспроизведения",artist="Включите музыку в браузере";
  public bool playing,prev,next,toggle,seek;
  public double length,pos;
  public DateTimeOffset stamp;
  public double Seconds(){return Math.Min(length,Math.Max(0,pos+(playing?(DateTimeOffset.UtcNow-stamp).TotalSeconds:0)));}
 }
 Track song=new Track();
 Bitmap art;
 Rectangle slot;
 int hover=-1;
 volatile bool busy;
 readonly NotifyIcon tray=new NotifyIcon();
 readonly ToolTip tip=new ToolTip();
 readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
 readonly Color mint=Color.FromArgb(190,223,255);
 MusicBar(){
  Text="MusicBar"; FormBorderStyle=FormBorderStyle.None; ShowInTaskbar=false;
  AutoScaleMode=AutoScaleMode.None; DoubleBuffered=true; TopMost=true;
  BackColor=Color.FromArgb(20,29,46);
  var menu=new ContextMenuStrip();
  menu.Items.Add("Закрыть MusicBar",null,delegate{tray.Visible=false;tray.Dispose();Application.ExitThread();});
  ContextMenuStrip=tray.ContextMenuStrip=menu;
  tray.Text="MusicBar • Управление музыкой";
  using(var bmp=new Bitmap(32,32)){
   using(var g=Graphics.FromImage(bmp)){g.SmoothingMode=SmoothingMode.AntiAlias;g.FillEllipse(new SolidBrush(mint),0,0,32,32);for(int i=-1;i<=1;i++){int y=i==0?6:10;g.FillRectangle(Brushes.Black,14+i*7,y,4,32-y*2);}}
   tray.Icon=Icon.FromHandle(bmp.GetHicon());
  }
  tray.Visible=true;
  timer.Interval=250;timer.Tick+=delegate{Place();};timer.Start();
  new Thread(Poll){IsBackground=true}.Start();
  new Thread(LayoutLoop){IsBackground=true}.Start();
 }
 void LayoutLoop(){
  while(true){
   Rectangle result=Rectangle.Empty;
   try{
    var bar=AE.FromHandle(FindWindow("Shell_TrayWnd",null));
    var r=bar.Current.BoundingRectangle;
    var start=bar.FindFirst(TreeScope.Descendants,new PropertyCondition(AE.AutomationIdProperty,"StartButton")).Current.BoundingRectangle;
    var widget=bar.FindFirst(TreeScope.Descendants,new PropertyCondition(AE.AutomationIdProperty,"WidgetsButton"));
    double k=r.Height/48, left=r.Left+108*k;
    if(widget!=null){var w=widget.Current.BoundingRectangle;if(!w.IsEmpty && w.Right<start.Left)left=Math.Max(left,w.Right+6*k);}
    double width=Math.Min(540*k,start.Left-left-12*k);
    if(width>=230*k && r.Width>r.Height*5)result=new Rectangle((int)left,(int)(r.Top+3*k),(int)width,(int)(42*k));
   }catch{}
   BeginInvoke((Action)delegate{slot=result;Place();});
   Thread.Sleep(900);
  }
 }
 void Place(){
  Box b;var fg=GetForegroundWindow();var screen=Screen.PrimaryScreen.Bounds;
  bool full=fg!=FindWindow("Shell_TrayWnd",null)&&fg!=FindWindow("Progman",null)&&GetWindowRect(fg,out b)&&b.l<=screen.Left&&b.t<=screen.Top&&b.r>=screen.Right&&b.b>=screen.Bottom;
  if(slot.IsEmpty||!screen.Contains(slot)||full){if(Visible)Hide();return;}
  if(Bounds!=slot)Bounds=slot;
  if(!Visible)Show();
  if(!ContextMenuStrip.Visible)SetWindowPos(Handle,new IntPtr(-1),0,0,0,0,19);
  Render();
 }
 void Poll(){
  Manager m=null;string old="";int retries=0;
  while(true){
   var s=new Track();Bitmap img=null;bool replace=false;
   try{
    if(m==null)m=Read(Manager.RequestAsync());
    var a=m.GetCurrentSession();
    if(a!=null){
     var info=a.GetPlaybackInfo();var c=info.Controls;
     var p=Read(a.TryGetMediaPropertiesAsync());
     s.session=a;s.name=String.IsNullOrWhiteSpace(p.Title)?"Без названия":p.Title;
     s.artist=String.IsNullOrWhiteSpace(p.Artist)?a.SourceAppUserModelId:p.Artist;
     s.playing=(int)info.PlaybackStatus==4;
     s.prev=c.IsPreviousEnabled;s.next=c.IsNextEnabled;s.toggle=c.IsPlayPauseToggleEnabled||(s.playing?c.IsPauseEnabled:c.IsPlayEnabled);
     var t=a.GetTimelineProperties();
     s.length=t.EndTime.TotalSeconds;s.pos=t.Position.TotalSeconds;s.stamp=t.LastUpdatedTime;
     s.seek=c.IsPlaybackPositionEnabled&&s.length>0;
     string id=a.SourceAppUserModelId+"|"+s.name+"|"+s.artist;
     if(id!=old||retries>0){img=Cover(p.Thumbnail);replace=true;retries=img!=null?0:id==old?retries-1:3;old=id;}
    }else{old="";replace=true;}
   }catch{m=null;old="";replace=true;s=new Track();}
   BeginInvoke((Action)delegate{
    song=s;if(replace){if(art!=null)art.Dispose();art=img;}
    string label=s.name+" — "+s.artist;
    if(tip.GetToolTip(this)!=label)tip.SetToolTip(this,label);
    Render();
   });
   Thread.Sleep(650);
  }
 }
 float ScaleFactor{get{return Height/42f;}}
 int Hit(int x,int y){
  float k=ScaleFactor;float d=(Width-x)/k;
  if(d<120)return d<42?2:d<82?1:0;
  if(song.seek&&x>=48*k&&d>=124&&y>=32*k)return 3;
  return -1;
 }
 bool EnabledAt(int i){return i==0?song.prev:i==1?song.toggle:i==2?song.next:i==3&&song.seek;}
 protected override void OnMouseMove(MouseEventArgs e){
  int i=Hit(e.X,e.Y);Cursor=EnabledAt(i)?Cursors.Hand:Cursors.Default;
  if(i!=hover){hover=i;Render();}
 }
 protected override void OnMouseLeave(EventArgs e){hover=-1;Render();}
 protected override void OnMouseClick(MouseEventArgs e){
  base.OnMouseClick(e);if(e.Button!=MouseButtons.Left||busy)return;
  int i=Hit(e.X,e.Y);if(!EnabledAt(i))return;
  var s=song;var a=s.session;double fraction=(e.X/ScaleFactor-48)/(Width/ScaleFactor-172);
  busy=true;
  ThreadPool.QueueUserWorkItem(delegate{
   try{
    if(i==0)Read(a.TrySkipPreviousAsync());
    if(i==2)Read(a.TrySkipNextAsync());
    if(i==1){
     if(a.GetPlaybackInfo().Controls.IsPlayPauseToggleEnabled)Read(a.TryTogglePlayPauseAsync());
     else if(s.playing)Read(a.TryPauseAsync());else Read(a.TryPlayAsync());
    }
    if(i==3)Read(a.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(fraction*s.length).Ticks));
   }catch{}finally{busy=false;}
  });
 }
 static GraphicsPath Round(float x,float y,float w,float h,float r){
  var p=new GraphicsPath();p.AddArc(x,y,r,r,180,90);p.AddArc(x+w-r,y,r,r,270,90);p.AddArc(x+w-r,y+h-r,r,r,0,90);p.AddArc(x,y+h-r,r,r,90,90);p.CloseFigure();return p;
 }
 [StructLayout(LayoutKind.Sequential,Pack=1)] struct Blend {public byte op,flags,alpha,format;}
 [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr wnd,IntPtr dst,ref Point pt,ref Size size,IntPtr src,ref Point origin,int key,ref Blend blend,int flags);
 [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
 [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
 void Render(){
  if(!Visible||Width<100||Height<10)return;
  using(var bmp=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb)){
   using(var g=Graphics.FromImage(bmp)){
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    Draw(g);
   }
   var dc=CreateCompatibleDC(IntPtr.Zero);var hb=bmp.GetHbitmap(Color.FromArgb(0));var old=SelectObject(dc,hb);
   try{
    Point pt=Location,origin=Point.Empty;Size size=Size;
    var blend=new Blend{alpha=255,format=1};
    UpdateLayeredWindow(Handle,IntPtr.Zero,ref pt,ref size,dc,ref origin,0,ref blend,2);
   }finally{SelectObject(dc,old);DeleteObject(hb);DeleteDC(dc);}
  }
 }
 void Draw(Graphics g){
  float k=ScaleFactor,w=Width/k;
  g.ScaleTransform(k,k);g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var bg=new SolidBrush(Color.FromArgb(1,0,0,0)))g.FillRectangle(bg,0,0,w,42);
  using(var light=new SolidBrush(Color.FromArgb(215,230,240,255)))
  using(var gray=new SolidBrush(Color.FromArgb(206,226,235,250)))
  using(var face=new Font("Segoe UI Semibold",13,FontStyle.Regular,GraphicsUnit.Pixel))
  using(var small=new Font("Segoe UI",11.5f,FontStyle.Regular,GraphicsUnit.Pixel))
  using(var fmt=new StringFormat{Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
   var save=g.Save();
   using(var clip=Round(4,4,34,34,12))g.SetClip(clip);
   if(art!=null)g.DrawImage(art,4,4,34,34);
   else for(int j=-1;j<=1;j++){int y=j==0?10:15;g.FillRectangle(light,19+7*j,y,3,42-2*y);}
   g.Restore(save);
   using(var outline=new Pen(Color.FromArgb(55,255,255,255),1))
   using(var border=Round(4,4,34,34,12))g.DrawPath(outline,border);
   float len=w-172;double sec=song.Seconds();
   bool clock=song.length>0&&song.length<3600&&len>165;
   g.DrawString(song.name,face,Brushes.White,new RectangleF(46,2,len,19),fmt);
   g.DrawString(song.artist,small,gray,new RectangleF(46,18,len-(clock?82:0),16),fmt);
   if(clock){
    fmt.Alignment=StringAlignment.Far;
    g.DrawString(TimeSpan.FromSeconds(sec).ToString(@"m\:ss")+"  /  "+TimeSpan.FromSeconds(song.length).ToString(@"m\:ss"),small,gray,new RectangleF(w-208,18,86,17),fmt);
   }
   if(song.length>0){
    using(var track=new Pen(Color.FromArgb(55,255,255,255),2))
    using(var progress=new Pen(Color.FromArgb(190,223,255),2)){
     track.StartCap=track.EndCap=progress.StartCap=progress.EndCap=LineCap.Round;
     g.DrawLine(track,48,36,w-124,36);
     float v=(float)(len*sec/song.length);g.DrawLine(progress,48,36,48+v,36);
     if(hover==3)g.FillEllipse(Brushes.White,45+v,33,6,6);
    }
   }
   for(int i=0;i<3;i++){
    save=g.Save();g.TranslateTransform(w-102+i*40,21);
    bool hot=hover==i&&EnabledAt(i);
    using(var glow=new SolidBrush(Color.FromArgb(hot?55:27,255,255,255)))
    using(var rim=new Pen(Color.FromArgb(hot?65:32,255,255,255),1)){
     if(i==1||hot)g.FillEllipse(glow,-16,-16,32,32);
     if(i==1)g.DrawEllipse(rim,-16,-16,32,32);
    }
    Brush ink=EnabledAt(i)?Brushes.White:Brushes.SlateGray;
    if(i==1&&song.playing){
     using(var a=Round(-5,-6,3.5f,12,2))g.FillPath(ink,a);
     using(var b=Round(1.5f,-6,3.5f,12,2))g.FillPath(ink,b);
    }else{
     if(i==0)g.ScaleTransform(-1,1);
     if(i!=1)using(var bar=Round(4.5f,-5.5f,2,11,2))g.FillPath(ink,bar);
     using(var icon=new GraphicsPath()){
      float x=i==1?-4:-5.5f,y=i==1?6.5f:5.5f,z=i==1?7:3.5f;
      icon.AddLine(x,-y+1,x,y-1);icon.AddBezier(x,y-1,x,y,x+.5f,y,x+1,y-.4f);icon.AddLine(x+1,y-.4f,z-1,.8f);icon.AddBezier(z-1,.8f,z,0.3f,z,-.3f,z-1,-.8f);icon.AddLine(z-1,-.8f,x+1,-y+.4f);icon.AddBezier(x+1,-y+.4f,x+.5f,-y,x,-y,x,-y+1);
      icon.CloseFigure();g.FillPath(ink,icon);
     }
    }
    g.Restore(save);
   }
  }
 }
}



