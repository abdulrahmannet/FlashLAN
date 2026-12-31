using System; using System.Collections.Generic; using System.Linq; using System.Text.RegularExpressions;
namespace FlashLAN;
public enum LinkState { Off, Checking, Router, Lan }
public static class Core {
  public static bool ValidCallsign(string s) => s != null && Regex.IsMatch(s, @"\A[A-Za-z0-9]{1,7}\z");
  public static LinkState Next(bool plugged, string ip, bool gateway, double seconds, bool forced, int timeout = 12) =>
    !plugged ? LinkState.Off : forced ? LinkState.Lan :
    ip != null && !ip.StartsWith("169.254.") && gateway ? LinkState.Router :
    seconds < timeout ? LinkState.Checking : LinkState.Lan;
  public static string DefaultCallsign(string host) {
    var s = Regex.Replace(host ?? "", "[^A-Za-z0-9]", "").ToUpperInvariant();
    return s.Length == 0 ? "PILOT01" : s[..Math.Min(7, s.Length)];
  }
  // Unassigned devices are ordered by MAC, and each takes its own free host number.
  public static int Elect(string myMac, IEnumerable<string> waiting, ISet<int> taken) {
    int rank = waiting.Append(myMac).Distinct().OrderBy(m => m, StringComparer.Ordinal).ToList().IndexOf(myMac);
    return Enumerable.Range(1, 254).Where(h => !taken.Contains(h)).ElementAt(rank);
  }
  public static bool IsFgfs(byte[] b) => b.Length is >= 4 and <= 1200 && b[0] == 0x46 && b[1] == 0x47 && b[2] == 0x46 && b[3] == 0x53;
  public static string FgArgs(string call, string outIp, int inPort, string myIp) =>
    $"--callsign={call} --multiplay=in,10,{myIp},{inPort} --multiplay=out,10,{outIp},5000 --disable-terrasync";
}
