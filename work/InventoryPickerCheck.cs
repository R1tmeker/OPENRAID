using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class InventoryPickerCheck {
 static T Field<T>(object target,string name){return (T)target.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(target);}
 [STAThread] static void Main(){
  Application.EnableVisualStyles();Theme.Current=Theme.Get("olive"); var data=DataStore.LoadFrom("data");
  using(var picker=new InventoryPickerDialog(data,"pve")){
   picker.Opacity=0;picker.Show();Application.DoEvents();var search=Field<TextBox>(picker,"_search");var select=Field<Button>(picker,"_select");var count=Field<Label>(picker,"_count");
   search.Text="гофрированный шланг";Application.DoEvents();
   if(picker.SelectedItemId!="59e35cbb86f7741778269d83" || !select.Enabled)throw new Exception("Search or selection failed");
   using(var bmp=new Bitmap(picker.Width,picker.Height)){picker.DrawToBitmap(bmp,new Rectangle(Point.Empty,picker.Size));bmp.Save("work/inventory-picker-preview.png");}
   search.Text="nothing_matches_8675309";Application.DoEvents();
   if(select.Enabled || picker.SelectedItemId!=null || !count.Text.Contains("0")) throw new Exception("Empty search handling");
  }Console.WriteLine("Search, selection, empty state and rendering: OK");
 }
}
