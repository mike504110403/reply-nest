using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
class PickerTest{
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint id);
 [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr hwnd,System.Text.StringBuilder title,int count);
 static void Pause(int ms){var w=Stopwatch.StartNew();while(w.ElapsedMilliseconds<ms){Application.DoEvents();Thread.Sleep(1);}}
 static void Wait(Func<bool> ready,int limit=2000){var sw=Stopwatch.StartNew();while(!ready()&&sw.ElapsedMilliseconds<limit)Pause(10);if(!ready())throw new Exception("Expected focus or result missing");}
 static Process app;
 static bool Picker(){
  var h=GetForegroundWindow();uint id;GetWindowThreadProcessId(h,out id);
  var title=new System.Text.StringBuilder(120);GetWindowText(h,title,120);
  return id==app.Id&&title.ToString().Contains("搜尋話術");
 }
 static void Press(byte key){keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
 [STAThread]static void Main(){
  app=Process.GetProcessesByName("ReplyNest").Single();
  var lib=new Library(Library.Live);
  if(lib.Rows.Count<2||lib.Rows[1].Key!=":01"||lib.Rows[1].Body!="您好，很高興為您服務！"){Console.WriteLine("Missing demo at index 1");Environment.ExitCode=1;return;}
  using(var f=new Form{Text="ReplyNest  搜尋測速",TopMost=false}){
   var t=new TextBox{Dock=DockStyle.Fill,Multiline=true,ImeMode=ImeMode.Disable};f.Controls.Add(t);
   f.Show();f.Activate();t.Focus();Pause(300);
   try{
    Func<bool> active=()=>GetForegroundWindow()==f.Handle&&t.Focused;
    Wait(active,24000);
    for(int round=0;round<2;round++){
     if(!active())throw new Exception("Target lost focus");
     keybd_event(17,0,0,UIntPtr.Zero);keybd_event(18,0,0,UIntPtr.Zero);Press(32);
     keybd_event(18,0,2,UIntPtr.Zero);keybd_event(17,0,2,UIntPtr.Zero);
     Wait(Picker);Pause(250);
     if(!Picker())throw new Exception("Picker lost focus");
     if(round==0){Press(27);Wait(active);if(t.Text!="")throw new Exception();Console.WriteLine("PASS escape + restore");}
     else{
      Press(40);Pause(100);if(!Picker())throw new Exception("Picker lost focus");Press(13);
      Wait(()=>active()&&t.Text==lib.Rows[1].Body);
      Console.WriteLine("PASS down + enter + external punctuation");
     }
     Pause(150);
    }
   }catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}
  }
 }
}
