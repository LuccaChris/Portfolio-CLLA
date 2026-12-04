# Portfolio-CLLA

Portfólio de Chris Lucca com projetos, currículo e formulário de contato.

- [Portfólio publicado](https://clla-it.com/)
- [API pública: verificação de disponibilidade](https://portfolio-clla.onrender.com/)
- [Captura do portfólio](docs/evidencias/portfolio.png) · [Envio simulado no formulário](docs/evidencias/contato-simulado.png)

## Como o contato funciona

```text
Navegador (HTML + TypeScript) → POST /api/formulario (ASP.NET Core)
                             → API do Telegram (bot) → chat configurado
```

O backend valida os campos, limita tentativas e só informa sucesso quando a API do Telegram confirma a operação. O código deste repositório não envia mensagens por WhatsApp. Para emergências ou revisões, confirme disponibilidade da API sem enviar formulários reais.

## Rodar no VS Code

Requisitos: Node.js com npm e SDK do .NET 8. Na raiz:

```sh
npm ci
npm run check
npm run build
dotnet run --project backend --no-launch-profile --urls http://127.0.0.1:5128
```

O frontend é estático. Abra-o com um servidor local (por exemplo, Live Server). Para apontar o formulário à API local, altere **só na sua cópia de teste** o atributo `data-api-url` no `index.html` para `http://127.0.0.1:5128/api/formulario`. Configure a origem exata do servidor estático na API. Não faça commit de URLs locais nem de credenciais.

| Variável de ambiente | Para que serve |
| --- | --- |
| `TELEGRAM_BOT_TOKEN` | Token do bot, somente no servidor. |
| `TELEGRAM_CHAT_ID` | Identificador do chat autorizado a receber os contatos. |
| `Contact__AllowedOrigins__0`, `Contact__AllowedOrigins__1`, … | Lista opcional de origens (protocolo, domínio e porta, se houver, sem caminho nem barra final). Quando definida, substitui a lista padrão. |
| `ASPNETCORE_HTTP_PORTS` | Porta HTTP interna no contêiner, de acordo com o host. |

Por padrão, o CORS autoriza apenas as origens HTTPS `clla-it.com`, `www.clla-it.com` e `luccachris.github.io`. Em teste local, inclua a origem HTTP de loopback do frontend. CORS é uma regra do navegador, não um mecanismo de autenticação. O formulário tem limite compartilhado de 12 tentativas por minuto **por instância** (sem fila), e recusa temporariamente com HTTP 429 quando o limite é atingido. Sem a configuração do bot, o endpoint devolve HTTP 503 e não tenta enviar.

### Testes sem envio real

```sh
dotnet build backend/backend.csproj -c Release
dotnet run --project tests/ContatoSmoke -c Release
```

A suíte usa HTTP local e substitui o Telegram por um simulador. Exercita validação, origens permitidas, indisponibilidade do provedor, tempo excedido e limite de tentativas. A captura do formulário usa o mesmo simulador, com dados fictícios.

## Deploy

O frontend é publicado no GitHub Pages com domínio próprio. O backend usa Docker no Render, com contexto em `backend/`. Para conferir apenas a inicialização do contêiner local:

```sh
docker build -t portfolio-clla-api backend
docker run --rm -p 127.0.0.1:8080:8080 -e ASPNETCORE_HTTP_PORTS=8080 portfolio-clla-api
```

Configure segredos e a porta do ambiente no painel do host. Não grave credenciais em `appsettings.json`, nem no JavaScript. Após um deploy, confira a API pelo GET na raiz e a página pública antes de testar entregas reais.
