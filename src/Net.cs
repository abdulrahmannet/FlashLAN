using System; using System.Collections.Concurrent; using System.Diagnostics; using System.Linq; using System.Net; using System.Net.NetworkInformation; using System.Net.Sockets; using System.Text; using System.Threading.Tasks;
namespace FlashLAN;
public record Peer(string Mac, string Host, string Call, string Ip, DateTime Seen);
public static class Net {
  static readonly string[] Virtual = { "virtual", "vpn", "tap", "hyper-v", "vmware", "virtualbox", "bluetooth", "loopback", "wintun" };
  public static NetworkInterface Ethernet() => NetworkInterface.GetAllNetworkInterfaces()
    .Where(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && !Virtual.Any(v => n.Description.ToLower().Contains(v)))
    .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up).FirstOrDefault();
  public static string Ip(NetworkInterface n) => n?.GetIPProperties().UnicastAddresses
    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString();
  public static bool Gateway(NetworkInterface n) => n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0");
  public static async Task<int> Run(string exe, string args) {
    using var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false });
    await p.WaitForExitAsync().ConfigureAwait(false); return p.ExitCode;
  }
  public static Task<int> Static(string nic, string ip) => Run("netsh", $"interface ipv4 set address name=\"{nic}\" static {ip} 255.255.255.0");
  public static async Task Dhcp(string nic) {
    await Run("netsh", $"interface ipv4 set address name=\"{nic}\" source=dhcp").ConfigureAwait(false);
    await Run("netsh", $"interface ipv4 set dnsservers name=\"{nic}\" source=dhcp").ConfigureAwait(false);
  }
  public static async Task Firewall(string fgfs) {
    await RemoveRules();
    await Run("netsh", "advfirewall firewall add rule name=FlashLAN_UDP dir=in action=allow protocol=UDP localport=5000,5001,47755 profile=private,public remoteip=localsubnet");
    await Run("netsh", "advfirewall firewall add rule name=FlashLAN_TCP dir=in action=allow protocol=TCP localport=47756 profile=private,public remoteip=localsubnet");
    if (fgfs != null) await Run("netsh", $"advfirewall firewall add rule name=FlashLAN_FGFS dir=in action=allow program=\"{fgfs}\" profile=private,public remoteip=localsubnet");
  }
  public static async Task RemoveRules() {
    foreach (var r in new[] { "FlashLAN_UDP", "FlashLAN_TCP", "FlashLAN_FGFS" }) await Run("netsh", $"advfirewall firewall delete rule name={r}");
  }
}
public sealed class Discovery : IDisposable {
  readonly UdpClient udp; public readonly string Ip;
  public readonly ConcurrentDictionary<string, Peer> Peers = new();
  public Discovery(string ip) {
    Ip = ip; udp = new UdpClient(new IPEndPoint(IPAddress.Parse(ip), 47755)) { EnableBroadcast = true }; _ = Listen();
  }
  async Task Listen() {
    while (true) try {
      var f = Encoding.UTF8.GetString((await udp.ReceiveAsync()).Buffer).Split('|');
      if (f.Length == 5 && f[0] == "FL1" && IPAddress.TryParse(f[4], out _) && Peers.Count < 254) Peers[f[1]] = new(f[1], f[2], f[3], f[4], DateTime.UtcNow);
    } catch (ObjectDisposedException) { return; } catch (SocketException) { await Task.Delay(500); }
  }
  public void Beacon(string mac, string call) {
    var b = Encoding.UTF8.GetBytes($"FL1|{mac}|{Environment.MachineName}|{call}|{Ip}");
    try { udp.Send(b, b.Length, new IPEndPoint(IPAddress.Broadcast, 47755)); } catch (SocketException) { }
    foreach (var p in Peers.Values) if (p.Mac == mac || DateTime.UtcNow - p.Seen > TimeSpan.FromSeconds(10)) Peers.TryRemove(p.Mac, out _);
  }
  public void Dispose() => udp.Dispose();
}
public sealed class Relay : IDisposable {
  readonly UdpClient udp = new(5000); readonly ConcurrentDictionary<IPEndPoint, DateTime> pilots = new();
  public long Packets; public int Pilots => pilots.Count;
  public Relay() { _ = Loop(); }
  async Task Loop() {
    while (true) try {
      var r = await udp.ReceiveAsync();
      if (!Core.IsFgfs(r.Buffer)) continue;
      pilots[r.RemoteEndPoint] = DateTime.UtcNow; Packets++;
      foreach (var p in pilots) {
        if (DateTime.UtcNow - p.Value > TimeSpan.FromSeconds(15)) pilots.TryRemove(p.Key, out _);
        else if (!p.Key.Equals(r.RemoteEndPoint)) await udp.SendAsync(r.Buffer, r.Buffer.Length, p.Key);
      }
    } catch (ObjectDisposedException) { return; } catch (SocketException) { }
  }
  public void Dispose() => udp.Dispose();
}
