# Portfolio-CLLA

Portfólio de Chris Lucca com projetos, currículo e formulário de contato.

- [Portfólio publicado](https://clla-it.com/)
- [API pública: verificação de disponibilidade](https://portfolio-clla.onrender.com/)
- [Captura do portfólio](docs/evidencias/portfolio.png) · [Envio simulado no formulário](docs/evidencias/contato-simulado.png)

## Como o contato funciona

```text
Navegador (HTML + TypeScript) → POST /api/formulario (ASP.NET Core)
                             → Resend (HTTPS) → caixa de e-mail configurada
```

O backend valida os campos, limita tentativas e só informa sucesso quando o provedor aceita a mensagem e retorna um identificador. O destino e o remetente ficam fixos no servidor; o endereço do visitante é usado apenas no campo Responder a. Não há envio por Telegram, WhatsApp ou confirmação automática ao visitante. A aceitação pelo provedor não garante que o e-mail já chegou à caixa de entrada.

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
| `RESEND_API_KEY` | Chave de envio, somente no servidor. Restrinja ao domínio verificado. |
| `Contact__EmailFrom` | Endereço simples do domínio verificado no Resend (sem nome de exibição). |
| `Contact__EmailTo` | Um único endereço que recebe as mensagens do portfólio. |
| `Contact__AllowedOrigins__0`, `Contact__AllowedOrigins__1`, … | Lista opcional de origens (protocolo, domínio e porta, se houver, sem caminho nem barra final). Quando definida, substitui a lista padrão. |
| `ASPNETCORE_HTTP_PORTS` | Porta HTTP interna no contêiner, de acordo com o host. |

Por padrão, o CORS autoriza apenas as origens HTTPS `clla-it.com`, `www.clla-it.com` e `luccachris.github.io`. Em teste local, inclua a origem HTTP de loopback do frontend. CORS é uma regra do navegador, não um mecanismo de autenticação. O formulário tem limite compartilhado de 12 tentativas por minuto **por instância** (sem fila), e recusa temporariamente com HTTP 429 quando o limite é atingido. Sem a configuração de envio, o endpoint devolve HTTP 503 e não tenta enviar.

### Testes sem envio real

```sh
dotnet build backend/backend.csproj -c Release
dotnet run --project tests/ContatoSmoke -c Release
```

A suíte usa HTTP local e substitui o serviço de e-mail por um simulador. Confere remetente, destino fixo, endereço de resposta, validação, origens permitidas, falta de configuração, falhas do provedor, tempo excedido e limite de tentativas. A captura histórica usa dados fictícios.

## Deploy

O frontend é publicado no GitHub Pages com domínio próprio. O backend usa Docker no Render, com contexto em `backend/`. Para conferir apenas a inicialização do contêiner local:

```sh
docker build -t portfolio-clla-api backend
docker run --rm -p 127.0.0.1:8080:8080 -e ASPNETCORE_HTTP_PORTS=8080 portfolio-clla-api
```

Verifique o domínio de envio no Resend antes de ativar a integração. Use um subdomínio dedicado e acrescente apenas os registros de envio indicados pelo painel; não substitua os registros do site nem do e-mail principal. Configure as três variáveis de envio e a porta do ambiente no painel do Render. Não grave credenciais em `appsettings.json`, no Git ou no JavaScript. Após o deploy, confira a API pelo GET na raiz e a página pública. Faça um único teste autorizado com dados fictícios e confirme o recebimento na caixa de entrada; um HTTP 200 no formulário, sozinho, atesta apenas a aceitação pelo provedor.
