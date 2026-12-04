using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using OpenRaid;
class ReviewWindowCheck {
 [STAThread] static void Main(){Application.EnableVisualStyles();Theme.Current=Theme.Get("olive");
  using(var form=new ReviewWindow("Проверка импорта профиля SPT",new Size(820,620),new Size(620,480))) {
   var list=new ReviewList();list.Dock=DockStyle.Fill;list.Add("Квест: Проба пера · не начат → активно",true);list.Add("[КОНФЛИКТ] Цель: Найти предмет · 1 → 2",false);
   Panel top=new Panel();top.Dock=DockStyle.Top;top.Height=100;Label info=new Label();info.Dock=DockStyle.Fill;info.ForeColor=Theme.Current.Muted;info.Text="Проверьте изменения. Конфликты не выбраны по умолчанию.";top.Controls.Add(info);
   Panel footer=new Panel();footer.Dock=DockStyle.Bottom;footer.Height=62;footer.BackColor=Theme.Current.Panel;
   form.Content.Controls.Add(top);form.Content.Controls.Add(footer);form.Content.Controls.Add(list);list.BringToFront();
   int events=0;list.CheckedCountChanged+=delegate{events++;};form.Opacity=0;form.Show();Application.DoEvents();
   Console.WriteLine("Content="+form.Content.ClientRectangle+" top="+top.Bounds+" list="+list.Bounds+" footer="+footer.Bounds);
   if (list.Bounds.IntersectsWith(footer.Bounds)) throw new Exception("Footer overlaps list");
   if(list.CheckedCount!=1)throw new Exception("Initial count");
   typeof(ReviewList).GetMethod("OnMouseDown",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(list,new object[]{new MouseEventArgs(MouseButtons.Left,1,25,70,0)});
   if(list.CheckedCount!=2||events!=1)throw new Exception("Count did not update");
   using(var bmp=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bmp,new Rectangle(Point.Empty,form.Size));bmp.Save("work/review-window-preview.png");}
   form.Size=new Size(620,480);Application.DoEvents();if(list.Width<=0||list.Height<=0)throw new Exception("Resize layout");
  }Console.WriteLine("Review window, selection count and resized layout: OK");
 }
}
