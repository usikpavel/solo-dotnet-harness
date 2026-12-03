using System.Net;
using System.Net.Sockets;
using System.Text;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

var once = args.Contains("--once", StringComparer.OrdinalIgnoreCase);
var portArg = args.FirstOrDefault(arg => !arg.StartsWith("--", StringComparison.Ordinal));
var port = portArg is null ? 8099 : int.Parse(portArg);
var source = Path.Combine(Directory.GetCurrentDirectory(), "Examples", "encoding", "shift_jis.source.html");
var html = File.ReadAllText(source, Encoding.UTF8);
var page = Encoding.GetEncoding(932).GetBytes(html);

var listener = new TcpListener(IPAddress.Loopback, port);
listener.Start();
Console.WriteLine($"listening on http://127.0.0.1:{port}/shift_jis.html");

while (true)
{
    using var client = await listener.AcceptTcpClientAsync();
    using var stream = client.GetStream();
    using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
    var request = await reader.ReadLineAsync();
    while (!string.IsNullOrEmpty(await reader.ReadLineAsync()))
    {
    }

    var path = request?.Split(' ').ElementAtOrDefault(1) ?? "/";
    if (path == "/shift_jis.html")
        await WriteResponseAsync(stream, "200 OK", "text/html; charset=Shift_JIS", page);
    else
        await WriteResponseAsync(stream, "404 Not Found", "text/plain; charset=ASCII", Encoding.ASCII.GetBytes("not found"));

    if (once)
        return;
}

static async Task WriteResponseAsync(Stream stream, string status, string contentType, byte[] body)
{
    var head = $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n";
    await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
    await stream.WriteAsync(body);
}
