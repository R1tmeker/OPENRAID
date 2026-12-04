using System;
using System.Drawing;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class PresetDialogCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles();var host=new MainForm();host.Opacity=0;host.Show();host.ShowPage("prep");
  var pages=(Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);var page=(RaidPrepPage)pages["prep"];
  int before=host.Prep.CustomPresets.Count;bool found=false;var timer=new Timer();timer.Interval=120;
  timer.Tick+=delegate {foreach(Form f in Application.OpenForms)if(f.Text=="Управление пресетами снаряжения") {timer.Stop();found=true;using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(Point.Empty,f.Size));bmp.Save("work/presets-preview.png");}f.DialogResult=DialogResult.Cancel;f.Close();break;}};
  timer.Start();typeof(RaidPrepPage).GetMethod("ManagePresets",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(page,null);
  if(!found || host.Prep.CustomPresets.Count!=before)throw new Exception("Dialog did not render or cancellation changed presets");
  Console.WriteLine("Preset dialog rendered; closing did not change presets");host.Dispose();
 }
}
