using System; using System.Collections.Generic; using System.ComponentModel; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Net.NetworkInformation; using System.Reflection; using System.Text.Json; using System.Threading.Tasks; using System.Windows; using System.Windows.Media; using System.Windows.Threading;
using WF = System.Windows.Forms;
namespace FlashLAN;
public partial class MainWindow : Window {
  static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlashLAN");
  static readonly string StateFile = Path.Combine(Dir, "state.json");
  readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
  readonly WF.NotifyIcon tray = new();
  Dictionary<string, string> t; bool ar = true, forced, busy, exiting; string modified; DateTime? plugged; Discovery disco; Relay relay;

  public MainWindow() {
    InitializeComponent();
    Directory.CreateDirectory(Dir);
    tray.Icon = new System.Drawing.Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"));
    tray.Visible = true; tray.DoubleClick += (_, _) => { Show(); WindowState = WindowState.Normal; Activate(); };
    StateChanged += (_, _) => { if (WindowState == WindowState.Minimized) Hide(); };
    FgPath.Text = FindFgfs(); Load();
    Loaded += async (_, _) => {
      try { if (File.Exists(StateFile)) { modified = JsonSerializer.Deserialize<string>(File.ReadAllText(StateFile)); await Revert(); } } catch (Exception e) { Error(e); }
      timer.Tick += async (_, _) => await Tick(); timer.Start();
    };
  }
  static string FindFgfs() {
    var root = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    return Directory.GetDirectories(root, "FlightGear*").Select(d => Path.Combine(d, "bin", "fgfs.exe")).LastOrDefault(File.Exists) ?? "";
  }
  void Load() {
    using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Strings.{(ar ? "ar" : "en")}.json");
    t = JsonSerializer.Deserialize<Dictionary<string, string>>(s);
    FlowDirection = ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    FontFamily = new FontFamily(new Uri("pack://application:,,,/"), ar ? "./Fonts/#Scheherazade New" : "./Fonts/#Exo 2");
    Title1.Text = t["app"]; Play.Content = t["play"]; Internet.Content = t["dhcp"]; Fg.Content = t["fg"];
    P2P.Content = t["p2p"]; Host.Content = t["host"]; Join.Content = t["join"]; HostIp.ToolTip = t["hostip"];
    Copy.Content = t["copy"]; Clean.Content = t["clean"];
    var menu = new WF.ContextMenuStrip();
    menu.Items.Add(t["open"], null, (_, _) => { Show(); WindowState = WindowState.Normal; });
    menu.Items.Add(t["play"], null, (_, _) => Play_Click(null, null));
    menu.Items.Add(t["dhcp"], null, (_, _) => Internet_Click(null, null));
    menu.Items.Add(t["fg"], null, (_, _) => Fg_Click(null, null));
    menu.Items.Add(t["exit"], null, (_, _) => { exiting = true; Close(); });
    tray.ContextMenuStrip = menu;
  }
  async Task Revert() {
    if (modified != null) await Net.Dhcp(modified);
    modified = null; File.Delete(StateFile);
  }
  void Stop() { disco?.Dispose(); disco = null; relay?.Dispose(); relay = null; }

  async Task Tick() {
    if (busy) return; busy = true;
    try {
      var n = Net.Ethernet(); bool up = n?.OperationalStatus == OperationalStatus.Up; var ip = up ? Net.Ip(n) : null;
      if (!up) { plugged = null; forced = false; Stop(); if (modified != null) await Revert(); }
      else plugged ??= DateTime.UtcNow;
      var state = Core.Next(up, ip, up && Net.Gateway(n), up ? (DateTime.UtcNow - plugged.Value).TotalSeconds : 0, forced || modified != null);
      if (ip != null && disco?.Ip != ip) { disco?.Dispose(); disco = null; disco = new Discovery(ip); }
      var mac = n?.GetPhysicalAddress().ToString(); var call = Core.ValidCallsign(Call.Text) ? Call.Text : "";
      disco?.Beacon(mac, call);
      // Direct LAN: listen for two beacon rounds, then take a free address.
      if (state == LinkState.Lan && modified == null && disco != null && (forced || ip.StartsWith("169.254."))) {
        await Task.Delay(2500); disco.Beacon(mac, call); await Task.Delay(1500);
        var taken = disco.Peers.Values.Where(p => p.Ip.StartsWith("192.168.50.")).Select(p => int.Parse(p.Ip.Split('.')[3])).ToHashSet();
        var waiting = disco.Peers.Values.Where(p => !p.Ip.StartsWith("192.168.50.")).Select(p => p.Mac);
        modified = n.Name; File.WriteAllText(StateFile, JsonSerializer.Serialize(modified));
        if (await Net.Static(n.Name, $"192.168.50.{Core.Elect(mac, waiting, taken)}") != 0) { await Revert(); forced = false; plugged = DateTime.MaxValue; throw new Exception(t["ipfail"]); }
        await Net.Firewall(File.Exists(FgPath.Text) ? FgPath.Text : null);
      }
      bool online = false;
      if (state == LinkState.Router) try { using var ping = new Ping(); online = (await ping.SendPingAsync("1.1.1.1", 800)).Status == IPStatus.Success; } catch (PingException) { }
      var peers = disco?.Peers.Values.OrderBy(p => p.Ip).ToList() ?? new();
      var rows = await Task.WhenAll(peers.Select(async p => {
        try { using var ping = new Ping(); var r = await ping.SendPingAsync(p.Ip, 500); return $"{(r.Status == IPStatus.Success ? "🟢" : "🔴")} {p.Host} {p.Call}  {p.Ip}  {r.RoundtripTime} ms"; }
        catch (PingException) { return $"🔴 {p.Host}  {p.Ip}"; }
      }));
      var selected = List.SelectedIndex; List.ItemsSource = rows; List.Tag = peers; List.SelectedIndex = selected;
      Status.Text = state switch { LinkState.Off => t["off"], LinkState.Checking => t["check"], LinkState.Router => online ? t["online"] : t["local"], _ => $"{t["lan"]} ({peers.Count})" };
      Info.Text = $"{n?.Name}  {ip}" + (relay != null ? $"  |  Relay: {relay.Pilots} ✈  {relay.Packets}" : "");
      var tip = $"FlashLAN {ip}"; tray.Text = tip;
    } catch (Exception e) { Error(e); } finally { busy = false; }
  }
  void Error(Exception e) { Info.Text = e.Message; tray.ShowBalloonTip(4000, "FlashLAN", e.Message, WF.ToolTipIcon.Error); }
  void Lang_Click(object s, RoutedEventArgs e) { ar = !ar; Load(); }
  void Play_Click(object s, RoutedEventArgs e) => forced = true;
  async void Internet_Click(object s, RoutedEventArgs e) {
    if (busy) { Info.Text = t["wait"]; return; } busy = true;
    try {
      var n = Net.Ethernet(); if (n == null) return;
      forced = false; plugged = DateTime.UtcNow; Stop(); modified = n.Name; await Revert();
      await Net.Run("ipconfig", $"/release \"{n.Name}\""); await Net.Run("ipconfig", $"/renew \"{n.Name}\"");
    } catch (Exception x) { Error(x); } finally { busy = false; }
  }
  void Fg_Click(object s, RoutedEventArgs e) {
    try {
      var ip = Net.Ip(Net.Ethernet());
      if (!Core.ValidCallsign(Call.Text) || !File.Exists(FgPath.Text) || ip == null) throw new Exception(t["fgcheck"]);
      string target; int port = 5000;
      if (Host.IsChecked == true) { relay ??= new Relay(); target = "127.0.0.1"; port = 5001; ip = ""; }
      else if (Join.IsChecked == true) target = IPAddress.TryParse(HostIp.Text, out var h) ? h.ToString() : throw new Exception(t["hostip"]);
      else target = (List.Tag as List<Peer>)?.ElementAtOrDefault(Math.Max(List.SelectedIndex, 0))?.Ip ?? throw new Exception(t["nopeer"]);
      Process.Start(new ProcessStartInfo(FgPath.Text, Core.FgArgs(Call.Text, target, port, ip)) { WorkingDirectory = Path.GetDirectoryName(FgPath.Text) });
    } catch (Exception x) { Error(x); MessageBox.Show(x.Message, "FlashLAN"); }
  }
  void Browse_Click(object s, RoutedEventArgs e) { var d = new Microsoft.Win32.OpenFileDialog { Filter = "fgfs.exe|fgfs.exe" }; if (d.ShowDialog() == true) FgPath.Text = d.FileName; }
  void Copy_Click(object s, RoutedEventArgs e) { if ((List.Tag as List<Peer>)?.ElementAtOrDefault(List.SelectedIndex) is { } p) Clipboard.SetText(p.Ip); }
  async void Clean_Click(object s, RoutedEventArgs e) { try { await Net.RemoveRules(); Internet_Click(s, e); } catch (Exception x) { Error(x); } }
  protected override void OnClosing(CancelEventArgs e) {
    if (!exiting && MessageBox.Show(t["confirm"], "FlashLAN", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { e.Cancel = true; return; }
    timer.Stop(); Stop();
    try { Revert().GetAwaiter().GetResult(); } catch (Exception x) { MessageBox.Show(x.Message); }
    tray.Dispose(); base.OnClosing(e);
  }
}
