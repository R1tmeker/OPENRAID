using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class PresetPopulatedCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles();var host=new MainForm();host.Opacity=0;host.Show();host.ShowPage("prep");
  var pages=(Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);var page=(RaidPrepPage)pages["prep"];
  host.Prep.CustomPresets["test_only"]=new CustomLoadoutPreset{Id="test_only",Name="Тестовая сборка"}; bool found=false;var timer=new Timer();timer.Interval=120;
  timer.Tick+=delegate {foreach(Form f in Application.OpenForms)if(f.Text=="Управление пресетами снаряжения") {timer.Stop();ListBox list=null;Button rename=null;
   foreach(Control c in f.Controls){if(c is ListBox)list=(ListBox)c;if(c is Button && c.Text=="Переименовать")rename=(Button)c;}
   if(list==null || list.Items.Count==0 || !list.Visible || rename==null || rename.Enabled)throw new Exception("Initial selection state");
   list.SelectedIndex=list.Items.Count-1;if(!rename.Enabled)throw new Exception("Action did not enable");found=true;f.DialogResult=DialogResult.Cancel;f.Close();break;}};
  timer.Start();typeof(RaidPrepPage).GetMethod("ManagePresets",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(page,null);
  if(!found || !host.Prep.CustomPresets.ContainsKey("test_only"))throw new Exception("Presets changed");Console.WriteLine("Populated list and selection controls: OK");host.Dispose();
 }
}
