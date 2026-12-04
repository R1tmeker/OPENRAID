param([string]$nav)
Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class Win {
  public delegate bool EnumProc(IntPtr h, IntPtr p);
  [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr h, EnumProc cb, IntPtr p);
  [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr wp, IntPtr lp);
  public static string Text(IntPtr h) { StringBuilder sb = new StringBuilder(512); GetWindowText(h, sb, 512); return sb.ToString(); }
}
"@
$p = Get-Process OpenRaid -ErrorAction Stop | Select-Object -First 1
$found = [IntPtr]::Zero
$cb = [Win+EnumProc]{
  param($h, $l)
  $t = [Win]::Text($h).Trim()
  $norm = ($t -replace '^[^\p{L}\p{N}]+', '').Trim()
  if ($norm -eq $nav -or $t -eq $nav) { $script:found = $h; return $false }
  return $true
}
[Win]::EnumChildWindows($p.MainWindowHandle, $cb, [IntPtr]::Zero) | Out-Null
if ($found -eq [IntPtr]::Zero) { Write-Host "NOT FOUND: $nav"; exit 1 }
[Win]::SendMessage($found, 0x00F5, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
Write-Host "clicked: $([Win]::Text($found))"
