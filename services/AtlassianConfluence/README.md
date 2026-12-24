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

V otevřeném okně se přihlaste běžným způsobem a ponechte záložku na stejném HTTPS hostiteli otevřenou. Server používá port 9331, pokud `CONFLUENCE_DEBUG_PORT` neurčuje jiný. AppHost používá výchozí `CONFLUENCE_HOST=csas.atlassian.net`; při změně musí být hodnota hostname bez schématu a cesty.

Pokud relace vyprší, znovu se přihlaste v tomto okně; server žádné heslo ani cookies nepožaduje. Po práci ukončete právě toto okno Chrome a bezpečně odstraňte vytvořený dočasný profil uložený v proměnné `profile`. Nesmažte svůj běžný prohlížečový profil.

**Pozor:** CDP port není autentizovaný. Každý místní proces, který k němu má přístup, může ovládat přihlášený prohlížeč. Samostatný profil nenechávejte běžet déle, než je nutné; ochrana MCP klíčem CDP port nechrání.

## Offline testy

Testy používají umělá data a místní testovací servery; neověřují přístup ke skutečné Confluence. Test ochrany před přesměrováním vyžaduje Node.js s podporou vestavěného `fetch`.

```sh
dotnet test services/AtlassianConfluence.Tests/AtlassianConfluence.Tests.csproj
```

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
