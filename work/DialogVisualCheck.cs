using System;
using System.Drawing;
using System.Windows.Forms;
using OpenRaid;
class DialogVisualCheck {
 [STAThread] static void Main() {
  Theme.Current=Theme.Get("olive"); var timer=new Timer(); timer.Interval=150;
  timer.Tick+=delegate { foreach(Form f in Application.OpenForms) if(f.Text=="Проверка прогресса") {timer.Stop(); using(var bmp=new Bitmap(f.Width,f.Height)) {f.DrawToBitmap(bmp,new Rectangle(Point.Empty,f.Size));bmp.Save("work/dialog-preview.png");} f.DialogResult=DialogResult.No; f.Close(); break;} }; timer.Start();
  var result=OpenRaid.MessageBox.Show("Найдены изменения в прогрессе. Проверьте данные перед применением.\r\nСуществующие отметки сохранятся, пока вы не подтвердите изменения.","Проверка прогресса",MessageBoxButtons.YesNo,MessageBoxIcon.Warning);
  if(result!=DialogResult.No)throw new Exception("Unexpected result"); Console.WriteLine("Dialog rendered and cancellation preserved");
 }
}
