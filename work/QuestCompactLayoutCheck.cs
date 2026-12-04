using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class QuestCompactLayoutCheck {
 [STAThread] static void Main() {
  Application.EnableVisualStyles();var host=new MainForm();host.Size=new Size(1080,700);host.Opacity=0;host.Show();host.ShowPage("quests");
  var pages=(Dictionary<string,PageBase>)typeof(MainForm).GetField("_pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(host);var page=(QuestsPage)pages["quests"];page.SelectQuest("5936d90786f7742b1420ba5b");Application.DoEvents();
  var root=(TableLayoutPanel)page.Controls[0];var filters=root.GetControlFromPosition(0,3);
  foreach(Control c in filters.Controls) if(c.Right>filters.ClientSize.Width || c.Bottom>filters.ClientSize.Height)throw new Exception("Filter clipped: "+c.Text);
  var done=(Button)typeof(QuestsPage).GetField("_btnDone",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(page);
  Control parent=done.Parent;while(parent!=null && (!(parent is Panel)||!((Panel)parent).AutoScroll))parent=parent.Parent;
  if(parent==null)throw new Exception("Missing details scroll");var scroll=(Panel)parent;scroll.ScrollControlIntoView(done);Application.DoEvents();
  Rectangle viewport=scroll.RectangleToScreen(scroll.ClientRectangle);Rectangle button=done.RectangleToScreen(done.ClientRectangle);
  if(!viewport.Contains(button))throw new Exception("Status button unreachable after scroll");
  foreach(Control action in done.Parent.Controls) if(action.Right > done.Parent.ClientSize.Width) throw new Exception("Status action clipped: " + action.Text);
  using(var bmp=new Bitmap(host.Width,host.Height)){host.DrawToBitmap(bmp,new Rectangle(Point.Empty,host.Size));bmp.Save("work/quests-compact-scrolled.png");}
  Console.WriteLine("Compact filters visible; status button reachable by scrolling: OK");host.Dispose();
 }
}
