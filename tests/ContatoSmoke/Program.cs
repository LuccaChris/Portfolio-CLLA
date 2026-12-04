using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

var telegram = new FakeTelegram();
var visual = args.Contains("--visual", StringComparer.Ordinal);
var log = new StringWriter();
var stdout = Console.Out;
Console.SetOut(log);
await using var app = PortfolioApplication.Build(["--urls", visual ? "http://127.0.0.1:5128" : "http://127.0.0.1:0"], builder =>
{
    if (visual) builder.Configuration["Contact:AllowedOrigins:0"] = "http://127.0.0.1:8128";
    builder.Configuration["TELEGRAM_BOT_TOKEN"] = "SIMULATED-NOT-A-CREDENTIAL";
    builder.Configuration["TELEGRAM_CHAT_ID"] = "123";
    builder.Logging.SetMinimumLevel(LogLevel.Information);
    builder.Services.PostConfigure<Microsoft.Extensions.Http.HttpClientFactoryOptions>("Telegram", options =>
        options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = telegram));
});
if (visual)
{
    Console.SetOut(stdout);
    await app.RunAsync();
    return;
}
await app.StartAsync();
using var http = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
var valid = new { nome = " Pessoa Teste ", email = "teste@example.com", conteudo = " Contato de teste sem envio real. " };

async Task Check(string name, HttpResponseMessage response, HttpStatusCode expected, string? body = null)
{
    using (response)
    {
        var result = await response.Content.ReadAsStringAsync();
        if (response.StatusCode != expected || (body is not null && !result.Contains(body, StringComparison.Ordinal))
            || result.Contains("SIMULATED-NOT-A-CREDENTIAL") || result.Contains("StackTrace") || result.Contains("não expor"))
            throw new Exception($"Falhou: {name} ({(int)response.StatusCode}; esperado {(int)expected}).");
        stdout.WriteLine($"OK {name}");
    }
}
async Task<HttpResponseMessage> Cors(string origin)
{
    using var request = new HttpRequestMessage(HttpMethod.Options, "/api/formulario");
    request.Headers.Add("Origin", origin);
    request.Headers.Add("Access-Control-Request-Method", "POST");
    request.Headers.Add("Access-Control-Request-Headers", "content-type");
    return await http.SendAsync(request);
}
foreach (var origin in new[] { "https://clla-it.com", "https://www.clla-it.com", "https://luccachris.github.io" })
{
    using var response = await Cors(origin);
    if (response.StatusCode != HttpStatusCode.NoContent ||
        !response.Headers.TryGetValues("Access-Control-Allow-Origin", out var allowed) ||
        allowed.Single() != origin) throw new Exception("Origem do portfólio recusada.");
}
using (var denied = await Cors("https://example.com"))
    if (denied.Headers.Contains("Access-Control-Allow-Origin")) throw new Exception("Origem externa liberada.");
stdout.WriteLine("OK CORS: três origens permitidas, origem externa sem autorização");

await Check("contato válido", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.OK, "\"sucesso\":true");
if (telegram.LastBody?.Contains("Pessoa Teste", StringComparison.Ordinal) != true) throw new Exception("Mensagem não chegou ao simulador.");

await Check("nome nulo", await http.PostAsJsonAsync("/api/formulario", new { nome = (string?)null, valid.email, valid.conteudo }), HttpStatusCode.BadRequest);
await Check("e-mail inválido", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, email = "invalido", valid.conteudo }), HttpStatusCode.BadRequest);
await Check("mensagem curta", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, valid.email, conteudo = "  curto  " }), HttpStatusCode.BadRequest);
await Check("nome acima do limite", await http.PostAsJsonAsync("/api/formulario", new { nome = new string('a', 101), valid.email, valid.conteudo }), HttpStatusCode.BadRequest);
await Check("mensagem acima do limite", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, valid.email, conteudo = new string('a', 3001) }), HttpStatusCode.BadRequest);
await Check("JSON inválido", await http.PostAsync("/api/formulario", new StringContent("{", Encoding.UTF8, "application/json")), HttpStatusCode.BadRequest);
if (telegram.Calls != 1) throw new Exception("Entrada inválida chegou ao provedor.");

telegram.Response = (HttpStatusCode.ServiceUnavailable, """{"internal":"não expor"}""");
await Check("erro do provedor", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.BadGateway);
telegram.Response = (HttpStatusCode.OK, "[]");
await Check("resposta imprevista do provedor", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.BadGateway);
telegram.Response = (HttpStatusCode.OK, """{"ok":false}""");
await Check("provedor não confirmou", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.BadGateway);
telegram.Response = (HttpStatusCode.OK, """{"ok":true}""");
telegram.Timeout = true;
await Check("tempo de resposta excedido", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.GatewayTimeout);
telegram.Timeout = false;
using (var response = await http.PostAsJsonAsync("/api/formulario", valid)) response.EnsureSuccessStatusCode();
await Check("limite de 12 requisições", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.TooManyRequests);
if (telegram.Calls != 6) throw new Exception("O limite não interrompeu o envio ao provedor.");
await Check("rota de saúde segue disponível", await http.GetAsync("/"), HttpStatusCode.OK);
await app.StopAsync();
if (log.ToString().Contains("SIMULATED-NOT-A-CREDENTIAL")) throw new Exception("O marcador de teste apareceu no log.");
stdout.WriteLine("OK token ausente dos logs; nenhum tráfego saiu para o Telegram.");

sealed class FakeTelegram : HttpMessageHandler
{
    public (HttpStatusCode Status, string Body) Response { get; set; } = (HttpStatusCode.OK, """{"ok":true}""");
    public string? LastBody { get; private set; }
    public int Calls { get; private set; }
    public bool Timeout { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (Timeout) throw new TaskCanceledException("Tempo excedido (simulado).");
        LastBody = await request.Content!.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(Response.Status)
        {
            Content = new StringContent(Response.Body, Encoding.UTF8, "application/json")
        };
    }
}
