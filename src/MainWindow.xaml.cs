using System; using System.Collections.Generic; using System.ComponentModel; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Net.NetworkInformation; using System.Reflection; using System.Text.Json; using System.Threading.Tasks; using System.Windows; using System.Windows.Media; using System.Windows.Threading;
using WF = System.Windows.Forms;
namespace FlashLAN;
public record Row(string Title, string Detail, string Ip);
public partial class MainWindow : Window {
  Transfer transfer; bool dark, sending;
  [System.Runtime.InteropServices.DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
  void Theme() {
    var keys = new[] { "Bg", "Card", "Ink", "Line", "Accent", "OnAccent" };
    var c = dark ? new[] { "#20212B", "#292A36", "#F5EFE6", "#534145", "#FED7A5", "#20212B" }
                 : new[] { "#F6F1E9", "#FBF8F3", "#2D221B", "#D6C5AE", "#C9794A", "#2D221B" };
    for (int i = 0; i < keys.Length; i++) Application.Current.Resources[keys[i]] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c[i]));
    var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
    int mode = dark ? 1 : 0, caption = dark ? 0x2B2120 : 0xE9F1F6; // COLORREF is BGR
    DwmSetWindowAttribute(h, 20, ref mode, 4); DwmSetWindowAttribute(h, 35, ref caption, 4);
  }
  void Theme_Click(object s, RoutedEventArgs e) { dark = !dark; Theme(); }
  void Tray_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
  bool Ask(IPAddress from, string name, int count, long size) {
    var peer = disco?.Peers.Values.FirstOrDefault(p => p.Ip == from.ToString());
    if (peer == null) return false;
    Show(); WindowState = WindowState.Normal; Activate();
    return MessageBox.Show(this, $"{t["incoming"]}\n{peer.Host} ({from})\n{name} ({count})\n{size / 1048576.0:F1} MB", "FlashLAN", MessageBoxButton.YesNo) == MessageBoxResult.Yes;
  }
  void Progress(long done, long total, double speed) { Bar.Value = total > 0 ? (double)done / total : 1; Speed.Text = $"{speed:F1} MB/s"; }
  async Task SendFiles(string[] paths, string ip = null) {
    ip ??= (List.SelectedItem as Row)?.Ip ?? (List.Items.Count == 1 ? ((Row)List.Items[0]).Ip : null);
    if (ip == null) { Msg.Text = t["nopeer"]; return; }
    if (sending) { Msg.Text = t["wait"]; return; }
    sending = true;
    try { Msg.Text = t["sending"]; await Transfer.Send(ip, paths, Progress); Msg.Text = t["sent"]; }
    catch (Exception x) { Error(x); } finally { sending = false; }
  }
  void Pick(string ip) {
    var menu = new System.Windows.Controls.ContextMenu();
    var file = new System.Windows.Controls.MenuItem { Header = t["file"] };
    file.Click += async (_, _) => { var d = new Microsoft.Win32.OpenFileDialog { Multiselect = true }; if (d.ShowDialog() == true) await SendFiles(d.FileNames, ip); };
    var folder = new System.Windows.Controls.MenuItem { Header = t["folder"] };
    folder.Click += async (_, _) => { var d = new Microsoft.Win32.OpenFolderDialog(); if (d.ShowDialog() == true) await SendFiles(new[] { d.FolderName }, ip); };
    menu.Items.Add(file); menu.Items.Add(folder); menu.IsOpen = true;
  }
  void Send_Click(object s, RoutedEventArgs e) => Pick(null);
  void SendTo_Click(object s, RoutedEventArgs e) => Pick((string)((FrameworkElement)s).Tag);
  void CopyIp_Click(object s, RoutedEventArgs e) { var ip = (s as FrameworkElement)?.Tag as string; if (ip != null) Clipboard.SetText(ip); }
  void Drag_Over(object s, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; }
  async void Drop_Files(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] p) await SendFiles(p); }
  void Open_Click(object s, RoutedEventArgs e) { Directory.CreateDirectory(Transfer.Inbox); Process.Start("explorer.exe", $"\"{Transfer.Inbox}\""); }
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
    FgPath.Text = FindFgfs(); Call.Text = Core.DefaultCallsign(Environment.MachineName); SourceInitialized += (_, _) => Theme(); Theme(); Load();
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
    Tagline.Text = t["tagline"]; HomeTab.Header = t["home"]; ToolsTab.Header = t["tools"]; Send.Content = t["send"]; DropText.Text = t["drop"]; Open.Content = t["inbox"]; Play.Content = t["play"]; Internet.Content = t["dhcp"]; Fg.Content = t["fg"];
    P2P.Content = t["p2p"]; Host.Content = t["host"]; Join.Content = t["join"]; HostIp.ToolTip = t["hostip"];
    Clean.Content = t["clean"];
    var menu = new WF.ContextMenuStrip();
    menu.Items.Add(t["open"], null, (_, _) => { Show(); WindowState = WindowState.Normal; });
    menu.Items.Add(t["play"], null, (_, _) => Play_Click(null, null));
    menu.Items.Add(t["send"], null, (_, _) => { Show(); WindowState = WindowState.Normal; Pick(null); });
    menu.Items.Add(t["dhcp"], null, (_, _) => Internet_Click(null, null));
    menu.Items.Add(t["fg"], null, (_, _) => Fg_Click(null, null));
    menu.Items.Add(t["exit"], null, (_, _) => { exiting = true; Close(); });
    tray.ContextMenuStrip = menu;
  }
  async Task Revert() {
    if (modified != null) await Net.Dhcp(modified);
    modified = null; File.Delete(StateFile);
  }
  void Stop() { disco?.Dispose(); disco = null; transfer?.Dispose(); transfer = null; relay?.Dispose(); relay = null; }

  async Task Tick() {
    if (busy) return; busy = true;
    try {
      var n = Net.Ethernet(); bool up = n?.OperationalStatus == OperationalStatus.Up; var ip = up ? Net.Ip(n) : null;
      if (!up) { plugged = null; forced = false; Stop(); if (modified != null) await Revert(); }
      else plugged ??= DateTime.UtcNow;
      var state = Core.Next(up, ip, up && Net.Gateway(n), up ? (DateTime.UtcNow - plugged.Value).TotalSeconds : 0, forced || modified != null);
      if (ip != null && disco?.Ip != ip) { disco?.Dispose(); disco = null; disco = new Discovery(ip); transfer?.Dispose(); transfer = null; transfer = new Transfer(ip, Ask, Progress); await Net.Firewall(File.Exists(FgPath.Text) ? FgPath.Text : null); }
      var mac = n?.GetPhysicalAddress().ToString(); var call = Core.ValidCallsign(Call.Text) ? Call.Text : "";
      disco?.Beacon(mac, call);
      // Direct LAN: listen for two beacon rounds, then take a free address.
      if (state == LinkState.Lan && modified == null && disco != null && (forced || ip.StartsWith("169.254."))) {
        await Task.Delay(2500); disco.Beacon(mac, call); await Task.Delay(1500);
        var taken = disco.Peers.Values.Where(p => p.Ip.StartsWith("192.168.50.")).Select(p => int.Parse(p.Ip.Split('.')[3])).ToHashSet();
        var waiting = disco.Peers.Values.Where(p => !p.Ip.StartsWith("192.168.50.")).Select(p => p.Mac);
        modified = n.Name; File.WriteAllText(StateFile, JsonSerializer.Serialize(modified));
        if (await Net.Static(n.Name, $"192.168.50.{Core.Elect(mac, waiting, taken)}") != 0) { await Revert(); forced = false; plugged = DateTime.MaxValue; throw new Exception(t["ipfail"]); }
      }
      bool online = false;
      if (state == LinkState.Router) try { using var ping = new Ping(); online = (await ping.SendPingAsync("1.1.1.1", 800)).Status == IPStatus.Success; } catch (PingException) { }
      var peers = disco?.Peers.Values.OrderBy(p => p.Ip).ToList() ?? new();
      var rows = await Task.WhenAll(peers.Select(async p => {
        long ms = -1;
        try { using var ping = new Ping(); var r = await ping.SendPingAsync(p.Ip, 500); if (r.Status == IPStatus.Success) ms = r.RoundtripTime; }
        catch (PingException) { }
        return new Row($"{(ms < 0 ? "🔴" : "🟢")} {p.Host}", ms < 0 ? p.Ip : $"{p.Ip}  {ms} ms", p.Ip);
      }));
      var selected = (List.SelectedItem as Row)?.Ip; List.ItemsSource = rows; List.SelectedItem = rows.FirstOrDefault(r => r.Ip == selected);
      var key = state switch { LinkState.Off => "off", LinkState.Checking => "check", LinkState.Router => online ? "online" : "local", _ => "lan" };
      Status.Text = t[key] + (state == LinkState.Lan ? $" ({peers.Count})" : ""); Sub.Text = t.GetValueOrDefault(key + "Sub", "");
      Ip.Content = ip ?? "--"; Ip.Tag = ip;
      Adapter.Text = n == null ? "" : up ? $"{n.Description}  ·  {n.Speed / 1000000} Mbps" : n.Description;
      RelayInfo.Text = relay != null ? $"Relay: {relay.Pilots} ✈  {relay.Packets}" : "";
      var tip = $"FlashLAN {ip}"; tray.Text = tip;
    } catch (Exception e) { Error(e); } finally { busy = false; }
  }
  void Error(Exception e) { Msg.Text = e.Message; tray.ShowBalloonTip(4000, "FlashLAN", e.Message, WF.ToolTipIcon.Error); }
  void Lang_Click(object s, RoutedEventArgs e) { ar = !ar; Load(); }
  void Play_Click(object s, RoutedEventArgs e) {
    var n = Net.Ethernet();
    if (n?.OperationalStatus == OperationalStatus.Up && Net.Gateway(n) && MessageBox.Show(t["router"], "FlashLAN", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
    forced = true;
  }
  async void Internet_Click(object s, RoutedEventArgs e) {
    if (busy) { Msg.Text = t["wait"]; return; } busy = true;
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
      else target = (List.SelectedItem as Row ?? List.Items.Cast<Row>().FirstOrDefault())?.Ip ?? throw new Exception(t["nopeer"]);
      Process.Start(new ProcessStartInfo(FgPath.Text, Core.FgArgs(Call.Text, target, port, ip)) { WorkingDirectory = Path.GetDirectoryName(FgPath.Text) });
    } catch (Exception x) { Error(x); MessageBox.Show(x.Message, "FlashLAN"); }
  }
  void Browse_Click(object s, RoutedEventArgs e) { var d = new Microsoft.Win32.OpenFileDialog { Filter = "fgfs.exe|fgfs.exe" }; if (d.ShowDialog() == true) FgPath.Text = d.FileName; }
  async void Clean_Click(object s, RoutedEventArgs e) { try { await Net.RemoveRules(); Internet_Click(s, e); } catch (Exception x) { Error(x); } }
  protected override void OnClosing(CancelEventArgs e) {
    if (!exiting && MessageBox.Show(t["confirm"], "FlashLAN", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { e.Cancel = true; return; }
    timer.Stop(); Stop();
    try { Revert().GetAwaiter().GetResult(); } catch (Exception x) { MessageBox.Show(x.Message); }
    tray.Dispose(); base.OnClosing(e);
  }
}
