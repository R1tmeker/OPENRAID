using System;
using OpenRaid;
class FleaCheck {
 static void Main() {
  foreach(string mode in new[]{"regular","pve"}) {
   FleaPrices live=FleaPrices.Fetch(mode);
   FleaPrice entry;
   if(!live.Items.TryGetValue("5447a9cd4bdc2dbd208b4567",out entry) || entry.Last<=0 || entry.Average<=0 || string.IsNullOrEmpty(entry.Updated)) throw new Exception("Missing M4 market data: "+mode);
   if (entry.SlotEstimate) throw new Exception("Weapon should not have a simple slot estimate");
   FleaPrice hose;
   if (!live.Items.TryGetValue("59e35cbb86f7741778269d83", out hose) || !hose.SlotEstimate || hose.Width != 2 || hose.Height != 1) throw new Exception("Incorrect hose dimensions");
   var cached=FleaPrices.Load(mode); FleaPrice copy;
   if(cached==null || !cached.Items.TryGetValue("5447a9cd4bdc2dbd208b4567",out copy) || copy.Last!=entry.Last || copy.Average!=entry.Average) throw new Exception("Cache mismatch");
   FleaPrice cachedHose;
   if (!cached.HasSlotData || !cached.Items.TryGetValue("59e35cbb86f7741778269d83",out cachedHose) || !cachedHose.SlotEstimate) throw new Exception("Slot metadata lost from cache");
   Console.WriteLine("Hose: " + hose.Last + " / " + (hose.Width * hose.Height) + " = " + hose.Last/(hose.Width*hose.Height) + " per slot");
   Console.WriteLine(mode+": "+live.Items.Count+" items; M4 last="+entry.Last+", mean="+entry.Average+", updated="+entry.Updated);
  }
  try { FleaPrices.Parse("{\"data\":{\"items\":{}}}"); throw new Exception("Incomplete feed accepted"); } catch(System.IO.InvalidDataException) { }
  Console.WriteLine("Incomplete response rejected");
 }
}
