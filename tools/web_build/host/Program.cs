// Serves the web export to an iPad in the same Wi-Fi. A browser only runs it over HTTPS with the two isolation headers.
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

const int Port = 8443;
string web = Path.Combine(AppContext.BaseDirectory, "web");
var addresses = NetworkInterface.GetAllNetworkInterfaces()
    .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
    .SelectMany(n => n.GetIPProperties().UnicastAddresses)
    .Select(a => a.Address)
    .Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a))
    .OrderByDescending(a => a.GetAddressBytes()[0] == 192) // the home router's range first, before virtual adapters
    .ToList();

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
var certificate = Certificate(addresses);
builder.WebHost.ConfigureKestrel(o =>
{
    o.Limits.MaxRequestBodySize = 1 << 20; // also for a request that names no length
    o.ListenAnyIP(Port, l => l.UseHttps(certificate));
});
var app = builder.Build();
app.Use((context, next) =>
{
    var address = context.Connection.RemoteIpAddress;
    if (address is { IsIPv4MappedToIPv6: true }) address = address.MapToIPv4();
    if (address == null || !(IPAddress.IsLoopback(address) || IsPrivate(address))) { context.Response.StatusCode = 403; return Task.CompletedTask; }
    context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
    context.Response.Headers["Cross-Origin-Embedder-Policy"] = "require-corp";
    context.Response.Headers["Cache-Control"] = "no-cache";
    return next(context);
});
var types = new FileExtensionContentTypeProvider();
types.Mappings[".wasm"] = "application/wasm";
types.Mappings[".pck"] = "application/octet-stream";
var files = new PhysicalFileProvider(web);
// The two players: a page in a browser has no UDP, so each posts its packets here and takes the other one's.
var mail = new Dictionary<string, Queue<string>> { ["host"] = new(), ["guest"] = new() };
string hostPage = "", guestPage = "";
app.MapGet("/address", () => string.Join("  oder  ", addresses.Take(3).Select(a => $"https://{a}:{Port}")));
app.MapPost("/net", async (HttpContext c, string role, string id) =>
{
    if (role != "host" && role != "guest") return Results.BadRequest();
    if (c.Request.ContentLength > 1 << 20) return Results.BadRequest();
    string body = await new StreamReader(c.Request.Body).ReadToEndAsync();
    string mine = role, theirs = role == "host" ? "guest" : "host";
    lock (mail)
    {
        // A page that joins anew must not get what was meant for the one before it.
        ref string page = ref role == "host" ? ref hostPage : ref guestPage;
        if (page != id) { page = id; mail[mine].Clear(); }
        foreach (var packet in body.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            if (packet.Length <= 1 << 18) mail[theirs].Enqueue(packet); // the game's own are far smaller
        while (mail[theirs].Count > 240) mail[theirs].Dequeue();
    }
    for (int wait = 0; wait < 4; wait++)
    {
        lock (mail) if (mail[mine].Count > 0) break;
        await Task.Delay(2);
    }
    lock (mail)
    {
        string got = string.Join('\n', mail[mine]);
        mail[mine].Clear();
        return Results.Text(got);
    }
});
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
app.UseStaticFiles(new StaticFileOptions { FileProvider = files, ContentTypeProvider = types });
await app.StartAsync();
Console.WriteLine($"\nOn this PC, open:   https://localhost:{Port}");
Console.WriteLine("\nOn the iPad, open (same Wi-Fi):\n");
foreach (var a in addresses) Console.WriteLine($"    https://{a}:{Port}");
if (addresses.Count == 0) Console.WriteLine("    No home network found. Is the PC in the Wi-Fi?");
Console.WriteLine("\nLeave this window open while you play. Close it to stop.");
await app.WaitForShutdownAsync();

static bool IsPrivate(IPAddress a)
{
    if (a.AddressFamily != AddressFamily.InterNetwork) return a.IsIPv6LinkLocal || a.IsIPv6UniqueLocal;
    var b = a.GetAddressBytes();
    return b[0] == 10 || (b[0] == 172 && b[1] >= 16 && b[1] < 32) || (b[0] == 192 && b[1] == 168);
}

// Made on this PC at the first start and kept, so the iPad asks only once.
static X509Certificate2 Certificate(List<IPAddress> addresses)
{
    string path = Path.Combine(AppContext.BaseDirectory, "certificate.pfx");
    if (!File.Exists(path))
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=Spukvilla", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("localhost");
        foreach (var a in addresses) names.AddIpAddress(a);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
        using var made = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(300));
        File.WriteAllBytes(path, made.Export(X509ContentType.Pfx));
    }
    return X509CertificateLoader.LoadPkcs12FromFile(path, null);
}
