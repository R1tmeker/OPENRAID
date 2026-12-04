using System;
using System.Drawing;
using System.Windows.Forms;
using OpenRaid;
class FontCheck {
 [STAThread] static void Main() {
  var regular=UiFonts.Regular(10f);var bold=UiFonts.Bold(10f);var italic=UiFonts.Italic(10f);
  Console.WriteLine("Regular: "+regular.Name+" "+regular.Style+"; bold: "+bold.Name+" "+bold.Style+"; italic: "+italic.Name+" "+italic.Style);
  if(regular.Name.IndexOf("Inter",StringComparison.OrdinalIgnoreCase)<0 || bold.Name.IndexOf("Inter",StringComparison.OrdinalIgnoreCase)<0) throw new Exception("Inter did not load");
  using(var bitmap=new Bitmap(700,130))using(var g=Graphics.FromImage(bitmap)){
   g.Clear(Color.FromArgb(18,23,20));TextRenderer.DrawText(g,"Квесты · Маяк · Эпицентр · 3/5 · ₽",regular,new Rectangle(12,10,650,40),Color.White);
   TextRenderer.DrawText(g,"Сборы к рейду · Выполнено",bold,new Rectangle(12,58,650,40),Color.White);bitmap.Save("work/font-check.png");
  }Console.WriteLine("Inter text rendered via GDI");
 }
}
