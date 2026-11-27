using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using PKHeXtra.Core;
using PKHeXtra.Sidecar;

// Protocol: one JSON object per line.
//   request  {"id": 1, "method": "open", "params": {...}}
//   response {"id": 1, "result": ..., "dirty": false} or {"id": 1, "error": {"message": "..."}}
// Requests that modify the save run one at a time; slow queries such as emulator status run concurrently so they don't block editing.

var utf8 = new UTF8Encoding(false);
var stdout = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true };
Console.SetOut(Console.Error); // keep any library's output out of the protocol
var stdin = new StreamReader(Console.OpenStandardInput(), utf8);

Names.Init();
var api = new Api();
var writeLock = new object();
var inflight = new List<Task>();
var queue = Channel.CreateUnbounded<(JsonNode? Id, string Method, JsonObject Params)>(new UnboundedChannelOptions { SingleReader = true });

void Respond(JsonNode? id, object? result, string? error)
{
    var obj = new JsonObject { ["id"] = id?.DeepClone() };
    if (error is not null)
        obj["error"] = new JsonObject { ["message"] = error };
    else
        obj["result"] = JsonSerializer.SerializeToNode(result, Json.Options);
    obj["dirty"] = api.Dirty;
    var text = obj.ToJsonString(Json.Options);
    lock (writeLock)
        stdout.WriteLine(text);
}

void Run(JsonNode? id, string method, JsonObject p)
{
    try
    {
        Respond(id, api.Dispatch(method, p), null);
    }
    catch (ApiError ex)
    {
        Respond(id, null, ex.Message);
    }
    catch (InvalidOperationException ex)
    {
        Respond(id, null, ex.Message);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        Respond(id, null, L.T("内部错误：", "Internal error: ") + ex.Message);
    }
}

var worker = Task.Run(async () =>
{
    await foreach (var (id, method, p) in queue.Reader.ReadAllAsync())
        Run(id, method, p);
});

while (await stdin.ReadLineAsync() is { } line)
{
    if (string.IsNullOrWhiteSpace(line))
        continue;
    JsonObject req;
    try
    {
        req = JsonNode.Parse(line)!.AsObject();
    }
    catch (Exception ex)
    {
        Respond(null, null, L.T("请求格式错误：", "Malformed request: ") + ex.Message);
        continue;
    }
    var id = req["id"];
    var method = req["method"]?.GetValue<string>() ?? "";
    var p = req["params"] as JsonObject ?? [];
    if (Api.IsConcurrent(method))
    {
        lock (inflight)
        {
            inflight.RemoveAll(t => t.IsCompleted);
            inflight.Add(Task.Run(() => Run(id, method, p)));
        }
    }
    else
        await queue.Writer.WriteAsync((id, method, p));
}

queue.Writer.Complete();
await worker;
Task[] rest;
lock (inflight)
    rest = [.. inflight];
await Task.WhenAll(rest);
