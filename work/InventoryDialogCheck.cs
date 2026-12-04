using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class InventoryDialogCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles();Theme.Current=Theme.Get("olive");
  using(var dlg=new InventoryEditDialog("Ключ от комнаты 220 общежития", "pve", 3, 10, 7)) {
   dlg.Opacity=0;dlg.Show();Application.DoEvents();
   if(dlg.Quantity!=3 || dlg.Uses!=7 || dlg.CancelButton==null)throw new Exception("Initial values or cancellation");
   var step=(NumberStepper)typeof(InventoryEditDialog).GetField("_uses",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(dlg);
   step.Value=30;if(dlg.Uses!=10)throw new Exception("Maximum not enforced");
   using(var bmp=new Bitmap(dlg.Width,dlg.Height)){dlg.DrawToBitmap(bmp,new Rectangle(Point.Empty,dlg.Size));bmp.Save("work/inventory-dialog-preview.png");}
  }Console.WriteLine("Inventory values, bounds and dialog rendered: OK");
 }
}
