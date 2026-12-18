using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
partial class Desk {
 void ImportRows(){
  if(!LeaveEdit())return;
  using(var f=new Form{Text="批次新增與匯入",Font=Face(14),BackColor=Color.White,ForeColor=Ink,ClientSize=new Size(806,594),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
   Caption(f,"批次新增話術",22,19,350,20);
   LabelAt(f,new Label(),"貼上 Excel 三欄（快捷碼、話術名稱、回覆內容），或選擇 CSV、TSV、Espanso YAML。",22,58,762,24,14,Muted);
   var input=new TextBox{AcceptsTab=true,MaxLength=1000000,WordWrap=false};
   Input(f,input,22,93,762,142,"批次貼上",true);
   var mode=Put(f,new CheckBox{AutoSize=false},23,252,155,27,"Espanso YAML");
   var open=Btn(f,"選擇檔案",509,246,123,Tint,Accent);
   var preview=Btn(f,"預覽與檢查",644,246,140,Accent,Color.White);
   var grid=Put(f,new DataGridView{ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,RowHeadersVisible=false,BackgroundColor=Mist,BorderStyle=BorderStyle.None,GridColor=Line,SelectionMode=DataGridViewSelectionMode.FullRowSelect},22,302,762,207,"");
   foreach(var h in new[]{"快捷碼","名稱","內容","檢查結果"})grid.Columns.Add(h,h);
   grid.Columns[0].Width=95;grid.Columns[1].Width=137;grid.Columns[2].Width=268;grid.Columns[3].AutoSizeMode=DataGridViewAutoSizeColumnMode.Fill;
   foreach(DataGridViewColumn c in grid.Columns)c.SortMode=DataGridViewColumnSortMode.NotSortable;
   var info=LabelAt(f,new Label(),"預覽後只匯入通過的話術，不覆寫舊資料。",22,528,530,39,14,Muted);
   var save=Btn(f,"確認匯入",639,528,145,Accent,Color.White);
   save.Enabled=false;List<Phrase> batch=null;
   EventHandler reset=delegate{grid.Rows.Clear();batch=null;save.Enabled=false;info.Text="請按「預覽與檢查」。";};
   input.TextChanged+=reset;mode.CheckedChanged+=reset;
   open.Click+=delegate{
    using(var d=new OpenFileDialog{Filter="話術檔 |*.csv;*.tsv;*.yaml;*.yml"}){
     if(d.ShowDialog(f)!=DialogResult.OK)return;
     try{
      if(new FileInfo(d.FileName).Length>1000000)throw new Exception("請選擇 1 MB 以下檔案。");
      var data=File.ReadAllText(d.FileName,new UTF8Encoding(false,true));
      mode.Checked=Path.GetExtension(d.FileName).StartsWith(".y",StringComparison.OrdinalIgnoreCase);input.Text=data;
      preview.PerformClick();
     }catch(Exception e){reset(null,null);MessageBox.Show(e.Message,"無法開啟檔案");}
    }
   };
   preview.Click+=delegate{
    reset(null,null);
    try{
     var rows=Import.Parse(input.Text,mode.Checked,lib.Rows,trigger);
     foreach(var item in rows){
      var p=item.Row;int i=grid.Rows.Add(item.Error==null?trigger.Display(p.Key):p.Key,p.Title,p.Body,item.Error??"可匯入");
      if(item.Error!=null)grid.Rows[i].DefaultCellStyle.ForeColor=Color.Firebrick;
     }
     batch=rows.Where(x=>x.Error==null).Select(x=>x.Row).ToList();
     info.Text=String.Format("可新增 {0} 筆　跳過 {1} 筆　不覆寫現有話術",batch.Count,rows.Count-batch.Count);
     save.Enabled=batch.Count>0;
    }catch(Exception e){MessageBox.Show(e.Message,"格式錯誤");}
   };
   save.Click+=delegate{
    try{lib.AddMany(batch);}catch(Exception e){MessageBox.Show(e.Message,"未匯入");return;}
    search.Clear();Filter(batch[0]);ShowRow(batch[0]);status.Text="已匯入 "+batch.Count+" 筆";f.Close();
   };
   f.ShowDialog(this);
  }
 }
}
