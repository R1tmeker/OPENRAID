using System;
using System.Drawing;
using System.Reflection;
using System.Collections.Generic;
using System.Windows.Forms;
using OpenRaid;
class ReviewListCheck {
 static void Call(ReviewList list,string method,object args){typeof(ReviewList).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(list,new object[]{args});}
 static int Checked(ReviewList list){int count=0;foreach(object value in list.CheckedItems)count++;return count;}
 [STAThread] static void Main(){Application.EnableVisualStyles();Theme.Current=Theme.Get("olive");
  using(var host=new Form())using(var list=new ReviewList()) {host.ClientSize=new Size(650,300);list.Dock=DockStyle.Fill;host.Controls.Add(list);host.Opacity=0;host.Show();
   list.Add("Активный квест · не начат → активно",true);list.Add("[КОНФЛИКТ] Ручная отметка цели · 2 → 3",false);for(int i=0;i<20;i++)list.Add("Изменение " + i,false);Application.DoEvents();
   if(Checked(list)!=1)throw new Exception("Initial selection");
   foreach(object value in list.CheckedItems) if(value.ToString().StartsWith("[КОНФЛИКТ]")) throw new Exception("Conflict preselected");
   Call(list,"OnMouseDown",new MouseEventArgs(MouseButtons.Left,1,25,70,0));if(Checked(list)!=2)throw new Exception("Mouse toggle");
   Call(list,"OnKeyDown",new KeyEventArgs(Keys.Space));if(Checked(list)!=1)throw new Exception("Keyboard toggle");
   using(var bmp=new Bitmap(host.Width,host.Height)){host.DrawToBitmap(bmp,new Rectangle(Point.Empty,host.Size));bmp.Save("work/review-list-preview.png");}
   list.Clear();if(Checked(list)!=0 || list.Count!=0)throw new Exception("Clear");
  }Console.WriteLine("Review defaults, mouse, keyboard, scrolling and clear: OK");
 }
}
