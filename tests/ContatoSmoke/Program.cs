using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

const string apiKey = "re_SIMULATED_NOT_A_CREDENTIAL";
const string emailFrom = "portfolio@notifica.example.com";
const string emailTo = "inbox@example.com";
var provider = new FakeEmailProvider();
var visual = args.Contains("--visual", StringComparer.Ordinal);
var log = new StringWriter();
var stdout = Console.Out;
Console.SetOut(log);
await using var app = PortfolioApplication.Build(["--urls", visual ? "http://127.0.0.1:5128" : "http://127.0.0.1:0"], builder =>
{
    if (visual) builder.Configuration["Contact:AllowedOrigins:0"] = "http://127.0.0.1:8128";
    builder.Configuration["RESEND_API_KEY"] = apiKey;
    builder.Configuration["Contact:EmailFrom"] = emailFrom;
    builder.Configuration["Contact:EmailTo"] = emailTo;
    builder.Logging.SetMinimumLevel(LogLevel.Information);
    builder.Services.PostConfigure<Microsoft.Extensions.Http.HttpClientFactoryOptions>("Resend", options =>
        options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = provider));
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
            || result.Contains(apiKey) || result.Contains("StackTrace") || result.Contains("não expor"))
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

var unconfiguredProvider = new FakeEmailProvider();
await using (var unconfigured = PortfolioApplication.Build(["--urls", "http://127.0.0.1:0"], builder =>
{
    builder.Configuration["RESEND_API_KEY"] = "";
    builder.Configuration["Contact:EmailFrom"] = emailFrom;
    builder.Configuration["Contact:EmailTo"] = emailTo;
    builder.Services.PostConfigure<Microsoft.Extensions.Http.HttpClientFactoryOptions>("Resend", options =>
        options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = unconfiguredProvider));
}))
{
    await unconfigured.StartAsync();
    using var test = new HttpClient { BaseAddress = new Uri(unconfigured.Urls.Single()) };
    await Check("sem chave no servidor", await test.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.ServiceUnavailable);
    unconfigured.Configuration["RESEND_API_KEY"] = apiKey;
    unconfigured.Configuration["Contact:EmailTo"] = "owner@example.com, outsider@example.com";
    await Check("destino configurado deve ser único", await test.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.ServiceUnavailable);
    if (unconfiguredProvider.Calls != 0) throw new Exception("Configuração inválida chamou o provedor.");
    await unconfigured.StopAsync();
}
await Check("contato válido", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.OK, "\"sucesso\":true");
if (provider.LastUrl != "https://api.resend.com/emails" || provider.LastAuthorization != $"Bearer {apiKey}"
    || provider.LastMethod != HttpMethod.Post) throw new Exception("Requisição ao provedor incorreta.");
using (var message = JsonDocument.Parse(provider.LastBody ?? throw new Exception("A mensagem não chegou ao simulador.")))
{
    var fields = message.RootElement;
    if (fields.GetProperty("from").GetString() != $"CLLA IT <{emailFrom}>"
        || fields.GetProperty("to").EnumerateArray().Select(x => x.GetString()).Single() != emailTo
        || fields.GetProperty("reply_to").GetString() != valid.email
        || fields.GetProperty("subject").GetString() != "Novo contato pelo portfólio CLLA IT"
        || !fields.GetProperty("text").GetString()!.Contains("Nome: Pessoa Teste\n")
        || !fields.GetProperty("text").GetString()!.EndsWith(valid.conteudo.Trim())
        || fields.TryGetProperty("html", out _))
        throw new Exception("Destinatário, remetente ou corpo incorreto.");
}
stdout.WriteLine("OK mensagem em texto, destino fixo e Responder a do visitante");

await Check("nome nulo", await http.PostAsJsonAsync("/api/formulario", new { nome = (string?)null, valid.email, valid.conteudo }), HttpStatusCode.BadRequest);
await Check("e-mail inválido", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, email = "invalido", valid.conteudo }), HttpStatusCode.BadRequest);
await Check("e-mail não pode incluir nome de exibição", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, email = "Nome <teste@example.com>", valid.conteudo }), HttpStatusCode.BadRequest);
await Check("mensagem curta", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, valid.email, conteudo = "  curto  " }), HttpStatusCode.BadRequest);
await Check("nome acima do limite", await http.PostAsJsonAsync("/api/formulario", new { nome = new string('a', 101), valid.email, valid.conteudo }), HttpStatusCode.BadRequest);
await Check("mensagem acima do limite", await http.PostAsJsonAsync("/api/formulario", new { valid.nome, valid.email, conteudo = new string('a', 3001) }), HttpStatusCode.BadRequest);
await Check("JSON inválido", await http.PostAsync("/api/formulario", new StringContent("{", Encoding.UTF8, "application/json")), HttpStatusCode.BadRequest);
if (provider.Calls != 1) throw new Exception("Entrada inválida chegou ao provedor.");

provider.Response = (HttpStatusCode.ServiceUnavailable, """{"internal":"não expor"}""");
await Check("erro do provedor", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.BadGateway);
provider.Response = (HttpStatusCode.OK, "invalid JSON");
await Check("resposta imprevista do provedor", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.BadGateway);
provider.Response = (HttpStatusCode.OK, """{"id":""}""");
await Check("provedor não confirmou", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.BadGateway);
provider.Response = (HttpStatusCode.OK, """{"id":"simulated-id"}""");
provider.Timeout = true;
await Check("tempo de resposta excedido", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.GatewayTimeout);
provider.Timeout = false;
await Check("limite de 12 requisições", await http.PostAsJsonAsync("/api/formulario", valid), HttpStatusCode.TooManyRequests);
if (provider.Calls != 5) throw new Exception("O limite não interrompeu o envio ao provedor.");
await Check("rota de saúde segue disponível", await http.GetAsync("/"), HttpStatusCode.OK);
await app.StopAsync();
if (log.ToString().Contains(apiKey) || log.ToString().Contains(valid.conteudo.Trim())) throw new Exception("O marcador de teste apareceu no log.");
stdout.WriteLine("OK chave e conteúdo ausentes dos logs; nenhum e-mail real foi enviado.");

sealed class FakeEmailProvider : HttpMessageHandler
{
    public (HttpStatusCode Status, string Body) Response { get; set; } = (HttpStatusCode.OK, """{"id":"simulated-id"}""");
    public string? LastBody { get; private set; }
    public int Calls { get; private set; }
    public string? LastUrl { get; private set; }
    public string? LastAuthorization { get; private set; }
    public HttpMethod? LastMethod { get; private set; }
    public bool Timeout { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        if (Timeout) throw new TaskCanceledException("Tempo excedido (simulado).");
        LastUrl = request.RequestUri?.AbsoluteUri;
        LastAuthorization = request.Headers.Authorization?.ToString();
        LastMethod = request.Method;
        LastBody = await request.Content!.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(Response.Status)
        {
            Content = new StringContent(Response.Body, Encoding.UTF8, "application/json")
        };
    }
}
