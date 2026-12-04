using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class FleaUiCheck {
 static T Field<T>(object target,string name) { return (T)target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(target); }
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); var host=new MainForm();
  var pages=Field<Dictionary<string,PageBase>>(host,"_pages"); var page=(ItemsPage)pages["items"];
  page.SelectItem("5447a9cd4bdc2dbd208b4567");
  var info=Field<Label>(page,"_priceInfo"); var price=Field<Label>(page,"_price"); var mode=Field<ComboBox>(page,"_priceMode");
  if(!info.Text.Contains("PvP") || info.Text.Contains("недоступна")) throw new Exception("PvP display: "+info.Text);
  string pvp=price.Text; mode.SelectedIndex=1;
  if(!info.Text.Contains("PvE") || info.Text.Contains("недоступна")) throw new Exception("PvE display: "+info.Text);
  string pve=price.Text; mode.SelectedIndex=2;
  if(!info.Text.Contains("SPT")) throw new Exception("base label");
  Console.WriteLine("M4 PvP="+pvp+" PvE="+pve+" SPT="+price.Text);
  host.Dispose();
 }
}
