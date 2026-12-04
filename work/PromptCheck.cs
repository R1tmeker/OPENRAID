using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class PromptCheck {
 [STAThread] static void Main(){
  Application.EnableVisualStyles();Theme.Current=Theme.Get("olive");
  using(var dlg=new TextPromptDialog("Максимальный бюджет на рейд","Введите лимит в рублях (0 — без ограничений):","250000")){
   dlg.Opacity=0;dlg.Show();Application.DoEvents();
   var input=(TextBox)typeof(TextPromptDialog).GetField("_input",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(dlg);
   if(dlg.Value!="250000" || dlg.CancelButton==null || dlg.AcceptButton==null)throw new Exception("Initial value or controls");
   input.Text="  120000  ";if(dlg.Value!="120000")throw new Exception("Input normalization");
   using(var bmp=new Bitmap(dlg.Width,dlg.Height)){dlg.DrawToBitmap(bmp,new Rectangle(Point.Empty,dlg.Size));bmp.Save("work/prompt-preview.png");}
  }Console.WriteLine("Prompt initial value, input and cancellation: OK");
 }
}
