using System.Collections.Generic; using FlashLAN; using Xunit;
public class CoreTests {
  [Theory] [InlineData("PILOT01", true)] [InlineData("A B", false)] [InlineData("TOOLONG12", false)] [InlineData("شهاب", false)]
  public void Callsign(string s, bool ok) => Assert.Equal(ok, Core.ValidCallsign(s));
  [Theory] [InlineData("my-laptop-x", "MYLAPTO")] [InlineData("جهاز", "PILOT01")]
  public void Default(string host, string call) => Assert.Equal(call, Core.DefaultCallsign(host));
  [Fact] public void Election() { Assert.Equal(1, Core.Elect("AA", new[] { "BB" }, new HashSet<int>())); Assert.Equal(2, Core.Elect("BB", new[] { "AA" }, new HashSet<int>())); Assert.Equal(2, Core.Elect("AA", new string[0], new HashSet<int> { 1 })); }
  [Fact] public void Magic() { Assert.True(Core.IsFgfs(new byte[] { 0x46, 0x47, 0x46, 0x53 })); Assert.False(Core.IsFgfs(new byte[] { 1, 2, 3, 4 })); }
  [Fact] public void States() { Assert.Equal(LinkState.Off, Core.Next(false, null, false, 0, true)); Assert.Equal(LinkState.Checking, Core.Next(true, null, false, 1, false)); Assert.Equal(LinkState.Router, Core.Next(true, "192.168.1.5", true, 1, false)); Assert.Equal(LinkState.Lan, Core.Next(true, "169.254.1.1", false, 13, false)); }
}
