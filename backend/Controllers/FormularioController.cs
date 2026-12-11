using backend.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text.Json;

[ApiController]
[Route("api/[controller]")]
public class FormularioController : ControllerBase
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;

    public FormularioController(IHttpClientFactory factory, IConfiguration configuration)
    {
        _httpClient = factory.CreateClient("Resend");
        _configuration = configuration;
    }

    [HttpPost]
    [EnableRateLimiting("contato")]
    [RequestSizeLimit(32768)]
    public async Task<IActionResult> EnviarMensagem([FromBody] Mensagem mensagem, CancellationToken cancellationToken)
    {
        var nome = mensagem.Nome.Trim();
        var conteudo = mensagem.Conteudo.Trim();
        var replyTo = mensagem.Email.Trim();
        if (nome.Length == 0 || conteudo.Length < 10)
            return BadRequest(new { mensagem = "Preencha o nome e uma mensagem com pelo menos 10 caracteres." });

        if (!IsSingleAddress(replyTo))
            return BadRequest(new { mensagem = "Informe um único endereço de e-mail válido." });

        var apiKey = _configuration["RESEND_API_KEY"]?.Trim();
        var sender = _configuration["Contact:EmailFrom"]?.Trim();
        var recipient = _configuration["Contact:EmailTo"]?.Trim();
        if (string.IsNullOrEmpty(apiKey) || !apiKey.StartsWith("re_", StringComparison.Ordinal)
            || apiKey.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))
            || !IsSingleAddress(sender) || !IsSingleAddress(recipient))
            return StatusCode(503, new { mensagem = "Contato temporariamente indisponível." });

        // Only the reply address and message content come from the visitor.
        var body = $"Nova mensagem enviada pelo formulário do portfólio.\n\nNome: {nome}\nE-mail informado: {replyTo}\n\nMensagem:\n{conteudo}";
        using var request = new HttpRequestMessage(HttpMethod.Post, "/emails");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = JsonContent.Create(new
        {
            from = $"CLLA IT <{sender}>",
            to = new[] { recipient },
            reply_to = replyTo,
            subject = "Novo contato pelo portfólio CLLA IT",
            text = body
        });
        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return StatusCode(502, new { mensagem = "Não foi possível entregar a mensagem." });

            using var result = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(cancellationToken));
            if (result.RootElement.ValueKind != JsonValueKind.Object ||
                !result.RootElement.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(id.GetString()))
                return StatusCode(502, new { mensagem = "Não foi possível confirmar o envio." });

            return Ok(new { sucesso = true, mensagem = "Mensagem aceita para envio." });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(504, new { mensagem = "O serviço de e-mail demorou para responder." });
        }
        catch (HttpRequestException)
        {
            return StatusCode(502, new { mensagem = "Serviço de e-mail indisponível." });
        }
        catch (JsonException)
        {
            return StatusCode(502, new { mensagem = "Resposta inválida do serviço de e-mail." });
        }
    }

    private static bool IsSingleAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        !value.Any(char.IsControl) &&
        MailAddress.TryCreate(value, out var address) &&
        string.Equals(address.Address, value, StringComparison.Ordinal);
}
