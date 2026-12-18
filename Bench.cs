using System;
using System.Linq;
using System.Diagnostics;
using System.Windows.Forms;
using System.Runtime.InteropServices;
class Bench{
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
 [DllImport("user32.dll")]static extern uint MsgWaitForMultipleObjectsEx(uint count,IntPtr handles,uint ms,uint wake,uint flags);
 static void Pause(int ms){var w=Stopwatch.StartNew();while(w.ElapsedMilliseconds<ms){Application.DoEvents();MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,1,0x04ff,4);}}
 static void Press(byte key){keybd_event(key,0,0,UIntPtr.Zero);keybd_event(key,0,2,UIntPtr.Zero);}
 [STAThread]static void Main(){
  if(Environment.GetEnvironmentVariable("REPLYNEST_BENCH")!="1"){Console.WriteLine("Start Bench.exe with REPLYNEST_BENCH=1");Environment.ExitCode=1;return;}
  Environment.ExitCode=1;
  var row=new Library(Library.Live).Rows.FirstOrDefault(x=>x.Key==":01");
  if(row==null||row.Body!="您好，很高興為您服務！"||Process.GetProcessesByName("espansod").Length!=0){Console.WriteLine("Missing demo or another engine running");return;}
  var proc=Process.GetProcessesByName("ReplyNest").Single();
  var f=new Form{Text="ReplyNest  外部測速",TopMost=true};
  var t=new TextBox{Dock=DockStyle.Fill,Multiline=true,ImeMode=ImeMode.Disable};f.Controls.Add(t);
  var idle=proc.TotalProcessorTime;var clock=Stopwatch.StartNew();Pause(5000);
  proc.Refresh();Console.WriteLine("idle {0} ms in {1} ms private {2} ws {3} cores {4}",(proc.TotalProcessorTime-idle).TotalMilliseconds,clock.ElapsedMilliseconds,proc.PrivateMemorySize64,proc.WorkingSet64,Environment.ProcessorCount);
  f.Show();f.Activate();t.Focus();Pause(300);
  dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  shell.AppActivate(Process.GetCurrentProcess().Id);f.Activate();t.Focus();Pause(200);
  for(int tries=0;tries<220&&GetForegroundWindow()!=f.Handle;tries++){Pause(100);if(tries%15==0){f.Activate();t.Focus();}}
  Console.WriteLine("foreground {0} form {1} focused {2}",GetForegroundWindow(),f.Handle,t.Focused);
  string prefix=Environment.GetEnvironmentVariable("REPLYNEST_BENCH_PREFIX")??":";
  if(!new[]{":",";",";;","+","++","+++"}.Contains(prefix))throw new ArgumentException("Unknown test prefix");
  bool pad=prefix[0]=='+'&&Control.IsKeyLocked(Keys.NumLock);
  Console.WriteLine("prefix {0} numpad digits {1}",prefix,pad);
  var start=proc.TotalProcessorTime;clock.Restart();
  for(int i=0;i<30;i++){
   t.Clear();Pause(25);int gap=i<15?60:15;
   if(!t.Focused||GetForegroundWindow()!=f.Handle){Console.WriteLine("focus lost");return;}
   bool keypad=prefix[0]=='+'&&i%2==0;
   foreach(char c in prefix){
    if(!t.Focused||GetForegroundWindow()!=f.Handle)return;
    if(keypad)Press(107);
    else if(c==';')Press(186);
    else{keybd_event(16,42,0,UIntPtr.Zero);Press((byte)(c=='+'?187:186));keybd_event(16,42,2,UIntPtr.Zero);}
    Pause(gap);
   }
   if(!t.Focused||GetForegroundWindow()!=f.Handle||t.Text!=prefix){Console.WriteLine("prefix missed");return;}
   Press((byte)(keypad&&pad?96:48));Pause(gap);
   if(!t.Focused||GetForegroundWindow()!=f.Handle||t.Text!=prefix+"0"){Console.WriteLine("second key missed");return;}
   if(i==0 && Environment.GetEnvironmentVariable("REPLYNEST_IME_TEST")=="1"){
    keybd_event(17,29,0,UIntPtr.Zero);Press(16);keybd_event(17,29,2,UIntPtr.Zero);
    Pause(4000);
    if(!t.Focused||GetForegroundWindow()!=f.Handle||t.Text!=prefix+"0"){Console.WriteLine("switch changed target");return;}
    Console.WriteLine("resume after Ctrl+Shift and 4s pause");
   }
   var sw=Stopwatch.StartNew();Press((byte)(keypad&&pad?97:49));
   while(t.Text!=row.Body&&sw.ElapsedMilliseconds<900){Application.DoEvents();if(t.Text!=row.Body)MsgWaitForMultipleObjectsEx(0,IntPtr.Zero,10,0x04ff,4);}
   double elapsed=sw.Elapsed.TotalMilliseconds;Pause(20);
   if(t.Text!=row.Body){Console.WriteLine("miss length {0}",t.TextLength);return;}
   Console.WriteLine("{0} ok {1:F2}",i,elapsed);
  }
  Environment.ExitCode=0;
  proc.Refresh();Console.WriteLine("CPU {0} ms in {1}",(proc.TotalProcessorTime-start).TotalMilliseconds,clock.ElapsedMilliseconds);
 }
}
