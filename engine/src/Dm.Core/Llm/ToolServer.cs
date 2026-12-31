using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dm.Core.Llm;

/// <summary>A tool with one text argument.</summary>
public sealed record ToolSpec(string Name, string Description, string Argument, string ArgumentDescription);

/// <summary>
/// The smallest MCP server that Claude Code can use: JSON answers over HTTP, on this machine only. Every model call gets an
/// address with a secret of its own, which is also how the handler knows who is asking.
/// </summary>
public sealed class ToolServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly IReadOnlyList<ToolSpec> _tools;
    private readonly Func<string, string, string, string> _use;
    private readonly int _port;

    /// <param name="use">(key, tool, argument) → what the model is told.</param>
    public ToolServer(IReadOnlyList<ToolSpec> tools, Func<string, string, string, string> use)
    {
        (_tools, _use) = (tools, use);
        using (var probe = new TcpListener(IPAddress.Loopback, 0)) { probe.Start(); _port = ((IPEndPoint)probe.LocalEndpoint).Port; }
        _listener.Prefixes.Add($"http://127.0.0.1:{_port}/");
        _listener.Start();
        _ = Task.Run(ListenAsync);
    }

    public string Url(string key) => $"http://127.0.0.1:{_port}/{key}";

    private async Task ListenAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext c;
            try { c = await _listener.GetContextAsync().ConfigureAwait(false); }
            catch (Exception) { return; }   // closed
            _ = Task.Run(async () =>
            {
                try { await AnswerAsync(c).ConfigureAwait(false); }
                catch (Exception) { try { c.Response.Abort(); } catch (Exception) { } }
            });
        }
    }

    private async Task AnswerAsync(HttpListenerContext c)
    {
        string? answer = null;
        if (c.Request.HttpMethod == "POST")
        {
            using var reader = new StreamReader(c.Request.InputStream, Encoding.UTF8);
            answer = Reply(c.Request.Url!.AbsolutePath.Trim('/'), await reader.ReadToEndAsync().ConfigureAwait(false));
            c.Response.StatusCode = answer is null ? 202 : 200;
        }
        else c.Response.StatusCode = 405;   // no stream of its own, no session to end
        if (answer is not null)
        {
            c.Response.ContentType = "application/json";
            await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(answer)).ConfigureAwait(false);
        }
        c.Response.Close();
    }

    /// <summary>One JSON-RPC message; null when it wants no answer.</summary>
    public string? Reply(string key, string body)
    {
        using var doc = JsonDocument.Parse(body);
        var m = doc.RootElement;
        if (!m.TryGetProperty("id", out var id)) return null;
        string method = m.TryGetProperty("method", out var me) ? me.GetString() ?? "" : "";
        m.TryGetProperty("params", out var p);
        JsonObject? result = method switch
        {
            "initialize" => new JsonObject
            {
                ["protocolVersion"] = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("protocolVersion", out var v) ? v.GetString() : "2025-06-18",
                ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                ["serverInfo"] = new JsonObject { ["name"] = "table", ["version"] = "1" },
            },
            "ping" => new JsonObject(),
            "tools/list" => new JsonObject { ["tools"] = new JsonArray(_tools.Select(t => (JsonNode)new JsonObject
            {
                ["name"] = t.Name, ["description"] = t.Description,
                ["inputSchema"] = new JsonObject
                {
                    ["type"] = "object", ["required"] = new JsonArray(t.Argument),
                    ["properties"] = new JsonObject { [t.Argument] = new JsonObject { ["type"] = "string", ["description"] = t.ArgumentDescription } },
                },
            }).ToArray()) },
            "tools/call" => Call(key, p),
            _ => null,
        };
        var reply = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = JsonNode.Parse(id.GetRawText()) };
        if (result is not null) reply["result"] = result;
        else reply["error"] = new JsonObject { ["code"] = -32601, ["message"] = "Unknown method" };
        return reply.ToJsonString();
    }

    private JsonObject Call(string key, JsonElement p)
    {
        string name = p.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "", argument = "";
        if (_tools.FirstOrDefault(t => t.Name == name) is { } tool && p.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object
            && a.TryGetProperty(tool.Argument, out var v) && v.ValueKind == JsonValueKind.String) argument = v.GetString() ?? "";
        string text;
        bool failed = false;
        try { text = _use(key, name, argument); }
        catch (Exception e) { (text, failed) = ("The record could not be read: " + e.Message, true); }
        return new JsonObject { ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }), ["isError"] = failed };
    }

    public void Dispose() { try { _listener.Close(); } catch (Exception) { } }
}
