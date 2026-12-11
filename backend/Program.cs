using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

PortfolioApplication.Build(args).Run();

internal static class PortfolioApplication
{
    internal static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ApplicationName = typeof(PortfolioApplication).Assembly.GetName().Name
        });
        configure?.Invoke(builder);

        // The key is set on each provider request; disable client logging.
        builder.Services.AddHttpClient("Resend", client =>
        {
            client.BaseAddress = new Uri("https://api.resend.com");
            client.Timeout = TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize = 65536;
        })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .RemoveAllLoggers();

        var origins = builder.Configuration.GetSection("Contact:AllowedOrigins").GetChildren()
            .Select(entry => entry.Value?.Trim())
            .Where(origin => !string.IsNullOrEmpty(origin))
            .Select(origin => origin!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (origins.Length == 0)
            origins = ["https://clla-it.com", "https://www.clla-it.com", "https://luccachris.github.io"];

        if (origins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var url)
            || !(url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback))
            || !string.Equals(origin, url.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase)
            || url.UserInfo.Length != 0 || url.Host.Contains('*')))
            throw new InvalidOperationException("Contact:AllowedOrigins deve conter origens HTTPS ou HTTP local, sem caminhos nem curingas.");

        builder.Services.AddCors(options => options.AddPolicy("PermitirFrontend", policy =>
            policy.WithOrigins(origins).WithMethods("POST").WithHeaders("Content-Type")));
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // One small budget per instance, independent of untrusted forwarded IP headers.
            options.AddFixedWindowLimiter("contato", limiter =>
            {
                limiter.PermitLimit = 12;
                limiter.Window = TimeSpan.FromMinutes(1);
                limiter.QueueLimit = 0;
            });
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await context.HttpContext.Response.WriteAsJsonAsync(
                    new { mensagem = "Limite de envios atingido. Aguarde e tente novamente." }, cancellationToken);
            };
        });
        builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
        {
            options.InvalidModelStateResponseFactory = _ => new BadRequestObjectResult(
                new { mensagem = "Verifique o nome, o e-mail e o tamanho da mensagem." });
        });

        var app = builder.Build();
        if (!app.Environment.IsDevelopment()) app.UseExceptionHandler(handler => handler.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new { mensagem = "Ocorreu um erro ao processar o contato." });
        }));
        app.UseHttpsRedirection();
        app.UseRouting();
        app.UseCors("PermitirFrontend");
        app.UseRateLimiter();
        app.MapControllers();
        app.MapGet("/", () => "✅ API do Portfolio-CLLA está rodando!");
        return app;
    }
}
