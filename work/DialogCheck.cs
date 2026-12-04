using System;
using System.Windows.Forms;
using OpenRaid;
class DialogCheck {
 [STAThread] static void Main() {
  Theme.Current=Theme.Get("olive");
  var timer=new Timer();timer.Interval=100;timer.Tick+=delegate { foreach(Form f in Application.OpenForms) if(f.Text=="Проверка") {timer.Stop();f.DialogResult=DialogResult.No;f.Close();break;} };timer.Start();
  var result=OpenRaid.MessageBox.Show("Текст проверки", "Проверка", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
  if(result!=DialogResult.No) throw new Exception("Incorrect dialog result");
  Console.WriteLine("Custom confirmation returns No correctly.");
 }
}
