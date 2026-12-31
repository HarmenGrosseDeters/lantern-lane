using System.Net;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// The network link of the browser build. A page has no UDP, so every datagram goes through the PC's start program:
/// the page posts what it has to send and gets back what the other side sent. Plain HTTPS requests, because Safari
/// does not reliably accept a self-made certificate for web sockets.
/// </summary>
public sealed class WebLink : INetLink
{
    private const string Script = """
        window.svLink = window.svLink || {
          s: null, address: '',
          open(role) {
            const s = this.s = { out: [], in: [], id: Math.random().toString(36).slice(2) };
            const url = '/net?role=' + role + '&id=' + s.id;
            fetch('/address').then(r => r.text()).then(t => this.address = t).catch(() => {});
            (async () => {
              while (this.s === s) {
                try {
                  const got = await (await fetch(url, { method: 'POST', body: s.out.splice(0).join('\n') })).text();
                  if (got) s.in.push(...got.split('\n'));
                  if (s.in.length > 240) s.in.splice(0, s.in.length - 240);
                } catch { await new Promise(r => setTimeout(r, 200)); }
              }
              if (s.out.length) fetch(url, { method: 'POST', body: s.out.join('\n') }).catch(() => {});
            })();
          },
          send(d) { if (this.s && this.s.out.length < 240) this.s.out.push(d); },
          recv() { return (this.s && this.s.in.shift()) || ''; },
          close() { this.s = null; }
        };
        """;

    private static readonly IPEndPoint HostSide = new(IPAddress.Parse("127.0.0.1"), 1);
    private static readonly IPEndPoint GuestSide = new(IPAddress.Parse("127.0.0.2"), 1);
    private readonly IPEndPoint other;

    /// <summary>Where the guest sends to.</summary>
    public static IPEndPoint Host => HostSide;

    public static string Address => JavaScriptBridge.Eval("window.svLink ? window.svLink.address : ''", true).AsString();

    public WebLink(bool hosting)
    {
        other = hosting ? GuestSide : HostSide;
        JavaScriptBridge.Eval(Script, true);
        JavaScriptBridge.Eval($"window.svLink.open('{(hosting ? "host" : "guest")}')", true);
    }

    public void Send(byte[] data, IPEndPoint to) => JavaScriptBridge.Eval($"window.svLink.send('{System.Convert.ToBase64String(data)}')", true);

    public bool TryReceive(out byte[] data, out IPEndPoint from)
    {
        string text = JavaScriptBridge.Eval("window.svLink.recv()", true).AsString();
        from = other;
        data = text.Length == 0 ? [] : System.Convert.FromBase64String(text);
        return data.Length > 0;
    }

    public void Dispose() => JavaScriptBridge.Eval("window.svLink.close()", true);
}
