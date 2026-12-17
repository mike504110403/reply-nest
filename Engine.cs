using System;
using System.Drawing;
using System.Text;
using System.Windows.Automation;
using System.Windows.Automation.Text;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Only the current node of a configured shortcut is retained.
sealed class Expansion : IDisposable {
 class Node {
  internal Dictionary<char,Node> Children=new Dictionary<char,Node>();
  internal Phrase Match;
 }
 readonly Node root=new Node();
 Node node;
 readonly Control host;
 readonly Action<string> report;
 readonly Hook callback;
 IntPtr hook,window,field;
 int last;
 volatile int serial;

 public bool Running {get{return hook!=IntPtr.Zero;}}
 public Expansion(Control owner,Action<string> error){host=owner;report=error;callback=OnKey;}
 public void Load(List<Phrase> rows){
  Reset();root.Children.Clear();
  foreach(var row in rows){
   Node n=root;
   foreach(char c in row.Key){
    if(!n.Children.ContainsKey(c))n.Children[c]=new Node();
    n=n.Children[c];
   }
   n.Match=row;
  }
 }
 public void Start(){
  if(Running)return;
  hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
  if(!Running)throw new System.ComponentModel.Win32Exception();
 }
 public void Stop(){
  Reset();if(Running){UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
 }
 public void Dispose(){Stop();}
 void Reset(){node=null;serial++;}
 static bool Down(int vk){return GetAsyncKeyState(vk)<0;}
 static bool Chord(){return Down(17)||Down(18)||Down(91)||Down(92);}
 static IntPtr Field(){
  var g=new Gui{size=Marshal.SizeOf(typeof(Gui))};
  return GetGUIThreadInfo(0,ref g)?g.focus:IntPtr.Zero;
 }
 IntPtr OnKey(int code,IntPtr message,IntPtr data){
  if(code>=0&&(message.ToInt32()==256||message.ToInt32()==260)){
   try{Key(Marshal.ReadInt32(data));}catch{Reset();}
  }
  return CallNextHookEx(IntPtr.Zero,code,message,data);
 }
 void Key(int vk){
  if(vk==160||vk==161||vk==16)return;
  serial++;
  if(node==null&&vk!=186)return;
  if(Chord()){Reset();return;}
  bool shift=Down(16);
  if(shift&&vk==186){
   window=GetForegroundWindow();field=Field();
   uint pid;GetWindowThreadProcessId(window,out pid);
   if(field==IntPtr.Zero||pid==GetCurrentProcessId()){Reset();return;}
   node=root;last=Environment.TickCount;
  }
  if(node==null)return;
  if(unchecked((uint)(Environment.TickCount-last))>3500||field!=Field()||window!=GetForegroundWindow()||Down(1)){Reset();return;}
  last=Environment.TickCount;
  char c=vk==186&&shift?':':vk==189?(shift?'_':'-'):
   vk>=65&&vk<=90?(char)(vk+(shift^Control.IsKeyLocked(Keys.CapsLock)?0:32)):
   vk>=48&&vk<=57&&!shift?(char)vk:vk>=96&&vk<=105?(char)(vk-48):'\0';
  Node child;
  if(!node.Children.TryGetValue(c,out child)){Reset();return;}
  node=child;
  if(child.Match==null)return;
  node=null;int ticket=serial;var top=window;var target=field;var row=child.Match;
  host.BeginInvoke((Action)delegate{
   Verify(top,target,ticket,row);
  });
 }
 static bool Confirm(string key){
  try{
   var focus=AutomationElement.FocusedElement;
   object pattern;
   if(focus==null||focus.Current.IsPassword||!focus.Current.IsEnabled||!focus.Current.HasKeyboardFocus)return false;
   object value;
   bool writable=focus.TryGetCurrentPattern(ValuePattern.Pattern,out value);
   if(writable&&((ValuePattern)value).Current.IsReadOnly)return false;
   if(!focus.TryGetCurrentPattern(TextPattern.Pattern,out pattern))return writable&&key==null;
   var ranges=((TextPattern)pattern).GetSelection();
   if(ranges.Length!=1)return false;
   var range=ranges[0];
   object readOnly=range.GetAttributeValue(TextPattern.IsReadOnlyAttribute);
   if(readOnly is bool?(bool)readOnly:!writable)return false;
   if(key==null)return true;
   if(range.CompareEndpoints(TextPatternRangeEndpoint.Start,range,TextPatternRangeEndpoint.End)!=0)return false;
   if(range.MoveEndpointByUnit(TextPatternRangeEndpoint.Start,TextUnit.Character,-key.Length)!=-key.Length)return false;
   return String.Equals(range.GetText(key.Length),key,StringComparison.Ordinal);
  }catch(Exception){return false;}
 }
 void Verify(IntPtr top,IntPtr target,int ticket,Phrase row){
  if(!Running||ticket!=serial)return;
  System.Threading.ThreadPool.QueueUserWorkItem(delegate{
   var sw=Stopwatch.StartNew();
   while(Down(16)&&sw.ElapsedMilliseconds<650)System.Threading.Thread.Sleep(8);
   if(ticket!=serial||Chord()||Down(16)||Field()!=target||top!=GetForegroundWindow())return;
   if(StandardEdit(target)){
    int pos=BeforeCaret(target,row.Key);
    if(pos<0){System.Threading.Thread.Sleep(10);pos=BeforeCaret(target,row.Key);}
    if(pos>=0&&ticket==serial&&top==GetForegroundWindow()&&target==Field()&&!Chord()&&!Down(16)&&!Down(1)){
     if(BeforeCaret(target,row.Key)!=pos||ticket!=serial)return;
     if(Edit(target,0xb1,pos-row.Key.Length,(IntPtr)pos)==-1)return;
     if(ticket==serial&&target==Field()&&top==GetForegroundWindow()&&Selection(target,pos-row.Key.Length,pos))Insert(target,row.Body);
    }
    return;
   }
   bool ok=Confirm(row.Key);
   if(!ok&&ticket==serial){System.Threading.Thread.Sleep(22);ok=Confirm(row.Key);}
   if(!ok||sw.ElapsedMilliseconds>850)return;
   try{host.BeginInvoke((Action)delegate{
    if(Running&&ticket==serial&&!Down(1)&&!Down(16))Paste(top,target,row.Body,row.Key.Length);
   });}catch(InvalidOperationException){}
  });
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder text,int count);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SendMessageTimeout(IntPtr h,uint msg,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
 [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int Style(IntPtr h,int index);
 static bool StandardEdit(IntPtr h){
  var cls=new StringBuilder(128);GetClassName(h,cls,128);
  return cls.ToString().Equals("Edit",StringComparison.OrdinalIgnoreCase)||cls.ToString().StartsWith("WindowsForms10.EDIT.",StringComparison.OrdinalIgnoreCase);
 }
 static int Edit(IntPtr h,uint msg,int w,IntPtr l){
  IntPtr result;
  return SendMessageTimeout(h,msg,(IntPtr)w,l,2,90,out result)==IntPtr.Zero?-1:unchecked((int)result.ToInt64());
 }
 static bool Selection(IntPtr h,int start,int end){
  int sel=Edit(h,0xb0,0,IntPtr.Zero);
  return sel!=-1&&(sel&65535)==start&&((uint)sel>>16)==end;
 }
 static int BeforeCaret(IntPtr h,string key){
  if((Style(h,-16)&0x820)!=0||Edit(h,0xd2,0,IntPtr.Zero)!=0)return -1;
  int sel=Edit(h,0xb0,0,IntPtr.Zero);int end=sel&65535;
  if(sel==-1||(uint)sel>>16!=end||end<key.Length||end>16384)return -1;
  IntPtr buffer=Marshal.AllocHGlobal((end+1)*2);
  try{
   if(Edit(h,13,end+1,buffer)!=end)return -1;
   return String.Equals(Marshal.PtrToStringUni(IntPtr.Add(buffer,(end-key.Length)*2),key.Length),key,StringComparison.Ordinal)?end:-1;
  }finally{Marshal.FreeHGlobal(buffer);}
 }
 static void Insert(IntPtr h,string text){
  var ptr=Marshal.StringToHGlobalUni(text.Replace("\r\n","\n").Replace("\n","\r\n"));
  try{Edit(h,0xc2,1,ptr);}finally{Marshal.FreeHGlobal(ptr);}
 }
 public static IntPtr ActiveField(){return Field();}
 public static IntPtr ActiveWindow(){return GetForegroundWindow();}
 public void InsertChosen(IntPtr top,IntPtr target,string body){
  if(top!=GetForegroundWindow()||target!=Field()||target==IntPtr.Zero){report("焦點已改變，請重新選取輸入框");return;}
  if(StandardEdit(target)){
   if((Style(target,-16)&0x820)!=0||Edit(target,0xd2,0,IntPtr.Zero)!=0){report("無法在這個欄位插入");return;}
   Paste(top,target,body,0);return;
  }
  int ticket=serial;
  System.Threading.ThreadPool.QueueUserWorkItem(delegate{
   var timer=Stopwatch.StartNew();
   bool ok=Confirm(null);
   try{host.BeginInvoke((Action)delegate{
    if(!ok||ticket!=serial||timer.ElapsedMilliseconds>900||top!=GetForegroundWindow()||target!=Field()){
     report("無法確認可編輯欄位，請從選單搜尋後複製。");return;
    }
    Paste(top,target,body,0);
   });}catch(InvalidOperationException){}
  });
 }
 void Paste(IntPtr top,IntPtr target,string body,int erase){
  if(top!=GetForegroundWindow()||target!=Field()||target==IntPtr.Zero||Chord())return;
  try{
   if(erase==0&&StandardEdit(target)){
    if((Style(target,-16)&0x820)==0&&Edit(target,0xd2,0,IntPtr.Zero)==0)Insert(target,body);
    return;
   }
   var payload=new DataObject();payload.SetText(body.Replace("\r\n","\n").Replace("\n","\r\n"),TextDataFormat.UnicodeText);
   Clipboard.SetDataObject(payload,true,2,10);
   if(top!=GetForegroundWindow()||target!=Field()||Chord())return;
   var input=new List<Input>();
   for(int i=0;i<erase;i++){input.Add(Stroke(8,false));input.Add(Stroke(8,true));}
   input.Add(Stroke(17,false));input.Add(Stroke(86,false));input.Add(Stroke(86,true));input.Add(Stroke(17,true));
   if(SendInput((uint)input.Count,input.ToArray(),Marshal.SizeOf(typeof(Input)))!=input.Count)report("此視窗無法插入話術");
  }catch(Exception){report("無法貼上，請稍後再試");}
 }
 static Input Stroke(ushort key,bool up){return new Input{type=1,key=key,flags=up?2u:0u};}
 [StructLayout(LayoutKind.Explicit,Size=40)]struct Input{
  [FieldOffset(0)]public int type;[FieldOffset(8)]public ushort key;[FieldOffset(12)]public uint flags;
 }
 [StructLayout(LayoutKind.Sequential)]struct Gui{
  public int size,flags;public IntPtr active,focus,capture,menu,move,caret;public int left,top,right,bottom;
 }
 [DllImport("user32.dll")]static extern bool ClientToScreen(IntPtr hwnd,ref Point point);
 public static Point PickerAnchor(){
  var g=new Gui{size=Marshal.SizeOf(typeof(Gui))};
  if(GetGUIThreadInfo(0,ref g)&&g.caret!=IntPtr.Zero&&g.bottom>g.top){
   var point=new Point(g.left,g.top+(g.bottom-g.top)/2);
   if(ClientToScreen(g.caret,ref point)&&Screen.FromPoint(point).Bounds.Contains(point))return point;
  }
  return Cursor.Position;
 }
 delegate IntPtr Hook(int n,IntPtr w,IntPtr l);
 [DllImport("user32.dll",SetLastError=true)]static extern IntPtr SetWindowsHookEx(int id,Hook fn,IntPtr module,uint thread);
 [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr h);
 [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr h,int n,IntPtr w,IntPtr l);
 [DllImport("kernel32.dll")]static extern IntPtr GetModuleHandle(string name);
 [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(int id,ref Gui info);
 [DllImport("user32.dll")]static extern uint SendInput(uint count,Input[] data,int size);
}
