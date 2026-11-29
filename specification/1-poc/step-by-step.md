# Agent Platform: Step-by-step

## New Aspire Project

Nový projekt Apire založ do prázdného adresáře. "aspire new -help" uvádí že má uložené tyto šaslony projektů:

- aspire-starter Starter App (ASP.NET Core/Blazor)
- aspire-ts-cs-starter Starter App (ASP.NET Core/React, C# AppHost)
- aspire-ts-starter Starter App (Express/React, TypeScript AppHost)
- aspire-empty Empty AppHost (Choose language...)
- **aspire-ts-empty Empty (TypeScript AppHost)**
- aspire-go-empty Empty (Go AppHost)
- aspire-py-starter Starter App (FastAPI/React, TypeScript AppHost)
- aspire-go-starter Starter App (Go API/React, Go AppHost)

Zvolil jsem prázdný projekt s TypeScript (sice C# je mi bližší, ale potřebuju aby v práci nebyli všichni hned vykolejení z C#)

```bash
aspire new aspire-ts-empty -n FiryCodeReview --agents Copilot --scope project
```

Vybral jsem \*.dev.localhost (viz https://aspire.dev/reference/cli/commands/aspire-new/#use-devlocalhost-urls). Služby v Aspire tedy poběží na <něco>.dev.localhost a budou mít důvěryhodné certifikáty HTTPS.

Instalace balíčků "npm install" spadla na "missing password". Platnost přihlšení vypršela. Otevřel jsem https://artifactory.csin.cz a přes SSO jsem se přihlásil. Znovu "npm login", otevřít prohlížeč a jako fryjacek@csas.cz potvrdit a pak už "npm i" prošel.

To je celé, spadlo to v posledním kroku.

## LiteLLM v Aspire

Mám tedy funkční Podman Compose pro LiteLLM a klíče.

Pak upravit apphost.mts. Do Builderu Aspire přidat kontejner "litellm", nastavit endpoint http, načíst konfiguraci, přidat klíče z .env. Start kontejneru není automatický, ale na vyžádání.
