using System;
using System.Drawing;
using System.Windows.Forms;

partial class Desk {
 Trigger trigger;
 void UpdatePrefix(){
  key.Left=11+TextRenderer.MeasureText(trigger.Prefix,Font,Size.Empty,TextFormatFlags.NoPrefix).Width;
  key.Width=key.Parent.Width-key.Left-10;
  key.Parent.Invalidate();
  hint.Text=current==null?"儲存後即可試打":"輸入 "+trigger.Display(current.Key)+" 測試展開";
 }
 void ApplyTrigger(Trigger next){
  next.Save(lib.TriggerPath);
  trigger=next;
  if(lib.IsLive)Notify(Reload);
  UpdatePrefix();
  Filter(current);
 }
 void ConfigureTrigger(){
  if(!Enabled)return;
  using(var f=new Form{Text="觸發符號",Font=Face(15),BackColor=Color.White,ForeColor=Ink,ClientSize=new Size(434,325),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
   Caption(f,"選擇或輸入觸發符號",22,17,386,18);
   var prefix=Put(f,new ComboBox{AccessibleName="觸發符號",Font=Face(18),DropDownStyle=ComboBoxStyle.DropDown,ImeMode=ImeMode.Disable},23,54,388,32,trigger.Prefix);
   prefix.Items.AddRange(new string[]{"++","+++",";;",";",":"});
   LabelAt(f,new Label(),"可輸入 1～3 個相同的半形符號，冒號限 1 個。",22,94,390,24,14,Muted);
   LabelAt(f,new Label(),"支援 "+Trigger.Symbols+"　（+ 可用數字鍵盤）",22,117,390,24,14,Muted);
   var legacy=Put(f,new CheckBox{Checked=trigger.Legacy},24,158,386,26,"同時支援舊版冒號（:）");
   var preview=LabelAt(f,new Label(),"",22,200,390,32,15,Accent,true);
   var cancel=Btn(f,"取消",206,260,94,Mist,Ink);
   var save=Btn(f,"儲存",312,260,99,Accent,Color.White);
   f.AcceptButton=save;f.CancelButton=cancel;cancel.DialogResult=DialogResult.Cancel;
   EventHandler refresh=delegate{
    string input=prefix.Text;
    legacy.Enabled=input!=":";
    save.Enabled=Trigger.Valid(input);
    preview.ForeColor=save.Enabled?Accent:Color.Firebrick;
    preview.Text=save.Enabled?"試打範例　"+input+"01"+(legacy.Enabled&&legacy.Checked?"　或　:01":""):"請輸入上方支援的符號。";
   };
   prefix.TextChanged+=refresh;legacy.CheckedChanged+=refresh;refresh(null,null);
   save.Click+=delegate{
    try{ApplyTrigger(new Trigger(prefix.Text,legacy.Checked));f.DialogResult=DialogResult.OK;}
    catch(Exception e){MessageBox.Show(f,e.Message,"無法儲存觸發符號");}
   };
   // Accessibility tools may update the native edit child without TextChanged.
   string observed=prefix.Text;
   EventHandler sync=delegate{
    if(!f.IsDisposed&&observed!=prefix.Text){observed=prefix.Text;refresh(null,null);}
   };
   Application.Idle+=sync;
   try{f.ShowDialog(this);}finally{Application.Idle-=sync;}
  }
 }
}
