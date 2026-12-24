using System.Net;
using System.Net.Sockets;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Globalization;
using System.Threading.Tasks;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;

[DataContract] public class Lib : IExtensibleDataObject {
 public ExtensionDataObject ExtensionData {get;set;}
 [DataMember] public int version;
 [DataMember] public string rev;
 [DataMember] public List<Category> groups;
 [DataMember] public List<Face> items;
}
[DataContract] public class Category : IExtensibleDataObject {
 public ExtensionDataObject ExtensionData {get;set;}
 [DataMember] public string id;
 [DataMember] public string name;
 public override string ToString(){return name;}
}
[DataContract] public class Face : IExtensibleDataObject {
 public ExtensionDataObject ExtensionData {get;set;}
 [DataMember] public string name;
 [DataMember] public string id;
 [DataMember] public string tags;
 [DataMember] public string ext;
 [DataMember] public string[] groups;
 [DataMember] public bool trash;
 [DataMember] public bool pin;
 [DataMember] public long used;
}
class PanelApp : Form, IMessageFilter {
 [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
 [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out uint id);
 [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
 [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
 [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Bounds4 rect);
 [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
 [StructLayout(LayoutKind.Sequential)] struct Bounds4{public int left,top,right,bottom;}
 readonly string home=AppDomain.CurrentDomain.BaseDirectory;
 readonly ComboBox groups=new ComboBox();
 readonly TextBox search=new TextBox();
 readonly CheckBox paste=new CheckBox();
 readonly CheckBox keep=new CheckBox();
 int wheelUnits;
 int lastPage;
 uint pendingClipboard;
 [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
 string KeepPath { get { return Path.Combine(home,"Qstamp.keep-window.txt"); } }
 readonly BufferedGrid grid=new BufferedGrid();
 readonly Label state=new Label();
 readonly Label counter=new Label();
 readonly NotifyIcon tray=new NotifyIcon();
 readonly ToolTip tip=new ToolTip();
 readonly Timer later=new Timer();

 readonly List<string> recent=new List<string>();
 readonly HashSet<string> formats=new HashSet<string>{"png","gif","jpg","bmp","webp"};
 Button back,next;
 List<Face> all=new List<Face>();
 bool exiting,reloading,registered;
 string root;
 int page;
 int size=24;
 IntPtr target=IntPtr.Zero;
 uint process;
 Button Btn(string title,int x,int y,int w,Action fn){
  Button b=new Button{Text=title,Bounds=new Rectangle(x,y,w,32),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(234,240,253),ForeColor=Color.FromArgb(32,78,154),Cursor=Cursors.Hand};
  b.Font=new Font("Microsoft YaHei UI",13f,GraphicsUnit.Pixel);
  b.FlatAppearance.BorderSize=0;b.Click+=delegate{fn();};Controls.Add(b);return b;
 }
 const int DefaultMods=1,DefaultKey=0x45;
 int activeMods=DefaultMods,activeKey=DefaultKey,activeSlot=123;
 Button hotButton;
 readonly ToolStripMenuItem hotMenu=new ToolStripMenuItem("设置快捷键…");
 Action captureExisting;
 string HotPath{get{return Path.Combine(home,"Qstamp.hotkey.txt");}}
 string Shortcut{get{return Chord(activeMods,activeKey);}}
 [DllImport("user32.dll")] static extern short GetKeyState(int key);
 static string KeyToken(int code){
  if((code>=65&&code<=90)||(code>=48&&code<=57))return ((char)code).ToString();
  if(code>=112&&code<=135&&code!=123)return "F"+(code-111);
  if(code>=96&&code<=105)return "Num"+(code-96);
  switch(code){
   case 32:return "Space";
   case 33:return "PageUp";case 34:return "PageDown";case 35:return "End";case 36:return "Home";
   case 37:return "Left";case 38:return "Up";case 39:return "Right";case 40:return "Down";
   case 45:return "Insert";case 46:return "Delete";
   case 106:return "NumMultiply";case 107:return "NumAdd";case 109:return "NumSubtract";
   case 110:return "NumDecimal";case 111:return "NumDivide";
   case 186:return ";";case 187:return "=";case 188:return ",";case 189:return "-";case 190:return ".";
   case 191:return "/";case 192:return "`";case 219:return "[";case 220:return "\\";case 221:return "]";case 222:return "'";
  }
  return null;
 }
 static string Chord(int mods,int code){
  return ((mods&2)!=0?"Ctrl + ":"")+((mods&1)!=0?"Alt + ":"")+((mods&4)!=0?"Shift + ":"")+((mods&8)!=0?"Win + ":"")+KeyToken(code);
 }
 static string Problem(int mods,int code){
  if(mods<0||mods>15||KeyToken(code)==null)return "请选择列表中支持的主键。";
  if(mods==0&&(code<112||code>135))return "普通按键请至少搭配一种修饰键。";
  if(mods==2&&(code==70||code==71||code==86))return "请保留 Ctrl + F、Ctrl + G 和 Ctrl + V 用于搜索、跳页及粘贴。";
  if((mods==1&&code==115)||(mods==3&&code==46))return "此组合不适合作为呼出键，请换一个。";
  return null;
 }
 static bool ParseShortcut(string value,out int mods,out int code){
  mods=0;code=0;
  string[] parts=value.Trim().ToUpperInvariant().Split('+');
  if(parts.Length>5)return false;
  for(int j=0;j<parts.Length-1;j++){
   string name=parts[j].Trim();
   int bit=name=="CTRL"?2:name=="ALT"?1:name=="SHIFT"?4:name=="WIN"?8:0;
   if(bit==0||(mods&bit)!=0)return false;
   mods|=bit;
  }
  string main=parts[parts.Length-1].Trim();
  for(int i=1;i<256;i++)if(String.Equals(KeyToken(i),main,StringComparison.OrdinalIgnoreCase)){code=i;break;}
  return Problem(mods,code)==null;
 }
 // Automatic hover preview only. Retain the legacy preference format for portable migration.
 const int PreviewAutoMode=1,PreviewOffMode=2;
 const int DefaultPreviewDelay=700,MinPreviewDelay=100,MaxPreviewDelay=2000;
 int previewMode=PreviewAutoMode,previewDelay=DefaultPreviewDelay;
 readonly ToolStripMenuItem previewMenu=new ToolStripMenuItem("表情预览设置…");
 string PreviewPath{get{return Path.Combine(home,"Qstamp.preview.txt");}}
 static bool ParsePreviewPrefs(string text,out int mode,out int delay){
  mode=PreviewAutoMode;delay=DefaultPreviewDelay;
  string[] p=text.Trim().Split(',');int m,d;
  // Old mode 0 was the retired keyboard preview. Its delay carries over to hover.
  // Last two legacy fields are ignored; no key is loaded or registered.
  if(p.Length!=4||!Int32.TryParse(p[0],out m)||!Int32.TryParse(p[1],out d))return false;
  if(m<0||m>2||d<MinPreviewDelay||d>MaxPreviewDelay||d%100!=0)return false;
  mode=m==PreviewOffMode?PreviewOffMode:PreviewAutoMode;delay=d;return true;
 }
 static string PreviewPrefsText(int mode,int delay){
  // Keep legacy numeric slots so versions 3.1/3.1.1 can still read the file.
  // 2,0 are inert compatibility placeholders, not a preview shortcut.
  return String.Format(CultureInfo.InvariantCulture,"{0},{1},2,0\r\n",mode,delay);
 }
 void LoadPreviewPrefs(){
  try{
   if(File.Exists(PreviewPath)){
    int m,d;string old=File.ReadAllText(PreviewPath);
    if(ParsePreviewPrefs(old,out m,out d)){
     previewMode=m;previewDelay=d;
     // Persist migration atomically when possible; read-only directories still work in memory.
     if(old.Trim()!=PreviewPrefsText(m,d).Trim())try{WritePreviewPrefs(m,d);}catch{}
    }
   }
  }catch{}
 }
 void WritePreviewPrefs(int mode,int delay){
  string temp=PreviewPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllText(temp,PreviewPrefsText(mode,delay),new UTF8Encoding(false));
   if(File.Exists(PreviewPath))File.Replace(temp,PreviewPath,null);else File.Move(temp,PreviewPath);
  }finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
 }
 string PreviewHint(){
  return previewMode==PreviewOffMode?"放大预览已关闭":"悬停 "+(previewDelay/1000.0).ToString("0.0",CultureInfo.InvariantCulture)+" 秒预览";
 }
 void RefreshPreviewLabel(){
  previewMenu.Text="表情预览设置…    "+(previewMode==PreviewOffMode?"关闭":(previewDelay/1000.0).ToString("0.0",CultureInfo.InvariantCulture)+" 秒");
  if(hotButton!=null)tip.SetToolTip(hotButton,"呼出 / 隐藏："+(registered?Shortcut:"未注册")+"\r\n"+PreviewHint());
 }
 // Use the actual managed thumbnail layout. A native tooltip or transparent child
 // can hide the PictureBox HWND from WindowFromPoint without moving the pointer.
 static Tile HitPreviewTile(Control host,Point screen){
  if(!host.IsHandleCreated||!host.Visible)return null;
  Point local=host.PointToClient(screen);
  if(!host.ClientRectangle.Contains(local))return null;
  Tile t=host.GetChildAtPoint(local,GetChildAtPointSkip.Invisible) as Tile;
  return t!=null&&t.Parent==host&&t.Visible&&!t.IsDisposed?t:null;
 }
 Tile HoveredTile(){return HitPreviewTile(grid,Cursor.Position);}
 void PreviewSettings(){
  if(inDialog||later.Enabled||sendingPaste||!Enabled)return;
  inDialog=true;StopZoom();ReleaseTarget();
  try{
   using(Form dlg=new Form())
   using(Font normal=new Font("Microsoft YaHei UI",14f,GraphicsUnit.Pixel))
   using(Font heading=new Font("Microsoft YaHei UI",19f,FontStyle.Bold,GraphicsUnit.Pixel)){
    dlg.Text="Qstamp  ·  表情预览设置";dlg.FormBorderStyle=FormBorderStyle.FixedDialog;dlg.ShowInTaskbar=false;
    dlg.MaximizeBox=false;dlg.MinimizeBox=false;dlg.TopMost=true;dlg.BackColor=Color.White;dlg.ForeColor=ForeColor;
    dlg.StartPosition=Visible&&WindowState!=FormWindowState.Minimized?FormStartPosition.CenterParent:FormStartPosition.CenterScreen;
    dlg.AutoScaleMode=AutoScaleMode.None;dlg.ClientSize=new Size(456,246);dlg.Font=normal;
    Label title=new Label{Text="悬停放大预览",Font=heading,Bounds=new Rectangle(22,16,410,34)};
    CheckBox enable=new CheckBox{Text="启用悬停放大预览",Checked=previewMode==PreviewAutoMode,Bounds=new Rectangle(23,58,410,30),TabIndex=0};
    Label delayLabel=new Label{Text="悬停延迟（秒）",Bounds=new Rectangle(24,107,212,28)};
    NumericUpDown delay=new NumericUpDown{Minimum=MinPreviewDelay/1000m,Maximum=MaxPreviewDelay/1000m,Increment=0.1m,DecimalPlaces=1,Value=previewDelay/1000m,Bounds=new Rectangle(268,103,163,31),TabIndex=1};
    Label hint=new Label{Bounds=new Rectangle(24,146,408,40),ForeColor=Color.SlateGray};
    Button reset=new Button{Text="恢复默认",Bounds=new Rectangle(23,196,110,35),TabIndex=2};
    Button cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(213,196,102,35),TabIndex=4};
    Button save=new Button{Text="保存",Bounds=new Rectangle(329,196,102,35),BackColor=Color.FromArgb(37,99,217),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,TabIndex=3};save.FlatAppearance.BorderSize=0;
    dlg.Controls.AddRange(new Control[]{title,enable,delayLabel,delay,hint,reset,cancel,save});dlg.CancelButton=cancel;dlg.AcceptButton=save;
    Action render=delegate{
     delay.Enabled=delayLabel.Enabled=enable.Checked;hint.ForeColor=Color.SlateGray;
     hint.Text=enable.Checked?"指向一张表情，达到延迟后显示放大图。\r\n移开鼠标或点击表情立即关闭。":"关闭放大预览，不影响选图和粘贴。";
    };
    enable.CheckedChanged+=delegate{render();};
    reset.Click+=delegate{enable.Checked=true;delay.Value=DefaultPreviewDelay/1000m;render();};
    save.Click+=delegate{
     int m=enable.Checked?PreviewAutoMode:PreviewOffMode;
     int d=(int)(Decimal.Round(delay.Value*10m,0,MidpointRounding.AwayFromZero)*100m);
     try{WritePreviewPrefs(m,d);}
     catch(Exception){hint.Text="无法保存，请检查程序目录写入权限。";hint.ForeColor=Color.Firebrick;return;}
     previewMode=m;previewDelay=d;StopZoom();RefreshPreviewLabel();dlg.DialogResult=DialogResult.OK;
    };
    render();dlg.Shown+=delegate{enable.Focus();};
    if(dlg.ShowDialog(this)==DialogResult.OK)state.Text=PreviewHint()+"  ·  从聊天输入框重新呼出即可粘贴。";
   }
  }finally{inDialog=false;}
 }
 static bool CheckPreviewPrefs(){
  int m,d;
  if(!ParsePreviewPrefs("0,700,2,0",out m,out d)||m!=PreviewAutoMode||d!=700)return false;
  if(!ParsePreviewPrefs("0,2000,7,113",out m,out d)||m!=PreviewAutoMode||d!=2000)return false;
  if(!ParsePreviewPrefs("2,100,0,113",out m,out d)||m!=PreviewOffMode||d!=100)return false;
  for(int i=MinPreviewDelay;i<=MaxPreviewDelay;i+=100){
   foreach(int mode in new[]{PreviewAutoMode,PreviewOffMode})
    if(!ParsePreviewPrefs(PreviewPrefsText(mode,i),out m,out d)||m!=mode||d!=i)return false;
  }
  return !ParsePreviewPrefs("1,0,2,0",out m,out d)&&m==PreviewAutoMode&&d==DefaultPreviewDelay
   &&!ParsePreviewPrefs("1,2100,2,0",out m,out d)&&!ParsePreviewPrefs("1,150,2,0",out m,out d)
   &&!ParsePreviewPrefs("3,700,2,0",out m,out d)&&!ParsePreviewPrefs("invalid",out m,out d);
 }
 void RefreshShortcutLabels(){
  string name=registered?Shortcut:"未注册";
  tray.Text="Qstamp  ·  "+name;
  hotMenu.Text="设置快捷键…    "+name;
  tip.SetToolTip(hotButton,"呼出 / 隐藏面板    "+name);
  tip.SetToolTip(paste,registered?"先点聊天输入框，按 "+Shortcut+" 关联。仅请求 Ctrl + V，不按回车。":"全局快捷键未注册，请先设置快捷键。");
  ShowBinding();RefreshPreviewLabel();
 }
 void InitShortcut(){
  int mods,code;
  if(File.Exists(HotPath)){
   try{
    if(!ParseShortcut(File.ReadAllText(HotPath),out mods,out code))throw new InvalidDataException();
    activeMods=mods;activeKey=code;
   }catch{Notify("快捷键设置无法读取，本次尝试使用默认 Alt + E。");}
  }
  registered=RegisterHotKey(Handle,activeSlot,(uint)(0x4000|activeMods),(uint)activeKey);
  RefreshShortcutLabels();
  if(!registered)Notify(Shortcut+" 当前不可用，请用面板底部或托盘菜单重新设置。");
 }
 void WriteShortcut(string value){
  string temp=HotPath+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   File.WriteAllText(temp,value+Environment.NewLine,new UTF8Encoding(false));
   if(File.Exists(HotPath))File.Replace(temp,HotPath,null);
   else File.Move(temp,HotPath);
  }finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
 }
 string TryShortcut(int mods,int code){
  string issue=Problem(mods,code);
  if(issue!=null)return issue;
  bool same=registered&&mods==activeMods&&code==activeKey;
  int slot=activeSlot==123?124:123;
  // Keep the live shortcut until both registration and persistence succeed.
  if(!same&&!RegisterHotKey(Handle,slot,(uint)(0x4000|mods),(uint)code)){
   return "此组合已被占用或不可注册，请换一个组合。";
  }
  try{WriteShortcut(Chord(mods,code));}
  catch{
   if(!same)UnregisterHotKey(Handle,slot);
   return "无法写入快捷键设置，未更改原设置。请检查程序目录写入权限。";
  }
  if(!same){
   if(registered)UnregisterHotKey(Handle,activeSlot);
   activeSlot=slot;activeMods=mods;activeKey=code;registered=true;
  }
  RefreshShortcutLabels();
  return null;
 }
 void PlaceShortcutButton(){
  int space=Math.Max(70,ClientSize.Width-144);
  int desired=space;
  if(state.Text.EndsWith("Esc 隐藏",StringComparison.Ordinal))
   desired=TextRenderer.MeasureText(state.Text,state.Font,new Size(3000,48),TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix).Width+4;
  state.Width=Math.Min(space,desired);
  hotButton.Left=state.Right+8;
  tip.SetToolTip(state,state.Text);
 }
 sealed class ChordBox : TextBox {
  public Action<int,int> OnChord;
  protected override bool ProcessCmdKey(ref Message m,Keys data){
   int code=(int)(data&Keys.KeyCode);
   if(code==27||code==9||data==Keys.Enter)return base.ProcessCmdKey(ref m,data);
   if(code==16||code==17||code==18||code==91||code==92||code>=160&&code<=165)return true;
   int mods=((data&Keys.Alt)!=0?1:0)|((data&Keys.Control)!=0?2:0)|((data&Keys.Shift)!=0?4:0);
   if(GetKeyState(91)<0||GetKeyState(92)<0)mods|=8;
   if(OnChord!=null)OnChord(mods,code);
   return true;
  }
 }
 void ShortcutSettings(){
  if(inDialog||later.Enabled||sendingPaste||!Enabled)return;
  inDialog=true;
  bool openPreview=false;
  try{
   using(Form dlg=new Form())
   using(Font normal=new Font("Microsoft YaHei UI",14f,GraphicsUnit.Pixel))
   using(Font big=new Font("Microsoft YaHei UI",19f,FontStyle.Bold,GraphicsUnit.Pixel)){
    dlg.Text="Qstamp  ·  设置快捷键";dlg.FormBorderStyle=FormBorderStyle.FixedDialog;dlg.ShowInTaskbar=false;
    dlg.MaximizeBox=false;dlg.MinimizeBox=false;dlg.TopMost=true;dlg.BackColor=Color.White;dlg.ForeColor=ForeColor;
    dlg.StartPosition=Visible&&WindowState!=FormWindowState.Minimized?FormStartPosition.CenterParent:FormStartPosition.CenterScreen;
    dlg.AutoScaleMode=AutoScaleMode.None;dlg.ClientSize=new Size(486,310);dlg.Font=normal;
    Label title=new Label{Text="呼出 / 隐藏快速选图面板",Font=big,Bounds=new Rectangle(21,17,444,34)};
    Label current=new Label{Text=(registered?"当前快捷键　":"尚未注册　")+Shortcut,Bounds=new Rectangle(22,55,440,25),ForeColor=Color.SlateGray};
    ChordBox record=new ChordBox{ImeMode=ImeMode.Disable,ReadOnly=true,ShortcutsEnabled=false,BorderStyle=BorderStyle.FixedSingle,AutoSize=false,TextAlign=HorizontalAlignment.Center,Font=big,BackColor=Color.FromArgb(241,246,255),ForeColor=Color.FromArgb(33,86,181),Bounds=new Rectangle(23,87,440,40),TabIndex=0};
    Label hint=new Label{Bounds=new Rectangle(22,189,446,55),ForeColor=Color.SlateGray};
    CheckBox ctrl=new CheckBox{Text="Ctrl",Bounds=new Rectangle(23,142,71,32),TabIndex=1};
    CheckBox alt=new CheckBox{Text="Alt",Bounds=new Rectangle(98,142,65,32),TabIndex=2};
    CheckBox shift=new CheckBox{Text="Shift",Bounds=new Rectangle(167,142,78,32),TabIndex=3};
    CheckBox win=new CheckBox{Text="Win",Bounds=new Rectangle(247,142,70,32),TabIndex=4};
    ComboBox primary=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Bounds=new Rectangle(320,144,143,30),TabIndex=5};
    List<int> codes=new List<int>();
    for(int i=1;i<256;i++)if(KeyToken(i)!=null){codes.Add(i);primary.Items.Add(KeyToken(i));}
    Button reset=new Button{Text="恢复默认",Bounds=new Rectangle(22,251,108,38),TabIndex=6};
    Button previewButton=new Button{Text="预览设置…",Bounds=new Rectangle(136,251,112,38),TabIndex=9};
    Button cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(254,251,99,38),TabIndex=8};
    Button save=new Button{Text="保存",Bounds=new Rectangle(364,251,99,38),BackColor=Color.FromArgb(37,99,217),ForeColor=Color.White,FlatStyle=FlatStyle.Flat,TabIndex=7};
    save.FlatAppearance.BorderSize=0;
    dlg.Controls.AddRange(new Control[]{title,current,record,ctrl,alt,shift,win,primary,hint,reset,previewButton,cancel,save});
    previewButton.Click+=delegate{openPreview=true;dlg.DialogResult=DialogResult.Cancel;};
    dlg.CancelButton=cancel;dlg.AcceptButton=save;
    Func<int> getMods=()=> (ctrl.Checked?2:0)|(alt.Checked?1:0)|(shift.Checked?4:0)|(win.Checked?8:0);
    bool changing=false;
    Action render=delegate{
     if(changing||primary.SelectedIndex<0)return;
     int mods=getMods(),key=codes[primary.SelectedIndex];
     string error=Problem(mods,key);
     record.Text=Chord(mods,key);save.Enabled=error==null;
     hint.ForeColor=error==null?Color.SlateGray:Color.Firebrick;
     hint.Text=error??"点上方蓝色框后直接按下组合键，或手动勾选并选择主键。\r\n全局生效，请避开常用快捷键。Esc 仍用于隐藏面板。";
    };
    Action<int,int> select=delegate(int mods,int key){
     if(!codes.Contains(key)){hint.ForeColor=Color.Firebrick;hint.Text="不支持这个主键，请从列表选择。";save.Enabled=false;return;}
     changing=true;
     ctrl.Checked=(mods&2)!=0;alt.Checked=(mods&1)!=0;shift.Checked=(mods&4)!=0;win.Checked=(mods&8)!=0;
     primary.SelectedIndex=codes.IndexOf(key);
     changing=false;render();record.SelectAll();
    };
    ctrl.CheckedChanged+=delegate{render();};alt.CheckedChanged+=delegate{render();};
    shift.CheckedChanged+=delegate{render();};win.CheckedChanged+=delegate{render();};
    primary.SelectedIndexChanged+=delegate{render();};
    record.OnChord=select;
    captureExisting=delegate{if(record.Focused)select(activeMods,activeKey);};
    reset.Click+=delegate{select(DefaultMods,DefaultKey);record.Focus();};
    save.Click+=delegate{
     string issue=TryShortcut(getMods(),codes[primary.SelectedIndex]);
     if(issue!=null){hint.Text=issue;hint.ForeColor=Color.Firebrick;record.Focus();return;}
     dlg.DialogResult=DialogResult.OK;
    };
    select(activeMods,activeKey);
    dlg.Shown+=delegate{record.Focus();record.SelectAll();};
    if(dlg.ShowDialog(this)==DialogResult.OK){
     state.Text=PanelHint();
     if(!Visible)Notify("快捷键已保存  "+Shortcut);
    }
   }
  }finally{captureExisting=null;inDialog=false;}
  if(openPreview)PreviewSettings();
 }
 // Bind only on an explicit hotkey. Do not search for chat windows in the background.
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
 [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr w);
 [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
 [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
 [DllImport("user32.dll")] static extern IntPtr GetDesktopWindow();
 [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref ThreadInfo info);
 [StructLayout(LayoutKind.Sequential)] struct ThreadInfo{
  public uint cbSize,flags;
  public IntPtr active,focus,capture,menuOwner,moveSize,caret;
  public Bounds4 rect;
 }
 readonly ComboBox clipMode=new ComboBox();
 readonly Label binding=new Label();
 readonly int ownPid=Process.GetCurrentProcess().Id;
 string targetApp="";
 uint targetThread;
 IntPtr originalFocus=IntPtr.Zero;
 bool openingPanel,sendingPaste,hidingPanel;
 int pasteTicks;
 bool pasteRetryFocus,previewUsedSinceBinding;
 [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
 static bool PhysicalModifiersUp(){
  return GetAsyncKeyState(16)>=0&&GetAsyncKeyState(17)>=0&&GetAsyncKeyState(18)>=0&&GetAsyncKeyState(91)>=0&&GetAsyncKeyState(92)>=0;
 }
 bool ExpectedForeground(IntPtr front){return front==target||front==Handle||IsPreviewWindow(front);}
 void PreviewTrace(string reason){
  if(!previewUsedSinceBinding)return;
  try{
   IntPtr front=GetForegroundWindow();
   string where=front==target&&target!=IntPtr.Zero?"target":front==Handle?"panel":IsPreviewWindow(front)?"preview":front==IntPtr.Zero?"none":"other";
   File.WriteAllText(Path.Combine(home,"Qstamp.preview-diagnostics.txt"),
    DateTime.Now.ToString("s")+"\r\n"+reason+"\r\nforeground="+where+"; linked="+(target!=IntPtr.Zero)+"; targetValid="+SameWindow()+"; focusMatches="+(originalFocus==IntPtr.Zero||FocusFor(targetThread,target)==originalFocus)+"; modifiersUp="+PhysicalModifiersUp()+"\r\n",new UTF8Encoding(true));
  }catch{}
 }
 static IntPtr FocusFor(uint thread,IntPtr window){
  ThreadInfo info=new ThreadInfo();
  info.cbSize=(uint)Marshal.SizeOf(typeof(ThreadInfo));
  return thread!=0&&GetGUIThreadInfo(thread,ref info)&&info.active==window?info.focus:IntPtr.Zero;
 }
 void ShowBinding(){
  bool linked=target!=IntPtr.Zero;
  binding.Text=linked?("目标  "+targetApp+"   ·   "+(paste.Checked?"仅粘贴，手动发送":"仅复制")):(registered?"仅复制  ·  在输入框按 "+Shortcut+" 关联":"仅复制  ·  请点「设置快捷键」绑定呼出键");
  binding.ForeColor=linked&&paste.Checked?Color.FromArgb(0,120,87):Color.FromArgb(60,92,139);
 }
 void ReleaseTarget(){
  later.Stop();pasteRetryFocus=false;previewUsedSinceBinding=false;target=IntPtr.Zero;process=0;targetThread=0;originalFocus=IntPtr.Zero;targetApp="";ShowBinding();
 }
 bool UsableWindow(IntPtr w){
  return w!=IntPtr.Zero&&w!=Handle&&w!=GetDesktopWindow()&&w!=GetShellWindow()&&IsWindowVisible(w)&&IsWindowEnabled(w)&&!IsIconic(w);
 }
 void BindWindow(IntPtr w){
  if(!UsableWindow(w))return;
  uint pid;uint thread=GetWindowThreadProcessId(w,out pid);
  if(thread==0||pid==0||pid==ownPid)return;
  string app;
  try{using(Process p=Process.GetProcessById((int)pid)){app=p.ProcessName;}}
  catch{return;}
  if(String.IsNullOrWhiteSpace(app)||GetForegroundWindow()!=w)return;
  originalFocus=FocusFor(thread,w);
  target=w;process=pid;targetThread=thread;targetApp=app;ShowBinding();
 }
 bool SameWindow(){
  uint pid;
  return UsableWindow(target)&&GetWindowThreadProcessId(target,out pid)==targetThread&&pid==process;
 }
 static bool AllowPaste(bool optedIn,bool sameWindow,bool inFront,bool focusOK,bool clipboardOK,bool modifiersUp){
  return optedIn&&sameWindow&&inFront&&focusOK&&clipboardOK&&modifiersUp;
 }
 void PasteTick(object sender,EventArgs e){
  if(sendingPaste)return;
  if(!paste.Checked||!SameWindow()||GetClipboardSequenceNumber()!=pendingClipboard){
   Detach("目标窗口或剪贴板已变化，未粘贴。");return;
  }
  IntPtr front=GetForegroundWindow();
  if(!ExpectedForeground(front)&&front!=IntPtr.Zero){
   Detach("前台窗口已改变，未粘贴。");return;
  }
  // At most one retry of activation within the original explicit click, never paste into another window.
  if(pasteRetryFocus&&front!=IntPtr.Zero){
   pasteRetryFocus=false;
   if(front!=target&&ExpectedForeground(front)&&GetForegroundWindow()==front)SetForegroundWindow(target);
   front=GetForegroundWindow();
   if(!ExpectedForeground(front)&&front!=IntPtr.Zero){Detach("前台窗口已改变，未粘贴。");return;}
  }
  bool focusOK=originalFocus==IntPtr.Zero||FocusFor(targetThread,target)==originalFocus;
  if(!AllowPaste(paste.Checked,SameWindow(),front==target,focusOK,pendingClipboard==GetClipboardSequenceNumber(),PhysicalModifiersUp())){
   if(++pasteTicks>=6)Detach("未能确认原输入焦点，请手动粘贴。");
   return;
  }
  later.Stop();
  if(!AllowPaste(paste.Checked,SameWindow(),GetForegroundWindow()==target,originalFocus==IntPtr.Zero||FocusFor(targetThread,target)==originalFocus,GetClipboardSequenceNumber()==pendingClipboard,PhysicalModifiersUp())){
   Detach("焦点或剪贴板已改变，未粘贴。");return;
  }
  sendingPaste=true;
  try{
   // Exactly one normal paste. Never press Enter, click Send or retry the paste.
   SendKeys.SendWait("^v");
   PreviewTrace("已请求 Ctrl + V 粘贴");
   state.Text="已请求粘贴到 "+targetApp+"  ·  请检查草稿并手动发送";
   if(!keep.Checked)ReleaseTarget();
  }catch{Detach("请先核对草稿，必要时手动粘贴。");}
  finally{sendingPaste=false;}
 }
 void InstallPasteOptions(){
  clipMode.DropDownStyle=ComboBoxStyle.DropDownList;clipMode.Font=paste.Font;
  clipMode.Items.AddRange(new object[]{"自动","图片","原文件"});clipMode.SelectedIndex=0;
  clipMode.Bounds=new Rectangle(481,480,109,28);clipMode.AccessibleName="剪贴板格式";
  formatLabel.Text="格式";formatLabel.TextAlign=ContentAlignment.MiddleRight;formatLabel.Font=paste.Font;Controls.Add(formatLabel);
  Controls.Add(clipMode);
  binding.Bounds=new Rectangle(15,514,576,22);binding.AutoEllipsis=true;binding.UseMnemonic=false;binding.Font=paste.Font;
  Controls.Add(binding);ShowBinding();
 }
 void OpenSync(){
  if(inDialog||sendingPaste||later.Enabled)return;
  inDialog=true;StopZoom();ReleaseTarget();Hide();
  tray.ContextMenuStrip.Enabled=false;
  try{
   using(var dlg=new SyncForm(root))dlg.ShowDialog();
  }catch(Exception ex){MessageBox.Show(ex.Message,"Qstamp · 局域网同步");}
  finally{tray.ContextMenuStrip.Enabled=true;inDialog=false;LoadData();}
 }
 void Configure(){
  using(FolderBrowserDialog dlg=new FolderBrowserDialog()){
   dlg.Description="选择包含 library.json 和 media 的表情库文件夹";dlg.ShowNewFolderButton=false;
   if(dlg.ShowDialog(this)!=DialogResult.OK)return;
   if(!File.Exists(Path.Combine(dlg.SelectedPath,"library.json"))){MessageBox.Show("没有找到 library.json");return;}
   ClearGrid();foreach(Preview item in cache.Values)item.Dispose();cache.Clear();lru.Clear();
   root=dlg.SelectedPath;ReleaseTarget();LoadData();
  }
 }
 PanelApp(){
  root=Path.Combine(home,"Library");Text="Qstamp 3.1.3   ·   快速选图";StartPosition=FormStartPosition.CenterScreen;
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(604,577);KeyPreview=true;BackColor=Color.White;ForeColor=Color.FromArgb(25,44,64);
  Font=new Font("Microsoft YaHei UI",9.5f);MaximizeBox=true;FormBorderStyle=FormBorderStyle.Sizable;SizeGripStyle=SizeGripStyle.Hide;TopMost=true;
  groups.DropDownStyle=ComboBoxStyle.DropDownList;groups.Bounds=new Rectangle(14,16,183,30);
  search.Bounds=new Rectangle(246,16,188,30);
  searchLabel.Text="搜索";searchLabel.TextAlign=ContentAlignment.MiddleCenter;Controls.Add(searchLabel);
  Controls.Add(groups);Controls.Add(search);
  manageButton=Btn("管理",444,12,68,delegate{try{Process.Start(new ProcessStartInfo(Path.Combine(home,File.Exists(Path.Combine(home,"Qstamp-3.1.3.html"))?"Qstamp-3.1.3.html":"Qstamp.html")){UseShellExecute=true});Hide();}catch(Exception e){state.Text=e.Message;}});
  libraryButton=Btn("换库",520,12,68,Configure);
  grid.Bounds=new Rectangle(14,55,576,368);grid.BackColor=Color.FromArgb(242,245,250);Controls.Add(grid);
  paste.Text="粘贴到原窗口";paste.Bounds=new Rectangle(14,433,157,33);Controls.Add(paste);
  keep.Font=paste.Font=new Font("Microsoft YaHei UI",13f,GraphicsUnit.Pixel);
  keep.Text="选图后保留窗口";keep.Bounds=new Rectangle(167,433,153,33);Controls.Add(keep);
  try{keep.Checked=File.Exists(KeepPath)&&File.ReadAllText(KeepPath).Trim()=="1";}catch{keep.Checked=false;}
  keep.CheckedChanged+=delegate{
   try{
    File.WriteAllText(KeepPath,keep.Checked?"1":"0");
    state.Text=keep.Checked?"选图后面板会留在原位，可连续选图。":"选图后面板会自动隐藏到托盘。";
   }catch{state.Text="本次选择已生效，但无法保存偏好。请检查程序目录的写入权限。";}
  };
  paste.CheckedChanged+=delegate{if(!paste.Checked)later.Stop();ShowBinding();};
  back=Btn("上一页",322,433,76,delegate{wheelUnits=0;Turn(-1);});
  next=Btn("下一页",522,433,69,delegate{wheelUnits=0;Turn(1);});
  InstallTools();LoadPreviewPrefs();InitTiles();
  search.Font=groups.Font=searchLabel.Font=paste.Font;
  search.AccessibleName="搜索名称与标签";
  InitPanelSize();
  search.TextChanged+=delegate{if(!reloading){wheelUnits=0;anchorIndex=0;page=0;Display();}};
  groups.SelectedIndexChanged+=delegate{if(!reloading){wheelUnits=0;anchorIndex=0;page=0;Display();}};
  ContextMenuStrip menu=new ContextMenuStrip();menu.Items.Add("显示选图面板",null,delegate{Pop(false);});
  menu.Items.Add("刷新表情库",null,delegate{Pop(false);});
  try{
   string flags=File.ReadAllText(LayoutPrefs).Trim();
   if(flags.Length==2){avoidInput.Checked=flags[0]!='0';effects.Checked=flags[1]!='0';}
  }catch{}
  avoidInput.CheckedChanged+=SaveLayoutPrefs;effects.CheckedChanged+=SaveLayoutPrefs;
  hotMenu.Click+=delegate{BeginInvoke(new Action(ShortcutSettings));};
  menu.Items.Add(hotMenu);
  previewMenu.Click+=delegate{BeginInvoke(new Action(PreviewSettings));};menu.Items.Add(previewMenu);RefreshPreviewLabel();
  menu.Items.Add("局域网同步…",null,delegate{BeginInvoke(new Action(OpenSync));});
  menu.Items.Add(avoidInput);
  menu.Items.Add(effects);
  menu.Items.Add("恢复默认窗口大小（6 × 4）",null,delegate{BeginInvoke(new Action(RestorePanelSize));});
  EnableTrayIcon(menu);
  menu.Items.Add("退出 Qstamp",null,delegate{exiting=true;Close();});
  tray.ContextMenuStrip=menu;tray.Text="Qstamp";tray.DoubleClick+=delegate{Pop(false);};tray.Visible=true;
  Application.AddMessageFilter(this);
  later.Interval=130;later.Tick+=PasteTick;
  Shown+=delegate{InitShortcut();LoadData();};
  FormClosing+=delegate(object sender,FormClosingEventArgs e){
   if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}
  };
  FormClosed+=delegate{Application.RemoveMessageFilter(this);if(registered)UnregisterHotKey(Handle,activeSlot);later.Dispose();iconTimer.Dispose();tray.Visible=false;tray.Dispose();if(ownedIcon!=null)ownedIcon.Dispose();DestroyPreviews();actions.Dispose();tip.Dispose();};
  KeyDown+=delegate(object sender,KeyEventArgs e){
   if(e.Control&&e.KeyCode==Keys.F){e.SuppressKeyPress=true;search.Focus();search.SelectAll();}
   else if(e.Control&&e.KeyCode==Keys.G){e.SuppressKeyPress=true;jump.Focus();jump.SelectAll();}
   else if(e.KeyCode==Keys.Escape&&!jump.Focused){e.SuppressKeyPress=true;Hide();}
  };
 }
 readonly TextBox jump=new TextBox();
 readonly ContextMenuStrip actions=new ContextMenuStrip();
 readonly ToolStripMenuItem unlink=new ToolStripMenuItem("仅从本组移除");
 Button undoButton;
 Face menuFace;
 string revision,jumpToId,undoRev,undoId,undoGroup;
 bool inDialog;
 string CurrentGroup(){
  Category current=groups.SelectedItem as Category;
  return current!=null&&current.id!="all"&&current.id!="pin"&&current.id!="recent"?current.id:null;
 }
 static int ParsePage(string text,int last){
  int requested;
  if(!Int32.TryParse(text.Trim(),out requested)||requested<1||requested>last+1)return -1;
  return requested-1;
 }
 void PageNumber(){
  jump.Text=(page+1).ToString();
  counter.Text="/ "+(lastPage+1);
 }
 void JumpTo(){
  int n=ParsePage(jump.Text,lastPage);
  if(n<0){
   state.Text="请输入 1 到 "+(lastPage+1)+" 之间的整数，按 Enter 跳转。";
   jump.SelectAll();return;
  }
  wheelUnits=0;Turn(n-page);PageNumber();jump.SelectAll();
  state.Text="当前第 "+(page+1)+" 页  ·  点击总页数可直达末页";
 }
 void InstallTools(){
  counter.Font=jump.Font=new Font("Microsoft YaHei UI",13f,GraphicsUnit.Pixel);
  jump.Bounds=new Rectangle(403,437,53,28);jump.TextAlign=HorizontalAlignment.Center;jump.MaxLength=7;
  jump.AccessibleName="输入页码，按回车跳转";
  jump.Enter+=delegate{jump.SelectAll();};
  jump.MouseClick+=delegate{jump.SelectAll();};
  jump.Leave+=delegate{jump.Text=(page+1).ToString();};
  jump.KeyDown+=delegate(object o,KeyEventArgs e){
   if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;JumpTo();}
   else if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;PageNumber();search.Focus();}
  };
  Controls.Add(jump);
  counter.Bounds=new Rectangle(457,433,64,32);counter.TextAlign=ContentAlignment.MiddleCenter;
  counter.Cursor=Cursors.Hand;counter.ForeColor=Color.FromArgb(36,92,191);
  counter.Click+=delegate{wheelUnits=0;Turn(lastPage-page);PageNumber();};Controls.Add(counter);
  addButton=Btn("＋ 添加图片",14,476,116,PickFiles);
  clipboardButton=Btn("从剪贴板添加",139,476,138,FromClipboard);
  undoButton=Btn("撤销移除",286,476,104,UndoRemove);undoButton.Enabled=false;
  InstallPasteOptions();
  state.Bounds=new Rectangle(14,536,460,35);state.Font=paste.Font;state.ForeColor=Color.FromArgb(60,92,139);
  state.TextAlign=ContentAlignment.MiddleLeft;state.UseMnemonic=false;state.AutoEllipsis=true;Controls.Add(state);
  hotButton=Btn("设置快捷键",482,537,108,ShortcutSettings);
  state.TextChanged+=delegate{if(!stopping)PlaceShortcutButton();};
  actions.Items.Add("编辑名称和标签…",null,delegate{RequestEdit();});
  actions.Items.Add(new ToolStripSeparator());
  actions.Items.Add(unlink);
  unlink.Click+=delegate{RequestRemoval(true);};
  actions.Items.Add("移入本地回收站…",null,delegate{RequestRemoval(false);});
  actions.Opening+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
   PictureBox owner=actions.SourceControl as PictureBox;
   menuFace=owner==null?null:owner.Tag as Face;
   e.Cancel=menuFace==null||owner.Image==null||later.Enabled||inDialog;
   unlink.Visible=CurrentGroup()!=null;
  };
  AllowDrop=true;
  DragEnter+=delegate(object o,DragEventArgs e){
   e.Effect=CanEdit()&&e.Data.GetDataPresent(DataFormats.FileDrop)&&(e.AllowedEffect&DragDropEffects.Copy)!=0?DragDropEffects.Copy:DragDropEffects.None;
  };
  DragDrop+=delegate(object o,DragEventArgs e){
   if(!CanEdit())return;
   try{AddFiles(e.Data.GetData(DataFormats.FileDrop) as string[]);}
   catch(Exception ex){WriteError(ex);}
  };
 }
 bool CanEdit(){
  if(revision==null){state.Text="请先点「换库」选择包含 library.json 的表情库。";return false;}
  return !inDialog&&!later.Enabled&&!reloading;
 }
 void WriteError(Exception e){
  MessageBox.Show(this,e.Message,"Qstamp · 操作未完成",MessageBoxButtons.OK,MessageBoxIcon.Warning);
  LoadData();
 }
 static DataContractJsonSerializer Serializer(){
  return new DataContractJsonSerializer(typeof(Lib),new DataContractJsonSerializerSettings{MaxItemsInObjectGraph=4000000});
 }
 static Lib ReadLibrary(string dir){
  using(FileStream f=new FileStream(Path.Combine(dir,"library.json"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
   if(f.Length>128*1024*1024)throw new Exception("索引文件过大。");
   Lib data=(Lib)Serializer().ReadObject(f);
   if(data==null||data.version!=1||data.groups==null||data.items==null||String.IsNullOrEmpty(data.rev))throw new Exception("表情库格式不支持。");
   return data;
  }
 }
 Lib Fresh(){
  Lib d=ReadLibrary(root);
  if(d.rev!=revision)throw new Exception("表情库刚被其他窗口修改，本次操作没有提交。刷新后请重试。");
  var gids=new HashSet<string>();
  foreach(Category c in d.groups)if(c==null||c.name==null||String.IsNullOrEmpty(c.id)||!gids.Add(c.id))throw new Exception("分组数据异常。");
  var ids=new HashSet<string>();
  foreach(Face f in d.items)if(f==null||f.name==null||f.tags==null||!formats.Contains(f.ext)||!Regex.IsMatch(f.id??"",@"\A[0-9a-f]{64}\z")||!ids.Add(f.id)||f.groups==null||!f.groups.All(gids.Contains))throw new Exception("原有表情索引不完整，请先核对备份。");
  return d;
 }
 void Commit(Lib d){
  string index=Path.Combine(root,"library.json"),temp=Path.Combine(root,".qstamp-"+Guid.NewGuid().ToString("N")+".tmp");
  try{
   d.rev=Guid.NewGuid().ToString();
   using(FileStream output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    Serializer().WriteObject(output,d);output.Flush(true);
    if(output.Length>128*1024*1024)throw new Exception("索引文件过大，请拆分表情库。");
   }
   using(FileStream input=File.OpenRead(temp)){
    Lib check=(Lib)Serializer().ReadObject(input);
    if(check.rev!=d.rev||check.items.Count!=d.items.Count||check.groups.Count!=d.groups.Count)throw new Exception("保存校验未通过。");
    for(int i=0;i<d.items.Count;i++){
     Face x=d.items[i],y=check.items[i];
     if(x.id!=y.id||x.ext!=y.ext||x.name!=y.name||x.tags!=y.tags||x.trash!=y.trash||x.pin!=y.pin||x.used!=y.used||!x.groups.SequenceEqual(y.groups))throw new Exception("表情校验未通过。");
    }
    for(int i=0;i<d.groups.Count;i++)if(d.groups[i].id!=check.groups[i].id||d.groups[i].name!=check.groups[i].name)throw new Exception("分组校验未通过。");
   }
   if(ReadLibrary(root).rev!=revision)throw new Exception("检测到其他窗口修改，已停止写入。");
   string first=Path.Combine(root,"before-panel-3.1.json");
   if(!File.Exists(first))File.Copy(index,first,false);
   File.Replace(temp,index,Path.Combine(root,"previous.json"));
   undoRev=null;undoButton.Enabled=false;
  }finally{if(File.Exists(temp))try{File.Delete(temp);}catch{}}
 }
 static string[] SearchTerms(string value){
  return value.Split(new[]{' ','\t','\r','\n','　',',','，','、',';','；'},StringSplitOptions.RemoveEmptyEntries);
 }
 static bool Matches(Face face,string[] terms){
  if(terms.Length==0)return true;
  string text=(face.name??"")+" "+(face.tags??"");
  foreach(string term in terms)if(text.IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)return false;
  return true;
 }
 void RequestEdit(){
  Face clicked=menuFace;
  if(clicked==null||!CanEdit())return;
  string before=revision,id=clicked.id;
  BeginInvoke(new Action(delegate{
   if(!CanEdit()||revision!=before)return;
   inDialog=true;
   try{
    string name=clicked.name??"",tags=clicked.tags??"";
    if(!EditMetadata(clicked,ref name,ref tags))return;
    if(name==clicked.name&&tags==clicked.tags){state.Text="名称和标签没有变化。";return;}
    Lib d=Fresh();
    Face updated=d.items.Single(x=>x.id==id);
    updated.name=name;updated.tags=tags;
    Commit(d);
    bool reset=!Matches(updated,SearchTerms(search.Text));
    if(reset){reloading=true;try{search.Clear();}finally{reloading=false;}}
    jumpToId=id;LoadData();
    if(revision==d.rev)state.Text=reset?"已保存。原关键词不再匹配，已清空搜索并定位到该图。":"名称和标签已保存  ·  Ctrl + F 搜索当前分组";
   }catch(Exception ex){WriteError(ex);}finally{inDialog=false;}
  }));
 }
 bool EditMetadata(Face item,ref string currentName,ref string currentTags){
  using(Form dlg=new Form())
  using(Font ui=new Font("Microsoft YaHei UI",14f,GraphicsUnit.Pixel))
  using(Font heading=new Font("Microsoft YaHei UI",17f,FontStyle.Bold,GraphicsUnit.Pixel)){
   dlg.AutoScaleMode=AutoScaleMode.None;dlg.Font=ui;dlg.Text="Qstamp  ·  编辑名称和标签";
   dlg.ClientSize=new Size(476,338);dlg.FormBorderStyle=FormBorderStyle.FixedDialog;dlg.MaximizeBox=false;dlg.MinimizeBox=false;
   dlg.ShowInTaskbar=false;dlg.TopMost=true;dlg.StartPosition=FormStartPosition.CenterParent;dlg.BackColor=Color.White;dlg.ForeColor=ForeColor;
   PictureBox preview=new PictureBox{Bounds=new Rectangle(20,18,94,94),BackColor=Color.FromArgb(241,245,251),SizeMode=PictureBoxSizeMode.Zoom};
   // Borrow the already loaded thumbnail. Never open or rewrite the original image for a rename.
   foreach(PictureBox cell in grid.Controls)if(cell.Tag==item){preview.Image=cell.Image;break;}
   dlg.Controls.Add(preview);
   try{
    dlg.Controls.Add(new Label{Font=heading,Text="表情名称",Bounds=new Rectangle(130,20,320,25)});
    TextBox field=new TextBox{Bounds=new Rectangle(130,52,323,29),MaxLength=160,Text=currentName,TabIndex=0};
    dlg.Controls.Add(field);
    dlg.Controls.Add(new Label{Text="更改会同步到该图所属的所有本地分组",Bounds=new Rectangle(130,86,335,25),ForeColor=Color.SlateGray});
    dlg.Controls.Add(new Label{Text="标签 / 备注",Font=heading,Bounds=new Rectangle(20,129,415,26)});
    TextBox notes=new TextBox{Multiline=true,ScrollBars=ScrollBars.Vertical,AcceptsReturn=true,Bounds=new Rectangle(20,161,433,66),MaxLength=600,Text=currentTags,TabIndex=1};
    dlg.Controls.Add(notes);
    Label hint=new Label{Bounds=new Rectangle(20,236,440,34),Text="可用空格或逗号分隔，例如　晚安，睡觉，おやすみ",ForeColor=Color.SlateGray};
    dlg.Controls.Add(hint);
    Button cancel=new Button{Text="取消",Bounds=new Rectangle(255,282,93,36),FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel,TabIndex=3};
    cancel.FlatAppearance.BorderColor=Color.LightSteelBlue;
    Button save=new Button{Text="保存",Bounds=new Rectangle(358,282,95,36),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(37,99,217),ForeColor=Color.White,TabIndex=2};
    save.FlatAppearance.BorderSize=0;
    save.Click+=delegate{
     if(field.Text.Trim().Length==0){hint.ForeColor=Color.Firebrick;hint.Text="名称不能为空。";field.Focus();return;}
     dlg.DialogResult=DialogResult.OK;
    };
    dlg.Controls.Add(cancel);dlg.Controls.Add(save);dlg.CancelButton=cancel;dlg.AcceptButton=save;
    dlg.KeyPreview=true;
    dlg.KeyDown+=delegate(object o,KeyEventArgs e){
     if(e.Control&&e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;save.PerformClick();}
    };
    dlg.Shown+=delegate{field.Focus();field.SelectAll();};
    if(dlg.ShowDialog(this)!=DialogResult.OK)return false;
    currentName=field.Text.Trim();currentTags=notes.Text.Trim();
    return true;
   }finally{preview.Image=null;}
  }
 }
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
 readonly Timer iconTimer=new Timer();
 Icon ownedIcon;
 string observedStamp=null;
 int failedReads;
 string IconDirectory { get {return Path.Combine(home,"TrayIcon");} }
 string IconPath { get {return Path.Combine(IconDirectory,"tray.png");} }
 const int IconLimit=1024*1024;
 static int NetworkInt(byte[] b,int off){
  return (b[off]<<24)|(b[off+1]<<16)|(b[off+2]<<8)|b[off+3];
 }
 static bool ValidIcon(byte[] b){
  if(b==null||b.Length<33||b.Length>IconLimit||Kind(b)!="png")return false;
  if(NetworkInt(b,8)!=13||NetworkInt(b,12)!=0x49484452)return false;
  int width=NetworkInt(b,16),height=NetworkInt(b,20);
  return width>0&&height>0;
 }
 // Use a single scale and fractional destination coordinates so pixel rounding
 // cannot stretch the short side of a non-square input.
 static RectangleF FitTrayImage(int width,int height,int side){
  double scale=(double)side/Math.Max(width,height);
  double w=width*scale,h=height*scale;
  return new RectangleF((float)((side-w)/2.0),(float)((side-h)/2.0),(float)w,(float)h);
 }
 static Icon MakeTrayIcon(byte[] bytes){
  using(Bitmap canvas=new Bitmap(32,32,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
   using(Graphics g=Graphics.FromImage(canvas)){
    g.Clear(Color.Transparent);
    g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    if(bytes==null){
     using(Brush fill=new SolidBrush(Color.FromArgb(37,99,217)))g.FillEllipse(fill,0,0,32,32);
     using(Pen pen=new Pen(Color.White,3.2f)){
      g.DrawEllipse(pen,7,6,16,18);
      pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
      g.DrawLine(pen,17,18,24,25);
     }
    }else{
     if(!ValidIcon(bytes))throw new InvalidDataException("请选择不超过 1 MiB 的有效 PNG 图片，无需裁剪。");
     using(MemoryStream input=new MemoryStream(bytes,false))
     using(Image src=Image.FromStream(input,false,true))
     using(var attrs=new System.Drawing.Imaging.ImageAttributes()){
      attrs.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
      g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
      g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
      RectangleF box=FitTrayImage(src.Width,src.Height,canvas.Width);
      PointF[] corners=new PointF[]{
       new PointF(box.Left,box.Top),new PointF(box.Right,box.Top),new PointF(box.Left,box.Bottom)
      };
      g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;
      g.DrawImage(src,corners,new RectangleF(0,0,src.Width,src.Height),GraphicsUnit.Pixel,attrs);
     }
    }
   }
   IntPtr handle=canvas.GetHicon();
   try{using(Icon temp=System.Drawing.Icon.FromHandle(handle))return (Icon)temp.Clone();}
   finally{DestroyIcon(handle);}
  }
 }
 void SetTrayIcon(Icon value){
  Icon old=ownedIcon;
  try{tray.Icon=value;ownedIcon=value;}catch{value.Dispose();throw;}
  if(old!=null)old.Dispose();
 }
 void RefreshTrayIcon(bool manual){
  string stamp="unreadable";
  try{
   FileInfo info=new FileInfo(IconPath);
   stamp=info.Exists?(info.LastWriteTimeUtc.Ticks+"|"+info.CreationTimeUtc.Ticks+"|"+info.Length):"missing";
   if(!manual&&observedStamp==stamp){failedReads=0;return;}
   byte[] bytes=null;
   if(info.Exists){
    using(FileStream f=new FileStream(IconPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     if(f.Length>IconLimit)throw new InvalidDataException("图片超过 1 MiB。");
     bytes=new byte[(int)f.Length];int pos=0;
     while(pos<bytes.Length){int n=f.Read(bytes,pos,bytes.Length-pos);if(n==0)throw new EndOfStreamException();pos+=n;}
    }
   }
   SetTrayIcon(MakeTrayIcon(bytes));observedStamp=stamp;failedReads=0;
   if(manual)Notify(bytes==null?"未找到 tray.png，已使用默认图标。":"已重新加载托盘图标。");
  }catch(Exception){
   if(!manual&&++failedReads<3)return;
   failedReads=0;observedStamp=stamp;
   if(ownedIcon==null)try{SetTrayIcon(MakeTrayIcon(null));}catch{tray.Icon=SystemIcons.Application;}
   string note="未能读取 tray.png。请确认文件可访问、是有效 PNG 且不超过 1 MiB。";
   if(manual)MessageBox.Show(note,"Qstamp · 托盘图标",MessageBoxButtons.OK,MessageBoxIcon.Information);
   else if(tray.Visible)Notify(note);
  }
 }
 void EnableTrayIcon(ContextMenuStrip menu){
  try{Directory.CreateDirectory(IconDirectory);}catch{}
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add("打开托盘图标目录",null,delegate{
   try{
    Directory.CreateDirectory(IconDirectory);
    Process.Start(new ProcessStartInfo(IconDirectory){UseShellExecute=true});
   }catch(Exception ex){MessageBox.Show(ex.Message,"Qstamp · 托盘图标");}
  });
  menu.Items.Add("重新加载托盘图标",null,delegate{RefreshTrayIcon(true);});
  menu.Items.Add(new ToolStripSeparator());
  RefreshTrayIcon(false);
  iconTimer.Interval=1500;iconTimer.Tick+=delegate{RefreshTrayIcon(false);};iconTimer.Start();
 }
 void RequestRemoval(bool onlyGroup){
  Face clicked=menuFace;
  if(clicked==null||!CanEdit())return;
  string gid=onlyGroup?CurrentGroup():null;
  if(onlyGroup&&gid==null)return;
  string id=clicked.id,oldRev=revision;
  BeginInvoke(new Action(delegate{
   if(!CanEdit()||oldRev!=revision)return;
   string message=onlyGroup?"从当前分组移除「"+clicked.name+"」？原图仍保存在全部表情中。":"把「"+clicked.name+"」移入 Qstamp 本地回收站？各组将隐藏这张图，不影响 QQ 收藏。";
   inDialog=true;
   try{
    if(MessageBox.Show(this,message,"Qstamp · 确认移除",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
    Lib d=Fresh();Face f=d.items.Single(a=>a.id==id);
    if(onlyGroup)f.groups=f.groups.Where(g=>g!=gid).ToArray();
    else f.trash=true;
    Commit(d);undoRev=d.rev;undoId=id;undoGroup=gid;
    LoadData();
    if(revision==d.rev)state.Text=onlyGroup?"已从本组移除，可点击「撤销移除」。":"已移入本地回收站，可点击「撤销移除」。";
   }catch(Exception ex){WriteError(ex);}finally{inDialog=false;}
  }));
 }
 void UndoRemove(){
  if(!CanEdit()||undoRev!=revision)return;
  try{
   Lib d=Fresh();Face f=d.items.Single(a=>a.id==undoId);
   if(undoGroup==null)f.trash=false;
   else f.groups=f.groups.Concat(new[]{undoGroup}).Distinct().ToArray();
   Commit(d);jumpToId=f.id;LoadData();
   if(revision==d.rev)state.Text="已撤销上次移除。";
  }catch(Exception ex){WriteError(ex);}
 }
 void PickFiles(){
  if(!CanEdit())return;
  using(OpenFileDialog dlg=new OpenFileDialog()){
   dlg.Multiselect=true;dlg.RestoreDirectory=true;
   dlg.Filter="图片文件|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp|所有文件|*.*";
   dlg.Title="添加到「"+(CurrentGroup()==null?"快速添加":groups.Text)+"」";
   inDialog=true;try{if(dlg.ShowDialog(this)!=DialogResult.OK)return;}finally{inDialog=false;}
   try{AddFiles(dlg.FileNames);}catch(Exception ex){WriteError(ex);}
  }
 }
 void FromClipboard(){
  if(!CanEdit())return;
  try{
   IDataObject c=Clipboard.GetDataObject();
   if(c!=null&&c.GetDataPresent(DataFormats.FileDrop)){
    string[] names=c.GetData(DataFormats.FileDrop) as string[];
    if(names!=null&&names.Length>0){AddFiles(names);return;}
   }
   string title="剪贴板_"+DateTime.Now.ToString("yyyyMMdd_HHmmss");
   if(c!=null&&c.GetDataPresent("PNG")){
    MemoryStream raw=c.GetData("PNG") as MemoryStream;
    if(raw!=null&&raw.Length<=MaxImageBytes){AddImages(null,raw.ToArray(),title);return;}
   }
   if(Clipboard.ContainsImage()){
    using(Image bitmap=Clipboard.GetImage())
    using(MemoryStream ms=new MemoryStream()){
     if(bitmap==null)throw new Exception("请重新复制一张图片。");
     bitmap.Save(ms,System.Drawing.Imaging.ImageFormat.Png);AddImages(null,ms.ToArray(),title);return;
    }
   }
   state.Text="剪贴板中没有可用图片。可以直接拖入图片文件。";
  }catch(Exception ex){WriteError(ex);}
 }
 const int MaxImageBytes=128*1024*1024;
 static string Kind(byte[] b){
  if(b.Length<12)return null;
  if(b[0]==137&&b[1]==80&&b[2]==78&&b[3]==71&&b[4]==13&&b[5]==10&&b[6]==26&&b[7]==10)return "png";
  if(b[0]==255&&b[1]==216&&b[2]==255)return "jpg";
  string magic=Encoding.ASCII.GetString(b,0,6);
  if(magic=="GIF89a"||magic=="GIF87a")return "gif";
  if(magic.StartsWith("RIFF")&&Encoding.ASCII.GetString(b,8,4)=="WEBP")return "webp";
  if(b[0]==66&&b[1]==77&&b.Length>=26)return "bmp";
  return null;
 }
 static string Digest(byte[] bytes){
  using(var hash=System.Security.Cryptography.SHA256.Create()){
   return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
  }
 }
 void AddFiles(string[] names){
  if(names==null||names.Length==0)return;
  AddImages(names,null,null);
 }
 void AddImages(string[] paths,byte[] clip,string label){
  if(!CanEdit())return;
  int count=paths==null?1:paths.Length;
  if(count>200){MessageBox.Show(this,"快速添加一次最多 200 张。大批量图片和 EIF 请用管理页导入。");return;}
  Lib d=Fresh();
  string gid=CurrentGroup();
  Category dest=gid==null?d.groups.FirstOrDefault(g=>g.name=="快速添加"):d.groups.Single(g=>g.id==gid);
  if(dest==null){dest=new Category{id=Guid.NewGuid().ToString(),name="快速添加"};d.groups.Add(dest);}
  var table=d.items.ToDictionary(a=>a.id);
  int added=0,linked=0,restored=0,duplicates=0,skipped=0;
  string focus=null,firstNew=null,mediaDir=Path.Combine(root,"media");
  Directory.CreateDirectory(mediaDir);
  for(int i=0;i<count;i++){
   byte[] b=clip;string name=label;
   if(paths!=null){
    try{
     var fi=new FileInfo(paths[i]);
     if(!fi.Exists||fi.Length>MaxImageBytes){skipped++;continue;}
     b=File.ReadAllBytes(fi.FullName);name=Path.GetFileNameWithoutExtension(fi.Name);
    }catch(IOException){skipped++;continue;}catch(UnauthorizedAccessException){skipped++;continue;}
   }
   string ext=b==null||b.Length>MaxImageBytes?null:Kind(b);
   if(ext==null){skipped++;continue;}
   if(ext!="webp"){
    try{using(var stream=new MemoryStream(b,false))using(var img=Image.FromStream(stream,false,true)){
     if(img.Width<1||img.Height<1||(long)img.Width*img.Height>65000000){skipped++;continue;}
    }}catch(ArgumentException){skipped++;continue;}catch(OutOfMemoryException){skipped++;continue;}
   }
   string id=Digest(b);Face f;
   if(!table.TryGetValue(id,out f)){
    f=new Face{id=id,name=name,groups=new[]{dest.id},tags="",ext=ext};
    table.Add(id,f);d.items.Add(f);added++;if(firstNew==null)firstNew=id;
   }else{
    bool known=f.groups.Contains(dest.id);
    if(known&&!f.trash)duplicates++;
    if(!known){f.groups=f.groups.Concat(new[]{dest.id}).ToArray();linked++;}
    if(f.trash){f.trash=false;restored++;}
   }
   string path=PathOf(f);
   if(!File.Exists(path)){
    string tmp=Path.Combine(mediaDir,Guid.NewGuid().ToString("N")+".part");
    try{File.WriteAllBytes(tmp,b);File.Move(tmp,path);}
    finally{if(File.Exists(tmp))try{File.Delete(tmp);}catch{}}
   }
   if(focus==null)focus=id;
  }
  if(focus==null){state.Text="没有可添加的图片。请选择 PNG、JPEG、GIF、BMP 或 WebP 原图。";return;}
  if(added+linked+restored>0)Commit(d);
  reloading=true;search.Clear();reloading=false;
  jumpToId=firstNew??focus;LoadData(dest.id);
  if(revision==d.rev)state.Text="已定位到「"+dest.name+"」 · 新增 "+added+"  关联 "+linked+"  还原 "+restored+"  重复 "+duplicates+"  跳过 "+skipped;
 }
 void Detach(string message){
  PreviewTrace(message);ReleaseTarget();
  state.Text=message+(registered?"  请从聊天输入框按 "+Shortcut+" 重新关联。":"  请重新设置快捷键。");
  if(!Visible)Notify(message);
 }
 static int Steps(int remainder,int delta){
  if((remainder<0&&delta>0)||(remainder>0&&delta<0))remainder=0;
  return remainder+delta;
 }
 static int BoundedPage(int current,int amount,int last){
  return Math.Max(0,Math.Min(last,current+amount));
 }
 void Turn(int amount){
  int p=BoundedPage(page,amount,lastPage);
  if(page==p)return;
  lastDirection=p>page?1:-1;page=p;anchorIndex=page*size;RenderPage(true);
 }
 public bool PreFilterMessage(ref Message m){
  // Only consume wheel messages for this window over its thumbnail area.
  if(m.Msg!=0x020A||!Visible||!Enabled||WindowState==FormWindowState.Minimized||groups.DroppedDown||reloading||actions.Visible||inDialog)return false;
  Control receiver=Control.FromChildHandle(m.HWnd);
  if(receiver==null||receiver.FindForm()!=this)return false;
  long packed=m.LParam.ToInt64();
  Point at=new Point(unchecked((short)packed),unchecked((short)(packed>>16)));
  if(!grid.RectangleToScreen(grid.ClientRectangle).Contains(at)){wheelUnits=0;return false;}
  StopZoom();
  int delta=unchecked((short)(m.WParam.ToInt64()>>16));
  int sum=Steps(wheelUnits,delta);
  wheelUnits=sum%120;
  if(sum/120!=0)Turn(-(sum/120));
  return true;
 }
 void Notify(string s){tray.ShowBalloonTip(2200,"Qstamp",s,ToolTipIcon.Info);}
 // The global hotkey toggles panel visibility, never the foreground HWND.
 // A preview or a transient foreground change must not turn closing into a new binding.
 static bool HotkeyClosesPanel(bool visible,FormWindowState state){
  return visible&&state!=FormWindowState.Minimized;
 }
 void HideForHotkey(){
  hidingPanel=true;
  try{
   ReleaseTarget(); // Cancel any queued paste before dismissing the preview.
   StopZoom();      // Invalidate async preview loads and dismiss the owned popup.
   Hide();
  }finally{hidingPanel=false;}
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==0x0312&&registered&&m.WParam.ToInt32()==activeSlot){
   if(captureExisting!=null){captureExisting();return;}
   if(inDialog||!Enabled||sendingPaste||openingPanel||hidingPanel)return;
   if(HotkeyClosesPanel(Visible,WindowState))HideForHotkey();
   else Pop(true);
   return;
  }
  // A click from a different top-level window must not reuse a stale chat target.
  if(m.Msg==0x0006&&!openingPanel&&!inDialog&&(m.WParam.ToInt64()&0xffff)!=0&&target!=IntPtr.Zero&&m.LParam!=IntPtr.Zero&&m.LParam!=target&&m.LParam!=Handle&&!IsPreviewWindow(m.LParam)){
   later.Stop();Detach("前台窗口已切换，现仅复制。");
  }
  base.WndProc(ref m);
 }
 [StructLayout(LayoutKind.Sequential)] struct NativePoint{public int x,y;}
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref NativePoint point);
 string LayoutPrefs{get{return Path.Combine(home,"Qstamp.display.txt");}}
 void SaveLayoutPrefs(object o,EventArgs args){
  try{File.WriteAllText(LayoutPrefs,(avoidInput.Checked?"1":"0")+(effects.Checked?"1":"0"));}
  catch{state.Text="显示偏好已生效，但未写入程序目录。";}
 }
 static int Clamp(int value,int low,int high){return Math.Max(low,Math.Min(high,value));}
 static int ReservedHeight(int windowHeight){
  return Math.Min(windowHeight,Clamp(windowHeight*3/10,180,310));
 }
 static Rectangle InputRegion(Rectangle chat,IntPtr handle,uint thread){
  int y=chat.Bottom-ReservedHeight(chat.Height);
  ThreadInfo gui=new ThreadInfo();gui.cbSize=(uint)Marshal.SizeOf(typeof(ThreadInfo));
  bool native=false;
  if(thread!=0&&GetGUIThreadInfo(thread,ref gui)&&gui.active==handle){
   Bounds4 child;
   if(gui.focus!=IntPtr.Zero&&gui.focus!=handle&&GetWindowRect(gui.focus,out child)
    &&child.bottom>child.top&&child.bottom-child.top<chat.Height/2&&child.right-child.left>=50
    &&child.top>=chat.Top&&child.bottom<=chat.Bottom){
    return Rectangle.Intersect(chat,Rectangle.FromLTRB(child.left-12,child.top-24,child.right+12,child.bottom+12));
   }
   if(gui.caret!=IntPtr.Zero&&gui.rect.bottom>gui.rect.top){
    NativePoint caret=new NativePoint{x=gui.rect.left,y=gui.rect.top};
    if(ClientToScreen(gui.caret,ref caret)&&chat.Contains(caret.x,caret.y)){
     native=true;
     if(caret.y<chat.Top+chat.Height/2)return Rectangle.Intersect(chat,new Rectangle(chat.Left,caret.y-85,chat.Width,186));
     y=Math.Min(y,caret.y-105);
    }
   }
  }
  Point cursor=Cursor.Position;
  if(!native&&chat.Contains(cursor)&&cursor.Y>chat.Top+chat.Height/2)y=Math.Min(y,cursor.Y-82);
  return Rectangle.FromLTRB(chat.Left,Math.Max(chat.Top,y),chat.Right,chat.Bottom);
 }
 static Rectangle PlacePanel(Rectangle area,Rectangle chat,Rectangle avoid,int w,int h,int minHeight){
  const int gap=12;
  int x=Clamp(chat.Right-w-gap,area.Left,area.Right-w);
  int y=Clamp(chat.Bottom-h-gap,area.Top,area.Bottom-h);
  if(chat.Right+gap+w<=area.Right)return new Rectangle(chat.Right+gap,y,w,h);
  if(chat.Left-gap-w>=area.Left)return new Rectangle(chat.Left-gap-w,y,w,h);
  if(avoid.Top-gap-h>=area.Top)return new Rectangle(x,avoid.Top-gap-h,w,h);
  if(avoid.Bottom+gap+h<=area.Bottom)return new Rectangle(x,avoid.Bottom+gap,w,h);
  if(avoid.Right+gap+w<=area.Right)return new Rectangle(avoid.Right+gap,y,w,h);
  if(avoid.Left-gap-w>=area.Left)return new Rectangle(avoid.Left-gap-w,y,w,h);
  // Temporarily reduce the number of visible rows when the input area needs space.
  int above=avoid.Top-gap-area.Top,below=area.Bottom-avoid.Bottom-gap;
  int height=Math.Min(h,Math.Max(minHeight,Math.Max(above,below)));
  int top=above>=below?area.Top:Math.Max(area.Top,area.Bottom-height);
  return new Rectangle(x,top,w,height);
 }
 const int MinClientWidth=360,MinClientHeight=432;
 static readonly Size DefaultPanelSize=new Size(604,577);
 Size preferred=DefaultPanelSize,dragSize;
 readonly Timer layoutTimer=new Timer();
 bool applyingLayout,dragging,settingBounds;
 int columns=6,rows=4,anchorIndex;
 Button manageButton,libraryButton,addButton,clipboardButton;
 readonly Label searchLabel=new Label(),formatLabel=new Label();
 string SizePrefs{get{return Path.Combine(home,"Qstamp.window-size.txt");}}
 static int GridColumns(int width){return Clamp((width-28)/96,3,80);}
 static int GridRows(int width,int height){return Clamp((height-(width<580?248:209))/92,2,48);}
 static int PageForAnchor(int index,int count,int capacity){
  return Clamp(index,0,Math.Max(0,count-1))/capacity;
 }
 static Size ReadPanelSize(string path){
  try{
   string[] parts=File.ReadAllText(path).Trim().Split('x');
   int w,h;
   if(parts.Length==2&&Int32.TryParse(parts[0],out w)&&Int32.TryParse(parts[1],out h)
      &&w>=MinClientWidth&&h>=MinClientHeight&&w<=32767&&h<=32767)return new Size(w,h);
  }catch{}
  return DefaultPanelSize;
 }
 void SavePanelSize(){
  try{File.WriteAllText(SizePrefs,preferred.Width+"x"+preferred.Height);}
  catch{state.Text="本次已调整大小，未能保存窗口尺寸。";}
 }
 Size OnScreenSize(Rectangle area){
  Size outer=SizeFromClientSize(preferred);
  return new Size(Math.Min(outer.Width,area.Width),Math.Min(outer.Height,area.Height));
 }
 void ApplyBounds(Rectangle dest){
  settingBounds=true;
  try{Bounds=dest;}finally{settingBounds=false;}
  LayoutPanel();
 }
 void RestorePanelSize(){
  if(inDialog||stopping)return;
  preferred=DefaultPanelSize;
  Rectangle area=Screen.FromControl(this).WorkingArea;
  if(WindowState!=FormWindowState.Normal)WindowState=FormWindowState.Normal;
  Size s=OnScreenSize(area);
  ApplyBounds(new Rectangle(Clamp(Left,area.Left,area.Right-s.Width),Clamp(Top,area.Top,area.Bottom-s.Height),s.Width,s.Height));
  SavePanelSize();
 }
 void InitPanelSize(){
  MinimumSize=SizeFromClientSize(new Size(MinClientWidth,MinClientHeight));
  preferred=ReadPanelSize(SizePrefs);
  Size=OnScreenSize(Screen.FromPoint(Cursor.Position).WorkingArea);
  layoutTimer.Interval=45;
  layoutTimer.Tick+=delegate{LayoutPanel();};
  ResizeBegin+=delegate{dragging=true;dragSize=ClientSize;};
  ClientSizeChanged+=delegate{
   if(settingBounds||stopping||applyingLayout||WindowState==FormWindowState.Minimized)return;
   if(dragging){if(!layoutTimer.Enabled)layoutTimer.Start();}
   else LayoutPanel();
  };
  ResizeEnd+=delegate{
   dragging=false;
   if(stopping||WindowState!=FormWindowState.Normal)return;
   LayoutPanel();
   if(!openingPanel&&!settingBounds&&dragSize!=ClientSize){
    preferred=ClientSize;SavePanelSize();
   }
  };
  LayoutPanel();
 }
 string PanelHint(){
  string usage=ClientSize.Width<460?"滚轮翻页":ClientSize.Width<580?"右键编辑  ·  滚轮翻页":"右键编辑  ·  Ctrl + F 搜索  ·  滚轮翻页";
  return all.Count+" 张  ·  "+usage+"  ·  Esc 隐藏";
 }
 void LayoutPanel(){
  if(stopping||applyingLayout)return;
  layoutTimer.Stop();
  int w=ClientSize.Width,h=ClientSize.Height;
  if(WindowState==FormWindowState.Minimized||w<MinClientWidth||h<MinClientHeight)return;
  applyingLayout=true;SuspendLayout();grid.SuspendLayout();
  try{
   bool small=w<580;
   int gw=w-28,gh=h-(small?248:209),y=55+gh+10;
   int bw=small?50:68;
   int groupWidth=small?Clamp((w-126)/3,86,155):Clamp(w/3,170,250);
   groups.SetBounds(14,16,groupWidth,28);
   searchLabel.SetBounds(groups.Right+6,15,34,28);
   libraryButton.SetBounds(w-14-bw,12,bw,32);
   manageButton.SetBounds(libraryButton.Left-6-bw,12,bw,32);
   int sx=searchLabel.Right+3;
   search.SetBounds(sx,16,manageButton.Left-7-sx,28);
   grid.SetBounds(14,55,gw,gh);
   int navX=small?(w-269)/2:w-283;
   back.SetBounds(navX,y,76,32);
   jump.SetBounds(navX+81,y+4,53,28);
   counter.SetBounds(navX+135,y,64,32);
   next.SetBounds(navX+200,y,69,32);
   int optionsY=small?y+39:y;
   int toolsY=optionsY+43;
   paste.SetBounds(14,optionsY,small?114:139,32);
   keep.SetBounds(small?128:153,optionsY,small?125:141,32);
   int actionWidth=small?(gw-12)/3:116;
   addButton.SetBounds(14,toolsY,actionWidth,32);
   clipboardButton.SetBounds(addButton.Right+6,toolsY,small?actionWidth:138,32);
   undoButton.SetBounds(clipboardButton.Right+6,toolsY,small?actionWidth:104,32);
   formatLabel.Visible=!small;
   int formatWidth=small?Math.Min(106,w-270):109;
   clipMode.SetBounds(w-14-formatWidth,(small?optionsY:toolsY)+4,formatWidth,28);
   formatLabel.SetBounds(clipMode.Left-49,toolsY,45,32);
   binding.SetBounds(14,h-63,gw,22);
   state.Top=h-41;hotButton.Top=h-40;
   if(state.Text.EndsWith("Esc 隐藏",StringComparison.Ordinal))state.Text=PanelHint();
   PlaceShortcutButton();
   int newCols=GridColumns(w),newRows=GridRows(w,h);
   bool changed=columns!=newCols||rows!=newRows;
   columns=newCols;rows=newRows;size=columns*rows;
   string title="Qstamp 3.1.3  ·  快速选图   "+columns+" × "+rows+"  ·  "+size+" 张/页";
   if(Text!=title)Text=title;
   if(changed){
    wheelUnits=0;
    lastPage=Math.Max(0,(found.Count-1)/size);
    page=PageForAnchor(anchorIndex,found.Count,size);
    if(ready&&revision!=null&&!openingPanel&&Visible)RenderPage(false);
   }
   if(!changed)PositionTiles();
  }finally{grid.ResumeLayout(false);ResumeLayout(false);applyingLayout=false;}
 }
 void PositionTiles(){
  int stepX=Math.Min(110,grid.ClientSize.Width/columns);
  int stepY=Math.Min(106,grid.ClientSize.Height/rows);
  int x0=(grid.ClientSize.Width-stepX*columns)/2+(stepX-86)/2;
  int y0=(grid.ClientSize.Height-stepY*rows)/2+(stepY-82)/2;
  int count=Math.Min(cells.Count,Math.Min(size,found.Count-page*size));
  for(int i=0;i<count;i++){
   Tile tile=cells[i];
   int x=x0+(i%columns)*stepX,y=y0+(i/columns)*stepY;
   if(tile.Left!=x||tile.Top!=y)tile.SetBounds(x,y,86,82);
  }
 }
 void PositionFor(IntPtr w){
  Rectangle area=Screen.FromHandle(w).WorkingArea;Bounds4 r;
  Size outer=OnScreenSize(area);
  int normal=outer.Height,width=outer.Width;
  Rectangle dest=new Rectangle(area.Left+Math.Max(0,(area.Width-width)/2),area.Top+Math.Max(0,(area.Height-normal)/2),width,normal);
  if(target!=IntPtr.Zero&&GetWindowRect(w,out r)){
   Rectangle chat=Rectangle.Intersect(area,Rectangle.FromLTRB(r.left,r.top,r.right,r.bottom));
   if(chat.Width>0&&chat.Height>0){
    if(avoidInput.Checked)dest=PlacePanel(area,chat,InputRegion(chat,w,targetThread),width,normal,MinimumSize.Height);
    else dest=new Rectangle(Clamp(chat.Right-width-12,area.Left,area.Right-width),Clamp(chat.Bottom-normal-78,area.Top,area.Bottom-normal),width,normal);
   }
  }
  ApplyBounds(dest);
 }
 void Pop(bool hot){
  if(inDialog||sendingPaste||openingPanel||hidingPanel||!Enabled)return;
  IntPtr w=GetForegroundWindow();
  ReleaseTarget();wheelUnits=0;
  if(hot)BindWindow(w);
  openingPanel=true;
  try{
   WindowState=FormWindowState.Normal;PositionFor(w);
   Show();Activate();SetForegroundWindow(Handle);
   string stamp=IndexStamp();
   if(ready&&revision!=null&&stamp!=null&&stamp==loadedStamp){
    Display();
    state.Text=PanelHint();
   }else LoadData();
   search.Focus();search.SelectAll();
  }
  finally{openingPanel=false;}
  if(previewMode==PreviewAutoMode&&Visible&&!stopping){Tile hover=HoveredTile();if(hover!=null)StartZoom(hover);}

 }
 string loadedStamp;
 string IndexStamp(){
  try{
   FileInfo info=new FileInfo(Path.Combine(root,"library.json"));
   return root+"|"+info.LastWriteTimeUtc.Ticks+"|"+info.Length;
  }catch{return null;}
 }
 void LoadData(string showGroup=null){
  reloading=true;wheelUnits=0;
  try{
   string old=showGroup??(groups.SelectedItem==null?"all":((Category)groups.SelectedItem).id);
   loadedStamp=IndexStamp();
   Lib data=ReadLibrary(root);
   revision=data.rev;undoButton.Enabled=undoRev==revision;
   all=data.items.Where(a=>!a.trash&&a.groups!=null&&formats.Contains(a.ext)&&Regex.IsMatch(a.id??"",@"\A[0-9a-f]{64}\z")).OrderByDescending(a=>a.pin).ToList();
   groups.Items.Clear();groups.Items.Add(new Category{id="all",name="全部表情"});
   groups.Items.Add(new Category{id="pin",name="置顶"});groups.Items.Add(new Category{id="recent",name="本次最近使用"});
   foreach(Category g in data.groups)groups.Items.Add(g);
   groups.SelectedIndex=Math.Max(0,groups.Items.Cast<Category>().ToList().FindIndex(g=>g.id==old));
   state.Text=PanelHint();
   Display();
  }catch(Exception e){found.Clear();revision=null;jumpToId=null;undoButton.Enabled=false;all.Clear();lastPage=page=0;back.Enabled=next.Enabled=false;jump.Text="0";counter.Text="/ 0";ClearGrid();state.Text="读取失败，请点「换库」。"+e.Message;}
  finally{reloading=false;}
 }
 sealed class BufferedGrid : Panel {
  public BufferedGrid(){DoubleBuffered=true;ResizeRedraw=true;}
 }
 sealed class Tile : PictureBox {
  public int tint;
  public int downVersion;
  public Tile(){DoubleBuffered=true;}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   if(tint>0)using(SolidBrush wash=new SolidBrush(Color.FromArgb(tint,Color.White)))e.Graphics.FillRectangle(wash,ClientRectangle);
  }
 }
 sealed class Preview : IDisposable {
  public Image image;
  public MemoryStream data;
  public bool failed;
  public void Dispose(){if(image!=null)image.Dispose();if(data!=null)data.Dispose();}
 }
 sealed class Job {
  public int epoch,index;
  public string key,path;
  public bool animated;
 }
 readonly List<Tile> cells=new List<Tile>();
 readonly Dictionary<string,Preview> cache=new Dictionary<string,Preview>();
 readonly LinkedList<string> lru=new LinkedList<string>();
 readonly HashSet<string> displayed=new HashSet<string>();
 readonly List<Preview> animations=new List<Preview>();
 readonly Queue<Job> queue=new Queue<Job>();
 readonly Timer settle=new Timer(),fade=new Timer();
 readonly Stopwatch slide=new Stopwatch(),sincePage=new Stopwatch();
 readonly ToolStripMenuItem effects=new ToolStripMenuItem("翻页淡入效果"){Checked=true,CheckOnClick=true};
 readonly ToolStripMenuItem avoidInput=new ToolStripMenuItem("自动避开聊天输入区"){Checked=true,CheckOnClick=true};
 List<Face> found=new List<Face>();
 int epoch,working,lastDirection=1;
 bool stopping,ready;
 const int cacheLimit=192;
 // Keep one nonactivating popup handle for the entire panel lifetime.
 sealed class ZoomPicture : PictureBox {
  public ZoomPicture(){SetStyle(ControlStyles.Selectable,false);TabStop=false;}
  protected override void WndProc(ref Message m){
   if(m.Msg==0x0084){m.Result=new IntPtr(-1);return;}
   if(m.Msg==0x0021){m.Result=new IntPtr(3);return;}
   base.WndProc(ref m);
  }
 }
 sealed class ZoomWindow : Form {
  readonly ZoomPicture picture=new ZoomPicture();
  public ZoomWindow(){
   AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.None;
   ShowInTaskbar=false;StartPosition=FormStartPosition.Manual;
   MaximizeBox=false;MinimizeBox=false;TopMost=true;
   BackColor=Color.White;DoubleBuffered=true;
   picture.BackColor=Color.White;picture.SizeMode=PictureBoxSizeMode.Zoom;
   picture.TabStop=false;
   Controls.Add(picture);
  }
  protected override bool ShowWithoutActivation{get{return true;}}
  protected override CreateParams CreateParams{
   get{
    CreateParams cp=base.CreateParams;
    cp.ExStyle|=0x08000000|0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
    return cp;
   }
  }
  protected override void WndProc(ref Message m){
   if(m.Msg==0x0084){m.Result=new IntPtr(-1);return;} // HTTRANSPARENT
   if(m.Msg==0x0021){m.Result=new IntPtr(3);return;} // MA_NOACTIVATE
   base.WndProc(ref m);
  }
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   using(Pen edge=new Pen(Color.FromArgb(166,188,222)))
    e.Graphics.DrawRectangle(edge,0,0,ClientSize.Width-1,ClientSize.Height-1);
  }
  public void Present(Form owner,Rectangle area,Image image){
   if(Owner!=owner)Owner=owner;
   Bounds=area;
   picture.SetBounds(6,6,area.Width-12,area.Height-12);
   picture.Image=image;
   if(!Visible)Show();
  }
  public void Dismiss(){
   if(IsDisposed)return;
   picture.Image=null;if(Visible)Hide();
  }
 }
 // Pick a side that can fit the image without covering the hovered thumbnail.
 static Rectangle ZoomBounds(Rectangle work,Rectangle tile,int iw,int ih){
  const int gap=10,pad=12;
  int left=tile.Left-work.Left-gap,right=work.Right-tile.Right-gap;
  int above=tile.Top-work.Top-gap,below=work.Bottom-tile.Bottom-gap;
  if(iw<1||ih<1||work.Width<=pad||work.Height<=pad)return Rectangle.Empty;
  int spanX=Math.Max(left,right),spanY=Math.Max(above,below);
  double limit=Math.Min(384.0/Math.Max(iw,ih),Math.Min((work.Width-pad)/(double)iw,(work.Height-pad)/(double)ih));
  double sideScale=Math.Min(limit,(spanX-pad)/(double)iw);
  double vertScale=Math.Min(limit,(spanY-pad)/(double)ih);
  double scale=Math.Max(sideScale,vertScale);
  if(scale<=0)return Rectangle.Empty;
  int w=Math.Max(1,(int)Math.Floor(iw*scale))+pad;
  int h=Math.Max(1,(int)Math.Floor(ih*scale))+pad;
  int x=tile.Left+(tile.Width-w)/2,y=tile.Top+(tile.Height-h)/2;
  if(sideScale>=vertScale)x=right>=left?tile.Right+gap:tile.Left-gap-w;
  else y=above>=below?tile.Top-gap-h:tile.Bottom+gap;
  return new Rectangle(Clamp(x,work.Left,work.Right-w),Clamp(y,work.Top,work.Bottom-h),w,h);
 }
 int zoomDelay,zoomLoadingVersion=-1;
 bool zoomDismissing;
 readonly Timer zoomTimer=new Timer();
 readonly Stopwatch zoomClock=new Stopwatch();
 Tile zoomTile,blockedTile;
 Face zoomFace;
 int zoomVersion,zoomPage;
 ZoomWindow zoomWindow;
 Preview zoomOriginal;
 bool IsPreviewWindow(IntPtr w){
  return w!=IntPtr.Zero&&zoomWindow!=null&&!zoomWindow.IsDisposed&&zoomWindow.IsHandleCreated&&w==zoomWindow.Handle;
 }
 void StopZoom(){
  if(zoomDismissing)return;
  if(zoomTile==null&&zoomOriginal==null&&(zoomWindow==null||!zoomWindow.Visible))return;
  zoomVersion++;zoomTimer.Stop();zoomClock.Reset();
  zoomTile=null;zoomFace=null;
  Preview data=zoomOriginal;zoomOriginal=null;
  zoomDismissing=true;
  try{if(zoomWindow!=null&&!zoomWindow.IsDisposed)zoomWindow.Dismiss();}
  finally{zoomDismissing=false;if(data!=null)data.Dispose();}
 }
 bool ZoomAllowed(Tile t,Face f){
  if(stopping||IsDisposed||Disposing||!Visible||!Enabled||WindowState==FormWindowState.Minimized
   ||inDialog||openingPanel||hidingPanel||dragging||applyingLayout||reloading||actions.Visible||groups.DroppedDown||clipMode.DroppedDown
   ||later.Enabled||sendingPaste||previewMode==PreviewOffMode||Control.MouseButtons!=MouseButtons.None
   ||t==null||(previewMode==PreviewAutoMode&&t==blockedTile)||t.IsDisposed||!t.IsHandleCreated||!t.Visible
   ||f==null||t.Tag!=f||!t.ClientRectangle.Contains(t.PointToClient(Cursor.Position)))return false;
  IntPtr front=GetForegroundWindow();
  return front==Handle||IsPreviewWindow(front)||(previewMode==PreviewAutoMode&&keep.Checked&&target!=IntPtr.Zero&&front==target);
 }
 void RequestZoom(Tile t,int delay){
  Face f=t==null?null:t.Tag as Face;
  if(!ZoomAllowed(t,f))return;
  if(t==zoomTile&&f==zoomFace&&(zoomOriginal!=null||zoomLoadingVersion==zoomVersion||zoomTimer.Enabled))return;
  StopZoom();
  if(!ZoomAllowed(t,f))return;
  zoomTile=t;zoomFace=f;zoomPage=epoch;zoomVersion++;zoomDelay=delay;
  zoomClock.Restart();zoomTimer.Interval=Math.Max(1,delay);zoomTimer.Start();
 }
 void StartZoom(Tile t){
  if(stopping)return;
  if(previewMode!=PreviewAutoMode)return;
  if(t==zoomTile||t==blockedTile)return;
  RequestZoom(t,previewDelay);
 }
 void ZoomLeave(Tile t){
  if(t==blockedTile)blockedTile=null;
  if(t==zoomTile)StopZoom();
 }
 void ZoomPress(Tile t){
  blockedTile=t;StopZoom();
 }
 async void ZoomTick(object sender,EventArgs args){
  if(stopping)return;
  zoomTimer.Stop();
  Tile t=zoomTile;Face f=zoomFace;
  if(zoomPage!=epoch||!ZoomAllowed(t,f)){StopZoom();return;}
  long remaining=zoomDelay-zoomClock.ElapsedMilliseconds;
  if(remaining>0){zoomTimer.Interval=(int)remaining;zoomTimer.Start();return;}
  int version=zoomVersion;
  if(zoomOriginal!=null||zoomLoadingVersion==version)return;
  zoomLoadingVersion=version;
  Preview loaded=null;
  try{
   Job request=new Job{path=PathOf(f),animated=true};
   loaded=await Task.Run(()=>Decode(request));
   if(version!=zoomVersion||stopping)return;
   if(zoomPage!=epoch||loaded.failed||!ZoomAllowed(t,f)){StopZoom();return;}
   Rectangle tile=t.RectangleToScreen(t.ClientRectangle);
   Rectangle area=ZoomBounds(Screen.FromRectangle(tile).WorkingArea,tile,loaded.image.Width,loaded.image.Height);
   if(area.IsEmpty){StopZoom();return;}
   tip.Hide(t);
   if(version!=zoomVersion)return;
   if(!ZoomAllowed(t,f)){StopZoom();return;}
   if(zoomWindow==null||zoomWindow.IsDisposed)zoomWindow=new ZoomWindow();
   zoomOriginal=loaded;loaded=null;
   previewUsedSinceBinding=target!=IntPtr.Zero;
   zoomWindow.Present(this,area,zoomOriginal.image);
  }catch(Exception){
   if(version==zoomVersion)StopZoom();
  }finally{if(zoomLoadingVersion==version)zoomLoadingVersion=-1;if(loaded!=null)loaded.Dispose();}
 }
 void InitZoom(){
  zoomTimer.Tick+=ZoomTick;
  Deactivate+=delegate{StopZoom();};
  Move+=delegate{StopZoom();};
  ResizeBegin+=delegate{StopZoom();};
  ClientSizeChanged+=delegate{StopZoom();};
  actions.Opening+=delegate{StopZoom();};
  VisibleChanged+=delegate{if(!Visible)StopZoom();};
 }
 void EnsureTiles(int count){
  while(cells.Count<count){
   Tile tile=new Tile{Size=new Size(86,82),Margin=new Padding(5),SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand,BackColor=Color.White,Visible=false,ContextMenuStrip=actions};
   tile.MouseEnter+=delegate{StartZoom(tile);};
   tile.MouseMove+=delegate{StartZoom(tile);};
   tile.MouseLeave+=delegate{ZoomLeave(tile);};
   tile.MouseDown+=delegate(object sender,MouseEventArgs e){tile.downVersion=epoch;bool hadPreview=zoomOriginal!=null;ZoomPress(tile);if(e.Button==MouseButtons.Left&&hadPreview)PreviewTrace("预览后的鼠标按下，等待选图点击");};
   tile.MouseClick+=delegate(object sender,MouseEventArgs e){
    Face f=tile.Tag as Face;
    if(e.Button==MouseButtons.Left&&tile.downVersion==epoch&&f!=null&&tile.Image!=null)Pick(f);
   };
   tile.MouseHover+=delegate{AnimateOnHover(tile);};
   cells.Add(tile);grid.Controls.Add(tile);
  }
 }
 void InitTiles(){
  InitZoom();
  settle.Interval=155;
  settle.Tick+=delegate{settle.Stop();if(Visible&&!stopping)WarmNearby();};
  fade.Interval=16;
  fade.Tick+=delegate{
   int value=Math.Max(0,135-(int)Math.Min(140,slide.ElapsedMilliseconds)*135/105);
   if(!effects.Checked||!Visible)value=0;
   foreach(Tile t in cells)if(t.tint!=0){t.tint=value;t.Invalidate();}
   if(value==0)fade.Stop();
  };
  VisibleChanged+=delegate{
   if(stopping||!ready)return;
   if(!Visible)ClearGrid();
  };
 }
 static Preview Decode(Job job){
  Preview p=new Preview();
  try{
   FileInfo file=new FileInfo(job.path);
   if(!file.Exists||file.Length>32*1024*1024)throw new InvalidDataException();
   p.data=new MemoryStream(File.ReadAllBytes(job.path),false);
   p.image=Image.FromStream(p.data,false,false);
   if((long)p.image.Width*p.image.Height>18000000)throw new InvalidDataException();
   if(job.animated)return p;
   int w=p.image.Width,h=p.image.Height;
   double scale=Math.Min(86.0/w,82.0/h);
   Bitmap thumb=new Bitmap(Math.Max(1,(int)Math.Round(scale*w)),Math.Max(1,(int)Math.Round(scale*h)),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
   try{
    using(Graphics g=Graphics.FromImage(thumb)){
     g.Clear(Color.Transparent);
     g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
     g.DrawImage(p.image,new Rectangle(0,0,thumb.Width,thumb.Height),0,0,w,h,GraphicsUnit.Pixel);
    }
   }catch{thumb.Dispose();throw;}
   p.Dispose();p.data=null;p.image=thumb;return p;
  }catch{
   p.Dispose();
   return new Preview{image=SystemIcons.Information.ToBitmap(),failed=true};
  }
 }
 void Touch(string key){
  lru.Remove(key);lru.AddLast(key);
 }
 void TrimCache(){
  int limit=Math.Max(cacheLimit,displayed.Count+96);
  while(cache.Count>limit&&lru.Count>0){
   string k=lru.First.Value;lru.RemoveFirst();
   if(displayed.Contains(k)){lru.AddLast(k);continue;}
   cache[k].Dispose();cache.Remove(k);
  }
 }
 void Launch(){
  while(working<2&&queue.Count!=0&&!stopping)Pump();
 }
 async void Pump(){
  working++;
  try{
   while(queue.Count!=0&&!stopping){
    Job job=queue.Dequeue();
    if(job.epoch!=epoch)continue;
    if(!job.animated&&cache.ContainsKey(job.key))continue;
    Preview result=await System.Threading.Tasks.Task.Run(()=>Decode(job));
    if(stopping||IsDisposed||job.epoch!=epoch){result.Dispose();continue;}
    Tile cell=job.index<0?null:cells[job.index];
    Face f=cell==null?null:cell.Tag as Face;
    if(job.animated){
     if(result.failed||f==null||f.id!=job.key){result.Dispose();continue;}
     if(animations.Count>=24){
      if(inDialog){animatedKeys.Remove(job.key);result.Dispose();continue;}
      Preview oldest=animations[0];
      foreach(Tile t in cells)if(t.Image==oldest.image){
       Face old=t.Tag as Face;
       Preview thumb;
       t.Image=old!=null&&cache.TryGetValue(old.id,out thumb)?thumb.image:null;
       if(old!=null)animatedKeys.Remove(old.id);
       break;
      }
      animations.RemoveAt(0);oldest.Dispose();
     }
     animations.Add(result);cell.Image=result.image;
    }else{
     if(cache.ContainsKey(job.key)){result.Dispose();continue;}
     cache.Add(job.key,result);Touch(job.key);
     if(f!=null&&f.id==job.key){
      cell.Image=result.image;
      if(result.failed)tip.SetToolTip(cell,f.name+"  无法预览，可复制原文件");
     }
     TrimCache();
    }
   }
  }catch(Exception ex){if(!stopping&&!IsDisposed)state.Text="缩略图读取失败  "+ex.Message;}
  finally{working--;}
 }
 void Enqueue(Face f,int index,bool animated){
  queue.Enqueue(new Job{epoch=epoch,index=index,key=f.id,path=PathOf(f),animated=animated});
 }
 readonly HashSet<string> animatedKeys=new HashSet<string>();
 void AnimateOnHover(Tile tile){
  Face f=tile.Tag as Face;
  if(stopping||dragging||inDialog||!Visible||f==null||f.ext!="gif"||tile.Image==null||!animatedKeys.Add(f.id))return;
  Enqueue(f,cells.IndexOf(tile),true);Launch();
 }
 void WarmNearby(){
  if(!dragging&&cells.Count>size+32){
   grid.SuspendLayout();
   try{
    while(cells.Count>size+32){
     int n=cells.Count-1;Tile spare=cells[n];
     cells.RemoveAt(n);spare.ContextMenuStrip=null;spare.Dispose();
    }
   }finally{grid.ResumeLayout(false);}
  }
  for(int i=0;i<Math.Min(size,cells.Count)&&animatedKeys.Count<24;i++){
   Face f=cells[i].Tag as Face;
   if(f!=null&&f.ext=="gif"&&animatedKeys.Add(f.id))Enqueue(f,i,true);
  }
  foreach(int direction in new[]{lastDirection,-lastDirection}){
   int at=(page+direction)*size;
   if(at<0||at>=found.Count)continue;
   for(int k=at;k<Math.Min(found.Count,at+Math.Min(size,48));k++){
    Face f=found[k];if(!cache.ContainsKey(f.id))Enqueue(f,-1,false);
   }
  }
  Launch();
 }
 void StopPage(){
  StopZoom();blockedTile=null;
  epoch++;queue.Clear();displayed.Clear();settle.Stop();fade.Stop();
  foreach(Tile t in cells)if(t!=null){t.tint=0;t.Image=null;t.Tag=null;}
  foreach(Preview p in animations)p.Dispose();animations.Clear();
  animatedKeys.Clear();
 }
 void ClearGrid(){
  StopPage();
  foreach(Tile t in cells)if(t!=null)t.Visible=false;
 }
 void DestroyPreviews(){
  stopping=true;StopZoom();if(zoomWindow!=null){zoomWindow.Dispose();zoomWindow=null;}zoomTimer.Dispose();layoutTimer.Stop();layoutTimer.Dispose();ClearGrid();settle.Dispose();fade.Dispose();
  foreach(Preview p in cache.Values)p.Dispose();cache.Clear();lru.Clear();
 }
 void RenderPage(bool transition){
  bool smooth=transition&&effects.Checked&&(!sincePage.IsRunning||sincePage.ElapsedMilliseconds>110);
  sincePage.Restart();
  back.Enabled=page>0;next.Enabled=page<lastPage;PageNumber();
  grid.SuspendLayout();
  try{
   StopPage();
   int start=page*size;
   int count=Math.Max(0,Math.Min(size,found.Count-start));
   EnsureTiles(count);PositionTiles();
   for(int i=count;i<cells.Count;i++){
    Tile spare=cells[i];spare.Visible=false;tip.SetToolTip(spare,null);
   }
   for(int i=0;i<count;i++){
    Tile tile=cells[i];
    Face f=found[start+i];
    displayed.Add(f.id);tile.Tag=f;
    Preview p;
    string hint=f.name+"  "+f.tags;
    if(cache.TryGetValue(f.id,out p)){
     Touch(f.id);tile.Image=p.image;
     if(p.failed)hint+="  无法预览，可复制原文件";
    }else Enqueue(f,i,false);
    tile.tint=smooth?135:0;tile.Visible=true;
    tip.SetToolTip(tile,hint);
   }
  }finally{grid.ResumeLayout();}
  if(smooth){slide.Restart();fade.Start();}
  TrimCache();Launch();settle.Start();
 }
 string PathOf(Face a){return Path.Combine(root,"media",a.id+"."+a.ext);}
 void Display(){
  Category category=groups.SelectedItem as Category;if(category==null)return;
  var items=all.AsEnumerable();
  if(category.id=="pin")items=items.Where(a=>a.pin);
  else if(category.id=="recent")items=items.Where(a=>recent.Contains(a.id)).OrderBy(a=>recent.IndexOf(a.id));
  else if(category.id!="all")items=items.Where(a=>a.groups.Contains(category.id));
  string[] words=SearchTerms(search.Text);
  if(words.Length>0)items=items.Where(x=>Matches(x,words));
  found=items.ToList();
  if(jumpToId!=null){
   int index=found.FindIndex(a=>a.id==jumpToId);if(index>=0){anchorIndex=index;page=index/size;}
   jumpToId=null;
  }
  int last=Math.Max(0,(found.Count-1)/size);lastPage=last;page=BoundedPage(page,0,last);
  if(anchorIndex/size!=page||anchorIndex>=found.Count)anchorIndex=page*size;
  tip.SetToolTip(search,"Ctrl + F 搜索当前分组的名称和标签。多个关键词同时匹配。");
  tip.SetToolTip(jump,"Ctrl + G 定位此框，输入页码并回车。");
  tip.SetToolTip(counter,"点击跳到最后一页");
  RefreshShortcutLabels();
  tip.SetToolTip(clipMode,"自动优先使用静态图片，GIF 和 WebP 走原文件。图片模式会将 GIF 转为静态图。");
  tip.SetToolTip(binding,"请先核对目标应用和聊天对象。面板无法辨别同一窗口内的不同会话。");
  tip.SetToolTip(keep,"勾选后保持当前分组、搜索和页码。关闭后下次启动仍记住该选项。");
  ready=true;RenderPage(false);
 }
 // 0: automatic, 1: image only, 2: original file. QQ retains its tested mixed format.
 static int TransferKind(int mode,string ext,bool qq){
  if(mode==2||ext=="webp")return 2;
  if(mode==1)return 1;
  if(ext=="gif")return 2;
  return qq?0:1;
 }
 void CopyFace(Face a,string path){
  int mode=clipMode.SelectedIndex;
  int kind=TransferKind(mode,a.ext,String.Equals(targetApp,"QQ",StringComparison.OrdinalIgnoreCase));
  if(mode==1&&a.ext=="webp")throw new Exception("WebP 请使用自动或原文件模式。");
  DataObject obj=new DataObject();
  Bitmap bitmap=null;MemoryStream png=null;
  try{
   if(kind!=1)obj.SetData(DataFormats.FileDrop,new string[]{path});
   if(kind!=2){
    if(new FileInfo(path).Length>=32*1024*1024)throw new Exception("图片太大，请切换至原文件。");
    using(Image src=Image.FromFile(path)){
     if((long)src.Width*src.Height>=18000000)throw new Exception("像素过多，请切换至原文件。");
     bitmap=new Bitmap(src.Width,src.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb);
     using(Graphics g=Graphics.FromImage(bitmap)){g.Clear(Color.White);g.DrawImageUnscaled(src,0,0);}
     if(a.ext=="png")png=new MemoryStream(File.ReadAllBytes(path),false);
     else if(kind==1){
      png=new MemoryStream();
      using(Bitmap still=new Bitmap(src)){still.Save(png,System.Drawing.Imaging.ImageFormat.Png);}
      png.Position=0;
     }
    }
    if(kind==0)obj.SetData(DataFormats.Bitmap,bitmap);
    if(png!=null)obj.SetData("PNG",false,png);
    if(kind==1)obj.SetData(DataFormats.Bitmap,true,bitmap);
   }
   Clipboard.SetDataObject(obj,true,5,60);pendingClipboard=GetClipboardSequenceNumber();
  }finally{if(bitmap!=null)bitmap.Dispose();if(png!=null)png.Dispose();}
 }
 void Pick(Face a){
  StopZoom();
  if(later.Enabled||sendingPaste||inDialog)return;
  PreviewTrace("收到选图点击，准备复制");
  try{
   string path=PathOf(a);if(!File.Exists(path))throw new Exception("原图缺失");
   CopyFace(a,path);
   recent.Remove(a.id);recent.Insert(0,a.id);if(recent.Count>100)recent.RemoveAt(100);
   bool request=paste.Checked&&target!=IntPtr.Zero;
   IntPtr front=GetForegroundWindow();
   bool switched=request&&SameWindow()&&ExpectedForeground(front);
   pasteRetryFocus=switched&&front!=target&&(GetForegroundWindow()!=front||!SetForegroundWindow(target));
   if(!keep.Checked)Hide();
   if(request){
    if(!switched||target==IntPtr.Zero||!SameWindow()){Detach("图片已复制，未能切回原窗口，请手动粘贴。");return;}
    pasteTicks=0;later.Start();
   }else if(keep.Checked){
    state.Text="已复制 "+a.name+"  ·  请按 Ctrl + V 粘贴，可继续选图。";
   }else{
    ReleaseTarget();Notify("已复制。请确认聊天对象后按 Ctrl + V。");
   }
  }catch(Exception ex){PreviewTrace("复制操作失败");state.Text="复制失败  "+ex.Message;}
 }
 static bool CheckPasteRules(){
  return TransferKind(0,"png",false)==1&&TransferKind(0,"png",true)==0&&TransferKind(0,"gif",false)==2
   &&AllowPaste(true,true,true,true,true,true)&&!AllowPaste(true,true,false,true,true,true)
   &&!AllowPaste(true,true,true,true,false,true);
 }
 static bool CheckHotkeyToggle(){
  return HotkeyClosesPanel(true,FormWindowState.Normal)
   &&HotkeyClosesPanel(true,FormWindowState.Maximized)
   &&!HotkeyClosesPanel(true,FormWindowState.Minimized)
   &&!HotkeyClosesPanel(false,FormWindowState.Normal)
   &&!HotkeyClosesPanel(false,FormWindowState.Maximized)
   &&!HotkeyClosesPanel(false,FormWindowState.Minimized);
 }
 static bool CheckPaging(){
  return ParsePage("115",114)==114&&ParsePage("116",114)==-1&&ParsePage("0",114)==-1&&
   Steps(60,60)==120&&Steps(-90,-30)==-120&&Steps(-75,30)==30&&
   BoundedPage(0,-1,2)==0&&BoundedPage(1,1,2)==2&&BoundedPage(2,1,2)==2&&BoundedPage(1,-1,2)==0;
 }
 static bool CheckGrid(){
  return GridColumns(604)==6&&GridRows(604,577)==4&&GridColumns(360)==3&&GridRows(360,432)==2
   &&GridColumns(988)==10&&GridRows(988,761)==6&&PageForAnchor(276,277,60)==4&&PageForAnchor(42,0,24)==0;
 }
 static string RunPreviewSelfTest(){
  if(!CheckPreviewPrefs()||!CheckPasteRules()||!CheckHotkeyToggle())throw new Exception("悬停预览偏好、粘贴条件或快捷键切换自检未通过。");
  string result=null;
  using(Form owner=new Form{Text="Qstamp · 预览窗口自检",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(320,110)})
  using(ZoomWindow popup=new ZoomWindow())
  using(Bitmap image=new Bitmap(64,64)){
   using(Graphics g=Graphics.FromImage(image)){g.Clear(Color.FromArgb(225,239,255));g.FillEllipse(Brushes.SteelBlue,12,12,40,40);}
   owner.Controls.Add(new Label{Text="正在验证窗口句柄、缩略图命中与焦点，请勿切换窗口。",AutoSize=true,Left=12,Top=12});
   var testGrid=new Panel{Bounds=new Rectangle(12,42,296,58)};
   var testTile=new Tile{Bounds=new Rectangle(8,3,70,50),Image=image};
   testGrid.Controls.Add(testTile);owner.Controls.Add(testGrid);
   owner.Shown+=delegate{owner.BeginInvoke(new Action(delegate{
    try{
     if(HitPreviewTile(testGrid,testTile.PointToScreen(new Point(12,12)))!=testTile
      ||HitPreviewTile(testGrid,testGrid.PointToScreen(new Point(180,15)))!=null)throw new Exception("缩略图命中检查失败。");
     IntPtr first=IntPtr.Zero;
     bool focusTest=GetForegroundWindow()==owner.Handle,focusStable=true;
     Rectangle work=Screen.FromControl(owner).WorkingArea;
     Rectangle pos=new Rectangle(Clamp(owner.Right+10,work.Left,work.Right-100),Clamp(owner.Top,work.Top,work.Bottom-100),100,100);
     for(int i=0;i<4;i++){
      popup.Present(owner,pos,image);Application.DoEvents();
      if(!popup.Visible)throw new Exception("放大窗口未正常显示。");
      if(i==0)first=popup.Handle;else if(first!=popup.Handle)throw new Exception("预览窗口句柄发生变化。");
      if(focusTest&&GetForegroundWindow()!=owner.Handle)focusStable=false;
      popup.Dismiss();Application.DoEvents();
      if(popup.Visible||!popup.IsHandleCreated||popup.Handle!=first)throw new Exception("窗口关闭或复用检查失败。");
      if(focusTest&&GetForegroundWindow()!=owner.Handle)focusStable=false;
     }
     if(!focusStable)throw new Exception("检测到焦点离开测试窗口。如未切换窗口，请反馈。");
     // Exercise the close/reopen state with a real owned preview on the demo window.
     popup.Present(owner,pos,image);Application.DoEvents();
     if(!popup.Visible||!HotkeyClosesPanel(owner.Visible,owner.WindowState))throw new Exception("预览显示时的快捷键关闭判断失败。");
     popup.Dismiss();owner.Hide();Application.DoEvents();
     if(owner.Visible||popup.Visible||HotkeyClosesPanel(owner.Visible,owner.WindowState))throw new Exception("预览及面板同时隐藏检查失败。");
     owner.Show();Application.DoEvents();
     if(!HotkeyClosesPanel(owner.Visible,owner.WindowState))throw new Exception("面板重新显示检查失败。");
     popup.Present(owner,pos,image);Application.DoEvents();
     if(!popup.Visible||popup.Handle!=first)throw new Exception("面板重新显示后的预览复用检查失败。");
     popup.Dismiss();
     result="悬停预览偏好迁移、缩略图命中、窗口显示/隐藏、关闭后重新显示及句柄复用自检通过。"+(focusTest?"预览过程中测试窗口保持前台。":"测试窗口启动时未在前台，焦点检查已跳过。")+"\r\n请另在聊天窗口实测全局快捷键与粘贴。";
    }catch(Exception ex){result="自检未通过："+ex.Message;}
    finally{testTile.Image=null;owner.Close();}
   }));};
   Application.Run(owner);
  }
  return result??"自检未完成。";
 }
 [STAThread] static void Main(string[] args){
  if(args.Length==1&&args[0]=="--preview-self-test"){
   try{SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);MessageBox.Show(RunPreviewSelfTest(),"Qstamp 3.1.3 · 预览自检");}
   catch(Exception ex){MessageBox.Show(ex.Message,"Qstamp 3.1.3 · 预览自检未通过");}
   return;
  }
  if(args.Length==1&&args[0]=="--sync-self-test"){
   try{MessageBox.Show(SyncSelfTest.Run(),"Qstamp 3.1.3 · 自检");}
   catch(Exception ex){MessageBox.Show(ex.ToString(),"Qstamp 3.1.3 · 自检未通过");}
   return;
  }
  if(!CheckPaging()||!CheckPasteRules()||!CheckGrid()||!CheckPreviewPrefs()||!CheckHotkeyToggle()){MessageBox.Show("面板自检失败。");return;}
  bool first;using(var mutex=new System.Threading.Mutex(true,@"Local\QstampPanel_v20",out first)){
   if(!first){MessageBox.Show("Qstamp 已在运行。请使用已设置的快捷键或双击托盘图标。");return;}
   try{SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new PanelApp());}
   catch(Exception ex){MessageBox.Show(ex.Message,"Qstamp");}
  }
 }
}

// Qstamp 3.1.3: deterministic three-way merge of local index, peer index, last shared baseline.

internal static class SyncMerge {
 internal sealed class Plan {
  public Lib Data;
  public readonly List<string> Conflicts=new List<string>();
 }
 static readonly StringComparer Ord=StringComparer.Ordinal;
 static bool Eq<T>(T a,T b){return EqualityComparer<T>.Default.Equals(a,b);}
 static T Value<T>(T a,T b,T old,bool known,Plan p,string label) {
  if(Eq(a,b))return a;
  if(known){if(Eq(a,old))return b;if(Eq(b,old))return a;}
  p.Conflicts.Add(label+"：保留发起端「"+a+"」，另一端「"+b+"」保存在同步备份中。");
  return a;
 }
 static string[] Tokens(string s){
  return (s??"").Split(new[]{' ','\t','\r','\n','　',',','，','、',';','；'},StringSplitOptions.RemoveEmptyEntries).Distinct(Ord).ToArray();
 }
 static string[] SetMerge(IEnumerable<string> a,IEnumerable<string> b,IEnumerable<string> old,bool known){
  var x=new HashSet<string>(a,Ord);var y=new HashSet<string>(b,Ord);var z=new HashSet<string>(old,Ord);
  return a.Concat(b).Distinct(Ord).Where(k=>!known || (z.Contains(k)?x.Contains(k)&&y.Contains(k):x.Contains(k)||y.Contains(k))).ToArray();
 }
 static string Tags(Face a,Face b,Face o){
  if(a.tags==b.tags)return a.tags;
  if(o!=null){if(a.tags==o.tags)return b.tags;if(b.tags==o.tags)return a.tags;}
  return String.Join(" ",SetMerge(Tokens(a.tags),Tokens(b.tags),Tokens(o==null?"":o.tags),o!=null));
 }
 static Face Copy(Face f){return new Face{id=f.id,ext=f.ext,name=f.name,tags=f.tags,groups=(string[])f.groups.Clone(),trash=f.trash,pin=f.pin,used=f.used,ExtensionData=f.ExtensionData};}
 static Category CopyGroup(Category g){return new Category{id=g.id,name=g.name,ExtensionData=g.ExtensionData};}
 static bool MetadataSame(Face a,Face b){
  return a!=null&&b!=null&&a.name==b.name&&a.tags==b.tags&&a.pin==b.pin&&a.ext==b.ext&&new HashSet<string>(a.groups,Ord).SetEquals(b.groups);
 }
 static bool SameForDelete(Face a,Face b){return MetadataSame(a,b)&&a.trash==b.trash;}
 // Group deletion can conflict with a new membership or rename on another computer.
 static bool MembershipChanged(Lib side,Lib old,string group){
  var a=new HashSet<string>(side.items.Where(f=>f.groups.Contains(group)).Select(f=>f.id),Ord);
  var b=new HashSet<string>(old.items.Where(f=>f.groups.Contains(group)).Select(f=>f.id),Ord);
  return a.Except(b).Any();
 }
 static List<string> Order(IEnumerable<string> a,IEnumerable<string> b,IEnumerable<string> old,bool known,Plan p,string label) {
  var x=a.ToList();var y=b.ToList();var z=old.ToList();
  if(known){
   var common=new HashSet<string>(x.Intersect(y).Intersect(z),Ord);
   var aa=x.Where(common.Contains).ToArray();var bb=y.Where(common.Contains).ToArray();var oo=z.Where(common.Contains).ToArray();
   if(aa.SequenceEqual(oo)&&!bb.SequenceEqual(oo))return y.Concat(x).Distinct(Ord).ToList();
   if(!aa.SequenceEqual(oo)&&!bb.SequenceEqual(oo)&&!aa.SequenceEqual(bb))p.Conflicts.Add(label+"顺序同时修改，保留发起端顺序。");
  }
  return x.Concat(y).Distinct(Ord).ToList();
 }
 internal static Plan Make(Lib a,Lib b,Lib baseline){
  bool known=baseline!=null;
  Lib o=baseline??new Lib{groups=new List<Category>(),items=new List<Face>()};
  var p=new Plan{Data=new Lib{version=1,rev="qstamp-sync-baseline-v1",groups=new List<Category>(),items=new List<Face>(),ExtensionData=a.ExtensionData}};
  var ag=a.groups.ToDictionary(g=>g.id);var bg=b.groups.ToDictionary(g=>g.id);var og=o.groups.ToDictionary(g=>g.id);
  var aliases=new Dictionary<string,string>(Ord);var byName=new Dictionary<string,string>(Ord);
  foreach(string id in Order(a.groups.Select(g=>g.id),b.groups.Select(g=>g.id),o.groups.Select(g=>g.id),known,p,"分组")){
   Category x,y,z,g;ag.TryGetValue(id,out x);bg.TryGetValue(id,out y);og.TryGetValue(id,out z);
   if(x==null||y==null){
    Category one=x??y;
    if(z!=null){
     if(one.name==z.name&&!MembershipChanged(x!=null?a:b,o,id))continue;
     p.Conflicts.Add("分组「"+one.name+"」一端删除、另一端修改或新增成员，保留分组。");
    }
    g=CopyGroup(one);
   }else{
    g=CopyGroup(x);g.name=Value(x.name,y.name,z==null?null:z.name,z!=null,p,"分组名称");
   }
   string canonical;
   if(byName.TryGetValue(g.name,out canonical)){
    aliases.Add(id,canonical);p.Conflicts.Add("同名分组「"+g.name+"」已合并。");
   }else{byName.Add(g.name,id);aliases.Add(id,id);p.Data.groups.Add(g);}
  }
  var ai=a.items.ToDictionary(f=>f.id);var bi=b.items.ToDictionary(f=>f.id);var oi=o.items.ToDictionary(f=>f.id);
  foreach(string id in Order(a.items.Select(f=>f.id),b.items.Select(f=>f.id),o.items.Select(f=>f.id),known,p,"表情")){
   Face x,y,z,f;ai.TryGetValue(id,out x);bi.TryGetValue(id,out y);oi.TryGetValue(id,out z);
   if(x==null||y==null){
    f=Copy(x??y);
    if(z!=null&&!f.trash){
     if(SameForDelete(f,z))f.trash=true;
     else p.Conflicts.Add("「"+f.name+"」一端移除索引、另一端修改，保留可用表情。");
    }
   }else{
    if(x.ext!=y.ext)throw new InvalidOperationException("同一图片哈希的扩展名不一致："+id);
    f=Copy(x);
    f.name=Value(x.name,y.name,z==null?null:z.name,z!=null,p,"表情名称 "+id.Substring(0,10));
    f.tags=Tags(x,y,z);
    f.groups=SetMerge(x.groups,y.groups,z==null?new string[0]:z.groups,z!=null);
    f.pin=z==null?x.pin||y.pin:Value(x.pin,y.pin,z.pin,true,p,"置顶 "+id.Substring(0,10));
    f.used=Math.Max(x.used,y.used);
    if(x.trash==y.trash)f.trash=x.trash;
    else if(z==null){
     f.trash=false;p.Conflicts.Add("「"+f.name+"」首次合并时回收站状态不同，保留可用表情。");
    }else{
     Face changed=x.trash!=z.trash?x:y,other=x.trash!=z.trash?y:x;
     if(changed.trash&&!MetadataSame(other,z)){
      f.trash=false;p.Conflicts.Add("「"+f.name+"」一端删除、另一端编辑，保留可用表情。");
     }else f.trash=changed.trash;
    }
   }
   f.groups=f.groups.Where(aliases.ContainsKey).Select(g=>aliases[g]).Distinct(Ord).ToArray();
   p.Data.items.Add(f);
  }
  return p;
 }
}

// Ephemeral pairing key, mutual challenge/response, authenticated encrypted records (encrypt then MAC).

internal static class LanTransport {
 internal const int Port=38762;
 internal static byte[] Bytes(string s){return Encoding.UTF8.GetBytes(s);}
 internal static byte[] RandomBytes(int n){byte[] a=new byte[n];using(var rng=new RNGCryptoServiceProvider())rng.GetBytes(a);return a;}
 internal static byte[] Hmac(byte[] key,params byte[][] chunks){
  using(var h=new HMACSHA256(key)){
   // TransformBlock with a real output buffer works on the Framework implementation.
   for(int i=0;i<chunks.Length;i++){
    byte[] part=chunks[i];
    if(i==chunks.Length-1)h.TransformFinalBlock(part,0,part.Length);
    else h.TransformBlock(part,0,part.Length,part,0);
   }
   return h.Hash;
  }
 }
 internal static bool Equal(byte[] a,byte[] b){
  if(a==null||b==null||a.Length!=b.Length)return false;
  int diff=0;for(int i=0;i<a.Length;i++)diff|=a[i]^b[i];return diff==0;
 }
 internal static byte[] ReadExact(Stream s,int n){
  byte[] b=new byte[n];int pos=0;
  while(pos<n){int k=s.Read(b,pos,n-pos);if(k==0)throw new EndOfStreamException("连接已中断。");pos+=k;}
  return b;
 }
 internal static void Write(Stream s,byte[] b){s.Write(b,0,b.Length);}
 internal static bool Private(IPAddress ip){
  if(ip==null||ip.AddressFamily!=AddressFamily.InterNetwork)return false;
  var b=ip.GetAddressBytes();
  return b[0]==10||b[0]==172&&b[1]>=16&&b[1]<=31||b[0]==192&&b[1]==168||b[0]==169&&b[1]==254;
 }
 internal static List<UnicastIPAddressInformation> Interfaces(){
  var result=new List<UnicastIPAddressInformation>();
  foreach(var a in NetworkInterface.GetAllNetworkInterfaces()){
   if(a.OperationalStatus!=OperationalStatus.Up||a.NetworkInterfaceType==NetworkInterfaceType.Loopback||a.NetworkInterfaceType==NetworkInterfaceType.Tunnel)continue;
   try{foreach(var u in a.GetIPProperties().UnicastAddresses)if(Private(u.Address)&&u.IPv4Mask!=null)result.Add(u);}catch(NetworkInformationException){}
  }
  return result;
 }
 internal static bool SameLan(IPAddress ip){
  if(!Private(ip))return false;
  var b=ip.GetAddressBytes();
  foreach(var u in Interfaces()){
   var x=u.Address.GetAddressBytes();var m=u.IPv4Mask.GetAddressBytes();
   if(m.All(k=>k==0))continue;
   bool same=true;for(int i=0;i<4;i++)if((x[i]&m[i])!=(b[i]&m[i]))same=false;
   if(same&&!u.Address.Equals(ip))return true;
  }
  return false;
 }
 internal static string Addresses(){return String.Join(" / ",Interfaces().Select(x=>x.Address.ToString()).Distinct());}
 static readonly byte[] Query=Bytes("QSTAMP 3 DISCOVER"),Answer=Bytes("QSTAMP 3 READY");
 internal static void ListenDiscovery(UdpClient udp,Func<bool> stopped){
  try{
   udp.Client.ReceiveTimeout=500;
   while(!stopped()){
    IPEndPoint from=new IPEndPoint(IPAddress.Any,0);
    try{var b=udp.Receive(ref from);if(Equal(b,Query)&&SameLan(from.Address))udp.Send(Answer,Answer.Length,from);}
    catch(SocketException ex){if(stopped()||ex.SocketErrorCode!=SocketError.TimedOut)return;}
   }
  }catch(ObjectDisposedException){}
 }
 internal static string[] Discover(){
  var result=new HashSet<string>();
  using(var udp=new UdpClient(0)){
   udp.EnableBroadcast=true;udp.Client.ReceiveTimeout=200;
   foreach(var u in Interfaces()){
    var b=u.Address.GetAddressBytes();var mask=u.IPv4Mask.GetAddressBytes();
    for(int i=0;i<4;i++)b[i]=(byte)(b[i]|~mask[i]);
    try{udp.Send(Query,Query.Length,new IPEndPoint(new IPAddress(b),Port));}catch(SocketException){}
   }
   var end=System.Diagnostics.Stopwatch.StartNew();
   while(end.ElapsedMilliseconds<1800){
    IPEndPoint from=new IPEndPoint(IPAddress.Any,0);
    try{byte[] b=udp.Receive(ref from);if(Equal(b,Answer)&&SameLan(from.Address))result.Add(from.Address.ToString());}catch(SocketException){}
   }
  }
  return result.OrderBy(s=>s).ToArray();
 }
 internal sealed class Channel : IDisposable {
  readonly TcpClient client;readonly NetworkStream stream;
  readonly byte[] outEnc,outMac,inEnc,inMac;
  long sent,received;
  static readonly byte[] Magic=Bytes("QSTAMP3\n");
  internal Channel(TcpClient c,byte[] key,bool host){
   client=c;client.NoDelay=true;client.ReceiveTimeout=10000;client.SendTimeout=10000;stream=c.GetStream();
   byte[] cn,sn;
   if(host){
    if(!Equal(ReadExact(stream,Magic.Length),Magic))throw new IOException("协议版本不同。");
    cn=ReadExact(stream,32);sn=RandomBytes(32);
    Write(stream,sn);Write(stream,Hmac(key,Bytes("server proof"),cn,sn));
    if(!Equal(ReadExact(stream,32),Hmac(key,Bytes("client proof"),cn,sn)))throw new IOException("配对码错误。");
   }else{
    cn=RandomBytes(32);Write(stream,Magic);Write(stream,cn);sn=ReadExact(stream,32);
    if(!Equal(ReadExact(stream,32),Hmac(key,Bytes("server proof"),cn,sn)))throw new IOException("配对码错误或对方身份校验失败。");
    Write(stream,Hmac(key,Bytes("client proof"),cn,sn));
   }
   outEnc=Hmac(key,Bytes(host?"host enc":"client enc"),cn,sn);
   outMac=Hmac(key,Bytes(host?"host mac":"client mac"),cn,sn);
   inEnc=Hmac(key,Bytes(host?"client enc":"host enc"),cn,sn);
   inMac=Hmac(key,Bytes(host?"client mac":"host mac"),cn,sn);
   client.ReceiveTimeout=900000;client.SendTimeout=900000;
  }
  static byte[] Crypt(byte[] b,byte[] key,byte[] iv,bool encrypt){
   using(Aes aes=Aes.Create()){
    aes.Key=key;aes.IV=iv;aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;
    using(ICryptoTransform t=encrypt?aes.CreateEncryptor():aes.CreateDecryptor())return t.TransformFinalBlock(b,0,b.Length);
   }
  }
  internal void Send(byte[] plain){
   byte[] iv=RandomBytes(16),cipher=Crypt(plain,outEnc,iv,true);
   byte[] len=BitConverter.GetBytes(cipher.Length),seq=BitConverter.GetBytes(sent++);
   byte[] mac=Hmac(outMac,seq,len,iv,cipher);
   Write(stream,len);Write(stream,iv);Write(stream,cipher);Write(stream,mac);
  }
  internal byte[] Receive(int max){
   byte[] len=ReadExact(stream,4);int n=BitConverter.ToInt32(len,0);
   if(n<16||n>max+16||n%16!=0)throw new IOException("网络数据长度异常。");
   byte[] iv=ReadExact(stream,16),cipher=ReadExact(stream,n),mac=ReadExact(stream,32);
   if(!Equal(mac,Hmac(inMac,BitConverter.GetBytes(received++),len,iv,cipher)))throw new IOException("网络数据完整性校验失败。");
   byte[] plain=Crypt(cipher,inEnc,iv,false);
   if(plain.Length>max)throw new IOException("网络数据超出上限。");return plain;
  }
  internal void SendText(string text){Send(Bytes(text));}
  internal string ReceiveText(int max){return new UTF8Encoding(false,true).GetString(Receive(max));}
  internal void Expect(string text){if(ReceiveText(128)!=text)throw new IOException("对方取消、未就绪或同步状态不一致。");}
  public void Dispose(){client.Close();Array.Clear(outEnc,0,outEnc.Length);Array.Clear(inEnc,0,inEnc.Length);Array.Clear(outMac,0,outMac.Length);Array.Clear(inMac,0,inMac.Length);}
 }
}


internal sealed class SyncEngine {
 const int IndexLimit=64*1024*1024,ImageLimit=128*1024*1024,Chunk=1024*1024;
 readonly string root,state,media;
 readonly Action<string,int,int> progress;
 readonly Func<string,bool> confirm;
 readonly Func<bool> cancelled;
 internal bool Committed{get;private set;}
 static readonly HashSet<string> Formats=new HashSet<string>{"png","jpg","gif","bmp","webp"};
 internal SyncEngine(string root,Action<string,int,int> progress,Func<string,bool> confirm,Func<bool> cancelled){
  this.root=root;this.progress=progress;this.confirm=confirm;this.cancelled=cancelled;
  state=Path.Combine(root,".qstamp-sync");media=Path.Combine(root,"media");
 }
 static DataContractJsonSerializer Codec(){return new DataContractJsonSerializer(typeof(Lib),new DataContractJsonSerializerSettings{MaxItemsInObjectGraph=4000000});}
 static bool Hex(string x){return x!=null&&Regex.IsMatch(x,@"\A[0-9a-f]{64}\z");}
 static bool GuidText(string x){Guid g;return x!=null&&x.Length==36&&Guid.TryParseExact(x,"D",out g)&&x==x.ToLowerInvariant();}
 static void Check(Lib d){
  if(d==null||d.version!=1||String.IsNullOrEmpty(d.rev)||d.rev.Length>128||d.groups==null||d.items==null||d.groups.Count>10000||d.items.Count>100000)throw new IOException("索引格式异常或超过试用版上限（10 万张 / 1 万组 / 64 MiB 索引）。");
  var groups=new HashSet<string>();
  foreach(var g in d.groups)if(g==null||!GuidText(g.id)||!groups.Add(g.id)||g.name==null||g.name.Length>4096)throw new IOException("分组索引异常。");
  var ids=new HashSet<string>();
  foreach(var f in d.items)if(f==null||!Hex(f.id)||!ids.Add(f.id)||!Formats.Contains(f.ext)||f.name==null||f.name.Length>16384||f.tags==null||f.tags.Length>65536||f.groups==null||f.groups.Length>10000||!f.groups.All(groups.Contains))throw new IOException("表情索引异常。");
 }
 static byte[] ReadBounded(string path,int limit){
  using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
   if(fs.Length>limit)throw new IOException("文件超过试用版大小限制："+Path.GetFileName(path));
   return LanTransport.ReadExact(fs,(int)fs.Length);
  }
 }
 static Lib Parse(byte[] raw){using(var s=new MemoryStream(raw,false)){var d=(Lib)Codec().ReadObject(s);Check(d);return d;}}
 static byte[] Serialize(Lib d){
  Check(d);using(var s=new MemoryStream()){
   Codec().WriteObject(s,d);if(s.Length>IndexLimit)throw new IOException("合并后的索引过大。");return s.ToArray();
  }
 }
 static string HexBytes(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
 static string Digest(byte[] data){using(var sha=SHA256.Create())return HexBytes(sha.ComputeHash(data));}
 static string HashFile(string path){
  using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
  using(var sha=SHA256.Create()){
   if(f.Length<12||f.Length>ImageLimit)throw new IOException("原图大小超限或无效："+Path.GetFileName(path));
   byte[] header=LanTransport.ReadExact(f,12);string ext=Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
   bool shape=ext=="png"&&header.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})
    ||ext=="jpg"&&header[0]==255&&header[1]==216&&header[2]==255
    ||ext=="gif"&&(Encoding.ASCII.GetString(header,0,6)=="GIF87a"||Encoding.ASCII.GetString(header,0,6)=="GIF89a")
    ||ext=="webp"&&Encoding.ASCII.GetString(header,0,4)=="RIFF"&&Encoding.ASCII.GetString(header,8,4)=="WEBP"
    ||ext=="bmp"&&header[0]==66&&header[1]==77&&f.Length>=26;
   if(!shape)throw new IOException("图片格式与索引不符："+Path.GetFileName(path));
   f.Position=0;return HexBytes(sha.ComputeHash(f));
  }
 }
 string Index{get{return Path.Combine(root,"library.json");}}
 string FileName(Face f){return f.id+"."+f.ext;}
 string ImagePath(Face f){return Path.Combine(media,FileName(f));}
 void CancelCheck(){if(cancelled())throw new OperationCanceledException("同步已取消。");}
 void Report(string s,int done=0,int total=0){CancelCheck();progress(s,done,total);}
 void VerifyMedia(Lib d){
  int i=0;
  foreach(Face f in d.items){
   if(i%20==0)Report("正在核对本地原图",i,d.items.Count);
   CancelCheck();
   if(!File.Exists(ImagePath(f))||HashFile(ImagePath(f))!=f.id)throw new IOException("缺少原图或内容校验失败：「"+f.name+"」。请从备份恢复，再同步。");
   i++;
  }
  Report("本地原图校验完成",i,i);
 }
 string DeviceId(){
  Directory.CreateDirectory(state);
  string seedPath=Path.Combine(state,"device.txt");
  if(!File.Exists(seedPath))File.WriteAllText(seedPath,Guid.NewGuid().ToString("N"));
  string seed=File.ReadAllText(seedPath).Trim();
  if(!Regex.IsMatch(seed,@"\A[0-9a-f]{32}\z"))throw new IOException("同步设备记录损坏。");
  // Salted local identifier. A copied portable directory on a different PC/path receives a different identity.
  return Digest(LanTransport.Bytes(seed+"|"+Environment.MachineName+"|"+Path.GetFullPath(root).ToUpperInvariant()));
 }
 static string SemanticHash(Lib d){
  string rev=d.rev;
  try{d.rev="qstamp-sync-baseline-v1";return Digest(Serialize(d));}
  finally{d.rev=rev;}
 }
 static void Atomic(string path,byte[] raw,string backup){
  string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{
   using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(raw,0,raw.Length);f.Flush(true);}
   if(File.Exists(path))File.Replace(temp,path,backup);else File.Move(temp,path);
  }finally{if(File.Exists(temp))File.Delete(temp);}
 }
 void CheckUnchanged(string stamp){
  CancelCheck();
  if(Digest(ReadBounded(Index,IndexLimit))!=stamp)throw new IOException("同步期间表情库被其他窗口修改。请关闭管理网页后重新开始。");
 }
 string Preview(Lib local,Lib peer,SyncMerge.Plan plan,bool shared,bool mismatch,bool host,string name){
  var l=local.items.ToDictionary(f=>f.id);var r=peer.items.ToDictionary(f=>f.id);var m=plan.Data.items;
  int common=l.Keys.Intersect(r.Keys).Count();
  int incoming=m.Count(f=>!l.ContainsKey(f.id)),outgoing=m.Count(f=>!r.ContainsKey(f.id));
  int toBin=m.Count(f=>f.trash&&l.ContainsKey(f.id)&&!l[f.id].trash);
  int restore=m.Count(f=>!f.trash&&l.ContainsKey(f.id)&&l[f.id].trash);
  int edited=m.Count(f=>l.ContainsKey(f.id)&&(f.name!=l[f.id].name||f.tags!=l[f.id].tags||f.pin!=l[f.id].pin||!f.groups.SequenceEqual(l[f.id].groups)));
  var s=new StringBuilder();
  s.AppendLine("已认证的连接设备："+name);
  s.AppendLine(shared?"依据上次双方一致的同步记录进行三方合并。":mismatch?"双方上次同步记录不一致，将按首次合并保护现有数据。":"首次合并：保留双方新增，合并标签与分组。");
  s.AppendLine();
  s.AppendLine("本机 "+l.Count+" 张，对方 "+r.Count+" 张，共有 "+common+" 张（包含回收站）");
  s.AppendLine("本机接收 "+incoming+" 张，向对方传送 "+outgoing+" 张。");
  s.AppendLine("合并后 "+m.Count+" 张，正常 "+m.Count(f=>!f.trash)+" 张，回收站 "+m.Count(f=>f.trash)+" 张，分组 "+plan.Data.groups.Count+" 个。");
  s.AppendLine("本机元数据变更 "+edited+" 张，进入回收站 "+toBin+" 张，恢复 "+restore+" 张。");
  s.AppendLine("冲突或同名合并 "+plan.Conflicts.Count+" 项。发起端为"+(host?"对方":"本机")+"。");
  s.AppendLine();
  foreach(string line in plan.Conflicts.Take(100))s.AppendLine(line);
  if(plan.Conflicts.Count>100)s.AppendLine("其余 "+(plan.Conflicts.Count-100)+" 项将记录在同步报告中。");
  s.AppendLine("两台电脑都确认后才传输图片和提交。同步不物理删除图片，修改前备份原索引。");
  return s.ToString();
 }
 static void SendFiles(LanTransport.Channel c,List<Face> list,string media,Action<string,int,int> report,Func<bool> cancelled){
  int i=0;
  foreach(Face f in list){
   if(cancelled())throw new OperationCanceledException();
   string path=Path.Combine(media,f.id+"."+f.ext);
   report("发送 "+(i+1)+" / "+list.Count+"： "+f.name,i,list.Count);
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
    long len=stream.Length;if(len<12||len>ImageLimit)throw new IOException("发送文件大小异常。");
    c.SendText(len.ToString(CultureInfo.InvariantCulture));
    long left=len;
    while(left>0){
     if(cancelled())throw new OperationCanceledException();
     byte[] bytes=LanTransport.ReadExact(stream,(int)Math.Min(Chunk,left));c.Send(bytes);left-=bytes.Length;
    }
   }
   i++;
  }
  report("发送完成",i,i);
 }
 static void ReceiveFiles(LanTransport.Channel c,List<Face> list,string stage,Action<string,int,int> report,Func<bool> cancelled){
  int i=0;
  foreach(Face f in list){
   if(cancelled())throw new OperationCanceledException();
   report("接收 "+(i+1)+" / "+list.Count+"： "+f.name,i,list.Count);
   int len;
   if(!Int32.TryParse(c.ReceiveText(16),NumberStyles.None,CultureInfo.InvariantCulture,out len)||len<12||len>ImageLimit)throw new IOException("接收文件大小异常。");
   string path=Path.Combine(stage,f.id+"."+f.ext);
   using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
    int left=len;
    while(left>0){
     if(cancelled())throw new OperationCanceledException();
     byte[] b=c.Receive(Math.Min(Chunk,left));
     if(b.Length!=Math.Min(Chunk,left))throw new IOException("图片传输分块异常。");
     output.Write(b,0,b.Length);left-=b.Length;
    }
    output.Flush(true);
   }
   if(HashFile(path)!=f.id)throw new IOException("收到的图片哈希不一致：「"+f.name+"」。未提交。");
   i++;
  }
  report("接收完成",i,i);
 }
 void Install(Lib local,Lib merged,string beforeHash,List<Face> incoming,string stage,string backupStem,byte[] baseline,SyncMerge.Plan plan){
  CheckUnchanged(beforeHash);
  string backupDir=Path.Combine(root,"SyncBackups");
  Directory.CreateDirectory(backupDir);
  string backup=Path.Combine(backupDir,backupStem+".json");
  string report=Path.Combine(backupDir,backupStem+".txt");
  byte[] original=ReadBounded(Index,IndexLimit);
  if(Digest(original)!=beforeHash)throw new IOException("表情库在提交前发生变化。");
  Atomic(backup,original,null);
  File.WriteAllText(report,"同步时间 "+DateTime.Now.ToString("s")+"\r\n"+String.Join("\r\n",plan.Conflicts),new UTF8Encoding(true));
  Directory.CreateDirectory(media);
  foreach(Face f in incoming){
   CancelCheck();string src=Path.Combine(stage,FileName(f)),dest=ImagePath(f);
   if(File.Exists(dest)){
    if(HashFile(dest)!=f.id)throw new IOException("目标已有不同内容的文件，未覆盖："+f.name);
   }else File.Move(src,dest);
  }
  // Original media are never removed; pre-sync index can always be restored unless externally purged.
  if(SemanticHash(local)!=Digest(baseline)){
   CheckUnchanged(beforeHash);
   string savedRev=merged.rev;byte[] raw;
   try{merged.rev=Guid.NewGuid().ToString();raw=Serialize(merged);}
   finally{merged.rev=savedRev;}
   string replaced=Path.Combine(backupDir,backupStem+"-replaced.json");
   Atomic(Index,raw,replaced);
   Committed=true;
   if(Digest(ReadBounded(replaced,IndexLimit))!=beforeHash)throw new IOException("发现并发写入，双方原索引均已备份。请先核对 SyncBackups。");
  }else{CheckUnchanged(beforeHash);Committed=true;}
 }
 internal string Run(LanTransport.Channel c,bool host){
  Report("已配对，正在准备表情库");
  string id=DeviceId();
  string myName=Environment.MachineName;
  string peerId,peerName;
  if(host){c.SendText(id);c.SendText(myName);peerId=c.ReceiveText(80);peerName=c.ReceiveText(256);}
  else{peerId=c.ReceiveText(80);peerName=c.ReceiveText(256);c.SendText(id);c.SendText(myName);}
  if(!Hex(peerId)||peerId==id)throw new IOException("设备身份重复或异常，请确认两台设备使用各自独立的库。");
  string basePath=Path.Combine(state,"peer-"+peerId+".json");
  byte[] old=File.Exists(basePath)?ReadBounded(basePath,IndexLimit):null;
  if(old!=null)Parse(old);
  string oldHash=old==null?"none":Digest(old),remoteHash;
  if(host){c.SendText(oldHash);remoteHash=c.ReceiveText(80);}else{remoteHash=c.ReceiveText(80);c.SendText(oldHash);}
  if(remoteHash!="none"&&!Hex(remoteHash))throw new IOException("同步记录异常。");
  bool shared=old!=null&&oldHash==remoteHash,mismatch=oldHash!=remoteHash;
  // Both snapshots are taken before preview; no changes may be made until the session ends.
  byte[] raw=ReadBounded(Index,IndexLimit);string stamp=Digest(raw);
  Lib local=Parse(raw);byte[] remote;
  if(host){c.Send(raw);remote=c.Receive(IndexLimit);}else{remote=c.Receive(IndexLimit);c.Send(raw);}
  Lib peer=Parse(remote);
  if(local.items.Count+peer.items.Count>200000)throw new IOException("表情总量超过试用版限制。");
  SyncMerge.Plan plan=host?SyncMerge.Make(peer,local,shared?Parse(old):null):SyncMerge.Make(local,peer,shared?Parse(old):null);
  byte[] baseline=Serialize(plan.Data);
  string digest=Digest(baseline);
  if(host){c.SendText(digest);c.Expect(digest);}else{c.Expect(digest);c.SendText(digest);}
  VerifyMedia(local);
  var ids=new HashSet<string>(local.items.Select(f=>f.id));var remoteIds=new HashSet<string>(peer.items.Select(f=>f.id));
  var incoming=plan.Data.items.Where(f=>!ids.Contains(f.id)).ToList();
  var outgoing=plan.Data.items.Where(f=>!remoteIds.Contains(f.id)).ToList();
  CheckUnchanged(stamp);
  Report("等待双方确认同步预览");
  bool yes=confirm(Preview(local,peer,plan,shared,mismatch,host,peerName));CancelCheck();
  if(host){c.SendText(yes?"yes":"no");if(!yes)throw new OperationCanceledException();c.Expect("yes");}
  else{c.Expect("yes");c.SendText(yes?"yes":"no");if(!yes)throw new OperationCanceledException();}
  CheckUnchanged(stamp);
  string stage=Path.Combine(state,"stage-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(stage);
  try{
   if(host){SendFiles(c,outgoing,media,progress,cancelled);ReceiveFiles(c,incoming,stage,progress,cancelled);}
   else{ReceiveFiles(c,incoming,stage,progress,cancelled);SendFiles(c,outgoing,media,progress,cancelled);}
   CheckUnchanged(stamp);
   string backup=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8);
   Report("双方传输完成，准备提交");
   if(host){
    c.Expect("ready");c.SendText("ready");Install(local,plan.Data,stamp,incoming,stage,backup,baseline,plan);c.SendText("committed");
    c.Expect("committed");Atomic(basePath,baseline,null);c.SendText("complete");
   }else{
    c.SendText("ready");c.Expect("ready");c.Expect("committed");
    Install(local,plan.Data,stamp,incoming,stage,backup,baseline,plan);c.SendText("committed");
    c.Expect("complete");Atomic(basePath,baseline,null);
   }
   return "同步完成：收到 "+incoming.Count+" 张，发出 "+outgoing.Count+" 张；共 "+plan.Data.items.Count+" 张，冲突或合并 "+plan.Conflicts.Count+" 项。\r\n备份与冲突记录：Library 下的 SyncBackups。";
  }finally{try{Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}}
 }
}


internal sealed class SyncForm : Form {
 readonly string root;
 readonly TextBox address=new TextBox(),code=new TextBox(),log=new TextBox();
 readonly ComboBox discovered=new ComboBox();
 readonly Label status=new Label();
 readonly ProgressBar bar=new ProgressBar();
 readonly Button hostButton,joinButton,scanButton,copyButton,stopButton,closeButton;
 readonly object networkGate=new object();
 volatile bool stopped;
 bool busy,hosting;
 TcpListener listener;
 TcpClient socket;
 UdpClient udp;
 SyncEngine engine;
 internal SyncForm(string folder){
  root=folder;
  string marker=Path.Combine(root,".qstamp-sync-active");
  if(File.Exists(marker)){
   try{using(var stale=new FileStream(marker,FileMode.Open,FileAccess.ReadWrite,FileShare.None)){}File.Delete(marker);}
   catch(IOException){throw new IOException("已有同步窗口使用此表情库。请先结束该同步。");}
  }
  Text="Qstamp 3.1.3  ·  局域网同步";AutoScaleMode=AutoScaleMode.Font;
  Font=new Font("Microsoft YaHei UI",10f);StartPosition=FormStartPosition.CenterScreen;
  ClientSize=new Size(690,522);MinimumSize=new Size(706,560);MaximizeBox=false;
  BackColor=Color.White;ForeColor=Color.FromArgb(25,44,64);ShowInTaskbar=true;
  LabelAt("当前表情库",16,12,110,24);
  var path=new TextBox{ReadOnly=true,Text=root,BorderStyle=BorderStyle.None,BackColor=Color.White,Bounds=new Rectangle(120,15,548,23),Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right};Controls.Add(path);
  LabelAt("请在两台电脑开启此窗口，并关闭正在编辑表情库的管理网页。",16,43,655,25);
  LabelAt("本机 IPv4："+(String.IsNullOrEmpty(LanTransport.Addresses())?"未发现可用的局域网 IPv4":LanTransport.Addresses()),16,75,654,26);
  hostButton=ButtonAt("等待设备连接",16,113,155,Host);
  scanButton=ButtonAt("搜索等待中的设备",187,113,170,Scan);
  joinButton=ButtonAt("连接并预览",508,113,164,Join);
  LabelAt("对方 IP",16,160,82,28);
  address.Bounds=new Rectangle(105,157,205,30);Controls.Add(address);
  discovered.Bounds=new Rectangle(323,157,349,30);discovered.DropDownStyle=ComboBoxStyle.DropDownList;
  discovered.SelectedIndexChanged+=delegate{if(discovered.SelectedItem!=null)address.Text=discovered.SelectedItem.ToString();};
  Controls.Add(discovered);
  LabelAt("一次性配对码",16,204,122,28);
  code.Bounds=new Rectangle(141,201,391,30);code.Font=new Font("Consolas",11f);Controls.Add(code);
  copyButton=ButtonAt("复制配对码",544,199,128,CopyCode);copyButton.Enabled=false;
  LabelAt("等待端生成配对码，发起端粘贴。仅允许同局域网 IPv4，连接加密。",16,238,655,25);
  status.Bounds=new Rectangle(16,276,656,26);status.AutoEllipsis=true;status.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;Controls.Add(status);
  bar.Bounds=new Rectangle(16,307,656,14);bar.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;Controls.Add(bar);
  log.Bounds=new Rectangle(16,334,656,124);log.ReadOnly=true;log.Multiline=true;log.ScrollBars=ScrollBars.Vertical;
  log.Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right;Controls.Add(log);
  stopButton=ButtonAt("取消本次同步",16,474,146,CancelSession);stopButton.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;stopButton.Enabled=false;
  closeButton=ButtonAt("关闭",546,474,126,delegate{Close();});closeButton.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
  status.Text="请选择等待端或发起端。";
  log.Text="每次同步需重新配对并由双方确认。Windows 防火墙询问时，仅在可信的专用网络允许访问。\r\n不需要登录 QQ，也无需路由器端口映射。";
  FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy){e.Cancel=true;CancelSession();}};
 }
 void LabelAt(string text,int x,int y,int w,int h){Controls.Add(new Label{Text=text,Bounds=new Rectangle(x,y,w,h),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true});}
 Button ButtonAt(string text,int x,int y,int w,Action f){
  var b=new Button{Text=text,Bounds=new Rectangle(x,y,w,34),FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(234,240,253),ForeColor=Color.FromArgb(32,78,154)};
  b.FlatAppearance.BorderSize=0;b.Click+=delegate{f();};Controls.Add(b);return b;
 }
 void CopyCode(){try{if(code.TextLength>0){Clipboard.SetText(code.Text);status.Text="已复制一次性配对码，请发给另一台自己的设备。";}}catch(Exception e){MessageBox.Show(this,e.Message);}}
 void Busy(bool value){
  busy=value;hostButton.Enabled=scanButton.Enabled=joinButton.Enabled=!value;
  address.Enabled=discovered.Enabled=!value;code.ReadOnly=value;
  copyButton.Enabled=value&&hosting;stopButton.Enabled=value;closeButton.Enabled=!value;
  if(!value){bar.Style=ProgressBarStyle.Blocks;bar.Value=0;hosting=false;}
 }
 void UpdateProgress(string text,int n,int total){
  if(IsDisposed||stopped)return;
  // Synchronous dispatch bounds the number of pending UI updates even for many small images.
  Invoke(new Action(delegate{
   if(IsDisposed||stopped)return;
   status.Text=text;
   if(total>0){bar.Style=ProgressBarStyle.Blocks;bar.Maximum=Math.Max(1,total);bar.Value=Math.Max(0,Math.Min(n,bar.Maximum));}
   else bar.Style=ProgressBarStyle.Marquee;
  }));
 }
 bool ConfirmPlan(string text){
  if(stopped)return false;
  return (bool)Invoke(new Func<bool>(delegate{
   if(stopped||IsDisposed)return false;
   using(Form f=new Form()){
    f.Text="Qstamp · 同步差异预览";f.StartPosition=FormStartPosition.CenterParent;
    f.Size=new Size(704,585);f.MinimumSize=new Size(560,450);f.Font=Font;f.BackColor=Color.White;
    var info=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,Text=text,Bounds=new Rectangle(14,14,652,475),Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right};
    info.WordWrap=true;f.Controls.Add(info);
    var ok=new Button{Text="确认并同步",DialogResult=DialogResult.OK,Bounds=new Rectangle(362,498,146,35),Anchor=AnchorStyles.Bottom|AnchorStyles.Right};
    var cancel=new Button{Text="取消",DialogResult=DialogResult.Cancel,Bounds=new Rectangle(520,498,146,35),Anchor=AnchorStyles.Bottom|AnchorStyles.Right};
    f.Controls.Add(ok);f.Controls.Add(cancel);f.AcceptButton=ok;f.CancelButton=cancel;
    return f.ShowDialog(this)==DialogResult.OK;
   }
  }));
 }
 void CancelSession(){
  stopped=true;status.Text="正在停止连接或同步，请稍候…";
  lock(networkGate){
   if(socket!=null)try{socket.Close();}catch{}
   if(listener!=null)try{listener.Stop();}catch{}
   if(udp!=null)try{udp.Close();}catch{}
  }
 }
 async void Scan(){
  stopped=false;hosting=false;Busy(true);status.Text="正在搜索同一局域网内的等待端…";bar.Style=ProgressBarStyle.Marquee;
  try{
   string[] ips=await Task.Run(()=>LanTransport.Discover());
   discovered.Items.Clear();discovered.Items.AddRange(ips);
   if(ips.Length>0){discovered.SelectedIndex=0;status.Text="发现 "+ips.Length+" 个等待端，请核对 IP。";}
   else status.Text="未发现等待端。请先在对方开启等待，或手动输入对方 IP。";
  }catch(Exception e){status.Text=e.Message;}
  finally{Busy(false);}
 }
 async void Host(){
  if(String.IsNullOrEmpty(LanTransport.Addresses())){MessageBox.Show(this,"当前没有可用的专用局域网 IPv4 地址。");return;}
  byte[] key=LanTransport.RandomBytes(24);
  code.Text=Convert.ToBase64String(key);hosting=true;stopped=false;Busy(true);
  await Session(true,null,key);
 }
 async void Join(){
  IPAddress ip;byte[] key;
  if(!IPAddress.TryParse(address.Text.Trim(),out ip)||!LanTransport.SameLan(ip)){MessageBox.Show(this,"请输入同一专用局域网内另一台电脑的 IPv4 地址。");return;}
  try{key=Convert.FromBase64String(code.Text.Trim());if(key.Length!=24)throw new FormatException();}
  catch(FormatException){MessageBox.Show(this,"请完整粘贴等待端生成的 32 字符配对码。");return;}
  stopped=false;hosting=false;Busy(true);await Session(false,ip,key);
 }
 async Task Session(bool host,IPAddress ip,byte[] key){
  engine=null;
  try{
   log.Text="同步期间请勿修改任何一端的表情库。关闭连接可取消；若已经开始提交，会保留已经写入的一端及备份。";
   string result=await Task.Run(()=>RunNetwork(host,ip,key));
   status.Text="同步完成";log.Text=result;
  }catch(Exception ex){
   string extra=engine!=null&&engine.Committed?"\r\n本机已提交，请检查对方结果。": "\r\n本机未确认提交，请核对对方结果。";
   status.Text=stopped||ex is OperationCanceledException?"同步停止":"同步未完成";
   log.Text=(stopped?"已请求取消。":ex.Message)+extra+"\r\n如两端结果不一致，请再次同步；程序会重新预览。原图不会由同步物理删除。";
  }finally{
   Array.Clear(key,0,key.Length);Busy(false);code.Clear();
  }
 }
 string RunNetwork(bool host,IPAddress ip,byte[] key){
  string leasePath=Path.Combine(root,".qstamp-sync-active");
  FileStream lease=null;
  try{
   // Browser management page checks this marker before mutating data. The handle prevents a second session.
   lease=new FileStream(leasePath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.Read);
   lease.SetLength(0);byte[] now=LanTransport.Bytes(DateTime.Now.ToString("s"));lease.Write(now,0,now.Length);lease.Flush();
   LanTransport.Channel channel=null;
   if(host){
    lock(networkGate){
     if(stopped)throw new OperationCanceledException();
     listener=new TcpListener(IPAddress.Any,LanTransport.Port);listener.Start(4);
     try{udp=new UdpClient(LanTransport.Port);}catch(SocketException){udp=null;}
    }
    UdpClient discoverSocket=udp;
    if(discoverSocket!=null)Task.Run(()=>LanTransport.ListenDiscovery(discoverSocket,()=>stopped));
    UpdateProgress("等待设备连接 · 将配对码复制到另一台电脑",0,0);
    while(!stopped){
     TcpClient candidate=listener.AcceptTcpClient();
     if(!LanTransport.SameLan(((IPEndPoint)candidate.Client.RemoteEndPoint).Address)){candidate.Close();continue;}
     lock(networkGate){if(stopped){candidate.Close();throw new OperationCanceledException();}socket=candidate;}
     try{channel=new LanTransport.Channel(candidate,key,true);break;}
     catch(Exception){candidate.Close();if(stopped)throw new OperationCanceledException();UpdateProgress("配对未通过，仍在等待正确配对码",0,0);}
    }
    lock(networkGate){if(listener!=null)listener.Stop();if(udp!=null)udp.Close();}
   }else{
    lock(networkGate){if(stopped)throw new OperationCanceledException();socket=new TcpClient(AddressFamily.InterNetwork);}
    UpdateProgress("正在连接 "+ip,0,0);
    Task t=socket.ConnectAsync(ip,LanTransport.Port);
    if(!t.Wait(6000))throw new IOException("连接超时。请核对 IP、等待端状态与专用网络防火墙。");
    if(stopped)throw new OperationCanceledException();
    channel=new LanTransport.Channel(socket,key,false);
   }
   if(channel==null||stopped)throw new OperationCanceledException();
   using(channel){
    engine=new SyncEngine(root,UpdateProgress,ConfirmPlan,()=>stopped);
    return engine.Run(channel,host);
   }
  }finally{
   lock(networkGate){
    if(socket!=null)try{socket.Close();}catch{}
    if(listener!=null)try{listener.Stop();}catch{}
    if(udp!=null)try{udp.Close();}catch{}
    socket=null;listener=null;udp=null;
   }
   if(lease!=null){lease.Dispose();try{File.Delete(leasePath);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
 }
}

// Run on Windows via StartPanel-3.1.cmd --sync-self-test. Uses only temp folders and loopback.

internal static class SyncSelfTest {
 static void Assert(bool value,string message){if(!value)throw new Exception("自检失败："+message);}
 static DataContractJsonSerializer Codec(){return new DataContractJsonSerializer(typeof(Lib));}
 static readonly string G="27d5992a-43a3-4b15-93ae-348d615832a8";
 static Lib Empty(){return new Lib{version=1,rev=Guid.NewGuid().ToString(),groups=new List<Category>{new Category{id=G,name="测试分组"}},items=new List<Face>()};}
 static void Save(string dir,Lib d){
  d.rev=Guid.NewGuid().ToString();using(var f=File.Create(Path.Combine(dir,"library.json")))Codec().WriteObject(f,d);
 }
 static Lib Load(string dir){using(var f=File.OpenRead(Path.Combine(dir,"library.json")))return (Lib)Codec().ReadObject(f);}
 static Face Add(string dir,Lib d,int seed,string name){
  byte[] prefix=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a4SoAAAAASUVORK5CYII=");
  byte[] raw=prefix.Concat(BitConverter.GetBytes(seed)).ToArray();
  string id;using(var sha=SHA256.Create())id=BitConverter.ToString(sha.ComputeHash(raw)).Replace("-","").ToLowerInvariant();
  var f=new Face{id=id,ext="png",name=name,tags="",groups=new[]{G}};
  if(!d.items.Any(x=>x.id==id))d.items.Add(f);
  File.WriteAllBytes(Path.Combine(dir,"media",id+".png"),raw);return f;
 }
 static void Pair(string a,string b,bool approval=true,bool wrong=false){
  byte[] key=LanTransport.RandomBytes(24),other=wrong?LanTransport.RandomBytes(24):key;
  using(TcpClient client=new TcpClient(AddressFamily.InterNetwork)){
   TcpListener listen=new TcpListener(IPAddress.Loopback,0);listen.Start();
   try{
    int port=((IPEndPoint)listen.LocalEndpoint).Port;client.Connect(IPAddress.Loopback,port);
    using(TcpClient server=listen.AcceptTcpClient()){
     Task<string> h=Task.Run(()=>{
      using(var c=new LanTransport.Channel(server,key,true))
       return new SyncEngine(b,(s,n,t)=>{},s=>true,()=>false).Run(c,true);
     });
     Task<string> x=Task.Run(()=>{
      try{using(var c=new LanTransport.Channel(client,other,false))
       return new SyncEngine(a,(s,n,t)=>{},s=>approval,()=>false).Run(c,false);}
      finally{client.Close();}
     });
     try{
      if(!Task.WaitAll(new Task[]{h,x},30000)){client.Close();server.Close();throw new Exception("自检连接超时");}
      Assert(approval&&!wrong,"拒绝配对或取消必须中止");
     }catch(AggregateException){
      if(approval&&!wrong)throw;
      Assert(x.IsFaulted||h.IsFaulted,"未预期的同步状态");
     }
    }
   }finally{listen.Stop();}
  }
 }
 internal static string Run(){
  string tmp=Path.Combine(Path.GetTempPath(),"Qstamp-sync-test-"+Guid.NewGuid().ToString("N")),a=Path.Combine(tmp,"A"),b=Path.Combine(tmp,"B");
  Directory.CreateDirectory(Path.Combine(a,"media"));Directory.CreateDirectory(Path.Combine(b,"media"));
  try{
   Lib x=Empty(),y=Empty();
   var common=Add(a,x,1,"共同");Add(b,y,1,"共同");Add(a,x,2,"A新增");Add(b,y,3,"B新增");Save(a,x);Save(b,y);
   Pair(a,b);x=Load(a);y=Load(b);
   Assert(x.items.Count==3&&y.items.Count==3,"首次双向增量");
   Assert(x.items.Select(f=>f.id).SequenceEqual(y.items.Select(f=>f.id)),"同序收敛");
   Assert(Directory.GetFiles(Path.Combine(a,"media")).Length==3&&Directory.GetFiles(Path.Combine(b,"media")).Length==3,"图片查缺补漏");
   string rev=x.rev;Pair(b,a);Assert(Load(a).rev==rev,"交换发起端，无变化避免重写");
   x=Load(a);y=Load(b);
   x.items.Single(f=>f.id==common.id).tags="猫";y.items.Single(f=>f.id==common.id).tags="表情";
   x.items.Single(f=>f.name=="A新增").trash=true;y.items.Single(f=>f.name=="A新增").name="B编辑";
   x.items.Single(f=>f.name=="B新增").trash=true;
   Add(a,x,4,"新A");Add(b,y,5,"新B");Save(a,x);Save(b,y);
   Pair(a,b);x=Load(a);y=Load(b);
   Assert(x.items.Count==5&&y.items.Count==5,"再次双向查缺");
   Assert(x.items.Single(f=>f.id==common.id).tags=="猫 表情","同时新增标签");
   Assert(!y.items.Single(f=>f.name=="B编辑").trash,"删除与编辑冲突保留");
   Assert(y.items.Single(f=>f.name=="B新增").trash,"单边回收同步");
   string ga="fa000000-0000-4000-8000-000000000001",gb="fb000000-0000-4000-8000-000000000002";
   x.groups.Add(new Category{id=ga,name="共同新组"});y.groups.Add(new Category{id=gb,name="共同新组"});
   var xNew=x.items.Single(f=>f.name=="新A");var yNew=y.items.Single(f=>f.name=="新B");
   xNew.groups=new[]{G,ga};yNew.groups=new[]{G,gb};
   x.items.Single(f=>f.id==common.id).name="A命名";y.items.Single(f=>f.id==common.id).name="B命名";
   Save(a,x);Save(b,y);Pair(a,b);x=Load(a);y=Load(b);
   Assert(x.groups.Count==2&&y.groups.Count==2&&x.groups[1].id==ga,"同名分组合并");
   Assert(y.items.Single(f=>f.name=="新B").groups.Contains(ga),"重映射分组");
   Assert(y.items.Single(f=>f.id==common.id).name=="A命名","名称冲突保留发起端");
   // Delete a group on just one device when the other side has not added members.
   x.groups.RemoveAll(g=>g.id==ga);
   foreach(Face f in x.items)f.groups=f.groups.Where(g=>g!=ga).ToArray();
   Save(a,x);Pair(b,a);x=Load(a);y=Load(b);
   Assert(x.groups.Count==1&&y.groups.Count==1,"单边解散分组");
   string beforeA=x.rev,beforeB=y.rev;Pair(a,b,false);Assert(Load(a).rev==beforeA&&Load(b).rev==beforeB,"取消不提交");
   Pair(a,b,true,true);Assert(Load(a).rev==beforeA&&Load(b).rev==beforeB,"错误配对码不提交");
   Assert(Directory.GetFiles(Path.Combine(a,"SyncBackups"),"*.json").Length>=2,"自动索引备份");
   Assert(Directory.GetFiles(Path.Combine(b,"media")).Length==5,"回收站仍保留原图");
   return "自检通过：本机临时双库、双向新增、去重、重复同步、标签合并、回收站同步、删除/编辑冲突、取消、错误配对码和自动备份。";
  }finally{try{Directory.Delete(tmp,true);}catch{}}
 }
}
