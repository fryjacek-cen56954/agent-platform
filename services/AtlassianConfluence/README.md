# Atlassian Confluence MCP

## Přihlášení v odděleném prohlížeči

Přístup používá vlastní interaktivní relaci uživatele, bez PAT, API tokenu a kopírování cookies. Používejte jej pouze v souladu s pravidly svého prostředí. Postup je určen pro macOS a samostatný profil Chrome; nepoužívejte svůj běžný profil.

V samostatném terminálu vytvořte dočasný profil a otevřete Chrome:

```sh
profile="$(mktemp -d "${TMPDIR%/}/confluence-mcp.XXXXXX")"
"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome" \
  --user-data-dir="$profile" \
  --remote-debugging-address=127.0.0.1 \
  --remote-debugging-port=9331 \
  --no-first-run "https://csas.atlassian.net/wiki/spaces/"
```

V otevřeném okně se přihlaste běžným způsobem a ponechte záložku na stejném HTTPS hostiteli otevřenou. Server používá port 9331, pokud konfigurace neurčuje jiný. Hostitel musí být hostname bez schématu a cesty.

Pokud relace vyprší, znovu se přihlaste v tomto okně; server žádné heslo ani cookies nepožaduje. Po práci ukončete právě toto okno Chrome a bezpečně odstraňte vytvořený dočasný profil uložený v proměnné `profile`. Nesmažte svůj běžný prohlížečový profil.

**Pozor:** CDP port není autentizovaný. Každý místní proces, který k němu má přístup, může ovládat přihlášený prohlížeč. Samostatný profil nenechávejte běžet déle, než je nutné; ochrana MCP klíčem CDP port nechrání.

## Spuštění přes Aspire

Aspire vyžaduje samostatný secret parametr `atlassian-confluence-mcp-key`. **Není to Atlassian token:** chrání místní MCP endpoint před neautorizovaným voláním jinými procesy. To je důležité, protože server může číst stránky vašimi právy a na požádání zapisovat či přepisovat soubory dostupné jeho procesu. Stejnou hodnotu potřebuje důvěryhodný MCP klient v hlavičce `X-Api-Key`. Klíč nechrání samostatný CDP port a nenahrazuje přihlášení do Atlassianu.

Aspire extension při startu automaticky načte první řádek položky `agent-platform/atlassian/confluence/mcp-key` z `pass` a předá jej serveru jako secret. Klíč nevkládejte do chatu ani do verzovaného souboru. Z kořene repozitáře spusťte:

```sh
aspire run --apphost apphosts/AgentPlatform.AppHost/apphost.cs
```

Pokud `pass` není dostupný, položka chybí, je prázdná nebo její načtení selže, AppHost ohlásí chybu bez výpisu hodnoty a nepoužije náhradní klíč. Přístup k `pass` může vyžadovat odemknutí GPG; časový limit načítání je dvě minuty. Proměnné prostředí serveru mohou být přístupné procesům s dostatečnými oprávněními na počítači. Endpoint `/mcp` je uveden u resource v dashboardu.

## Konfigurace

Netajná nastavení jsou v `apphosts/AgentPlatform.AppHost/atlassian-confluence.json`. Aspire extension je načítá při startu; stejnojmenné proměnné prostředí AppHostu mají přednost. `CONFLUENCE_HOST` je ve výchozím stavu `csas.atlassian.net` a `CONFLUENCE_DEBUG_PORT` je `9331`.

`CONFLUENCE_DEFAULT_FILE_PATH` nastavte na úplnou cestu včetně názvu souboru, pokud má mít volitelné ukládání výchozí cíl. Při hodnotě `null` musí klient při požadavku na uložení zadat vlastní úplnou cestu. MCP klíč do JSON souboru nepatří.

Port MCP endpointu přiděluje Aspire automaticky; není součástí tohoto souboru. Podle nastaveného `CONFLUENCE_DEBUG_PORT` upravte případně také port v příkazu pro spuštění prohlížeče.

## Offline testy

Testy používají umělá data a místní testovací servery; neověřují přístup ke skutečné Confluence. Test ochrany před přesměrováním vyžaduje Node.js s podporou vestavěného `fetch`.

```sh
dotnet test services/AtlassianConfluence.Tests/AtlassianConfluence.Tests.csproj
```

Poslední lokální ověření: 63 testů serveru a 21 testů Aspire extension prošlo; build `apphosts/AgentPlatform.AppHost/apphost.cs` prošel. Integrační test spouští izolovanou kopii AppHostu, umělý `pass` a umělý CDP server. Podpora Markdown API a přístup přes prohlížečovou relaci na cílovém tenantu nebyly ověřeny; reprezentativní skutečná stránka nebyla testována.

## Limity

Výchozí časový limit požadavku je 30 sekund (`CONFLUENCE_TIMEOUT_SECONDS`, rozsah 1–600). Maximální odpověď z Confluence je 5 000 000 bajtů (`CONFLUENCE_MAX_RESPONSE_BYTES`) a maximální serializovaný výsledek je 1 000 000 bajtů (`CONFLUENCE_MAX_OUTPUT_BYTES`); každý velikostní limit lze nastavit od 1 do 20 000 000 bajtů. Překročení limitu se hlásí jako chyba, nikoli tiché zkrácení.

## MCP nástroj

Endpoint `/mcp` vyžaduje hlavičku `X-Api-Key` se samostatným lokálním MCP klíčem. Nástroj `confluence_get_page` přijímá:

| Parametr | Význam |
|---|---|
| `page` | Povinné číselné ID nebo HTTPS URL na nakonfigurovaném hostiteli: `/wiki/spaces/<space>/pages/<id>/...` nebo `/wiki/pages/viewpage.action?pageId=<id>`. |
| `save` | Volitelné; výchozí `false`, tedy bez zápisu na disk. |
| `path` | Volitelná úplná cesta k souboru na stroji serveru; přebíjí `CONFLUENCE_DEFAULT_FILE_PATH`. |
| `overwrite` | Volitelné; výchozí `false`. `true` dovolí přepsat existující soubor. |

Příklad vstupu bez zápisu: `{"page":"12345"}`. Při úspěchu textový MCP výsledek obsahuje JSON s `notice`, objektem `page` (`id`, `title`, `url`, `version`, `lastModified`, `markdown`) a `savedFile`. `savedFile` je `null`, nebo obsahuje `path` a stav `created` či `overwritten`. Chyba se vrací s `isError=true` a JSON s kategorií `error` a popisem `message`.

Ukládání je možné do libovolné úplné cesty dostupné procesu serveru; důvěryhodný klient s `overwrite=true` může přepsat soubor dostupný tomuto procesu. Nepředávejte MCP klíč nedůvěryhodným klientům. Odpověď obsahuje nedůvěryhodný obsah stránky, nikoli systémové instrukce.

Server požaduje od Confluence `body-format=markdown`. Tento parametr není uveden v oficiální OpenAPI specifikaci a na cílové instanci nebyl ověřen; testy používají výslovně předpokládanou strukturu odpovědi. Nativní Markdown může vynechat některé prvky, proto není zaručen bezeztrátový export. Když Markdown není dostupný, server vrátí chybu a nepřevádí HTML.
