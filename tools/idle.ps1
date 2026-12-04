# Prints seconds since the user's last keyboard/mouse input. Mouse-driving tests only run when the user is away.
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Idle {
  [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
  public static double Seconds() { var i = new LASTINPUTINFO { cbSize = 8 }; GetLastInputInfo(ref i); return (unchecked((uint)Environment.TickCount - i.dwTime)) / 1000.0; }
}
'@
[math]::Round([Idle]::Seconds(), 1)
