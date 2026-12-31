using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Net; using System.Net.Sockets; using System.Threading; using System.Threading.Tasks;
namespace FlashLAN;
public sealed class Transfer : IDisposable {
  public static readonly string Inbox = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FlashLAN Received");
  readonly TcpListener listener; readonly Func<IPAddress, string, int, long, bool> ask; readonly Action<long, long, double> progress;
  bool receiving;
  public Transfer(string ip, Func<IPAddress, string, int, long, bool> ask, Action<long, long, double> progress) {
    this.ask = ask; this.progress = progress;
    listener = new TcpListener(IPAddress.Parse(ip), 47756); listener.Start(); _ = Loop();
  }
  async Task Loop() {
    while (true) try { _ = Receive(await listener.AcceptTcpClientAsync()); }
    catch (ObjectDisposedException) { return; } catch (SocketException) { return; } catch (InvalidOperationException) { return; }
  }
  // Called from the UI thread, so the prompt and progress stay on it.
  async Task Receive(TcpClient c) {
    string root = null;
    using (c) try {
      if (receiving) return; receiving = true;
      try {
        var s = c.GetStream(); var r = new BinaryReader(s);
        c.ReceiveTimeout = 30000;
        if (r.ReadString() != "FLT1") return;
        var name = r.ReadString(); int count = r.ReadInt32(); long total = r.ReadInt64(), done = 0;
        bool ok = count > 0 && total >= 0 && ask(((IPEndPoint)c.Client.RemoteEndPoint).Address, name, count, total);
        s.WriteByte(ok ? (byte)1 : (byte)0); if (!ok) return;
        root = Path.Combine(Inbox, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        var start = DateTime.UtcNow; var buf = new byte[1 << 17];
        for (int i = 0; i < count; i++) {
          var path = Path.GetFullPath(Path.Combine(root, r.ReadString())); long left = r.ReadInt64();
          if (!path.StartsWith(root + Path.DirectorySeparatorChar) || left < 0 || left > total - done) throw new IOException("Invalid transfer");
          Directory.CreateDirectory(Path.GetDirectoryName(path));
          using var f = new FileStream(path, FileMode.CreateNew);
          while (left > 0) {
            using var cts = new CancellationTokenSource(30000);
            int n = await s.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)), cts.Token);
            if (n == 0) throw new IOException("Connection lost");
            await f.WriteAsync(buf.AsMemory(0, n)); left -= n; done += n; progress(done, total, Speed(done, start));
          }
        }
        s.WriteByte(1);
      } finally { receiving = false; }
    } catch (Exception) {
      try { if (root != null && Directory.Exists(root)) Directory.Delete(root, true); } catch (IOException) { }
      progress(0, 1, 0);
    }
  }
  static double Speed(long done, DateTime start) => done / 1048576.0 / Math.Max(0.1, (DateTime.UtcNow - start).TotalSeconds);
  public static async Task Send(string ip, IEnumerable<string> paths, Action<long, long, double> progress) {
    var files = paths.SelectMany(p => Directory.Exists(p)
      ? Directory.EnumerateFiles(p, "*", SearchOption.AllDirectories).Select(f => (Full: f, Rel: Path.GetRelativePath(Path.GetDirectoryName(p) ?? p, f)))
      : new[] { (Full: p, Rel: Path.GetFileName(p)) }).ToList();
    if (files.Count == 0) return;
    long total = files.Sum(f => new FileInfo(f.Full).Length), done = 0;
    using var c = new TcpClient();
    using (var cts = new CancellationTokenSource(5000)) await c.ConnectAsync(ip, 47756, cts.Token);
    var s = c.GetStream(); var w = new BinaryWriter(s);
    w.Write("FLT1"); w.Write(Path.GetFileName(files[0].Rel)); w.Write(files.Count); w.Write(total);
    async Task Confirm(int ms) {
      var b = new byte[1]; using var cts = new CancellationTokenSource(ms);
      if (await s.ReadAsync(b, cts.Token) != 1 || b[0] != 1) throw new IOException("Rejected / تم الرفض");
    }
    await Confirm(120000);
    var start = DateTime.UtcNow; var buf = new byte[1 << 17];
    foreach (var (full, rel) in files) {
      using var f = File.OpenRead(full); long left = f.Length;
      w.Write(rel); w.Write(left);
      while (left > 0) {
        int n = await f.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)));
        if (n == 0) throw new IOException("File changed: " + rel);
        using var cts = new CancellationTokenSource(30000);
        await s.WriteAsync(buf.AsMemory(0, n), cts.Token); left -= n; done += n; progress(done, total, Speed(done, start));
      }
    }
    await Confirm(60000);
  }
  public void Dispose() => listener.Stop();
}
