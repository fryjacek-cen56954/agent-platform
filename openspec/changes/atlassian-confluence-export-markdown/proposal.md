# Proposal

## Why

Agenti potřebují získat obsah Confluence stránky jako Markdown prostřednictvím sdíleného MCP serveru spravovaného Aspire. V prostředí není k dispozici PAT ani API token a přístup přes vlastní přihlášenou prohlížečovou relaci je podle uživatele tolerován.

## What Changes

- Přidat do AppHostu resource `atlassian-confluence`, který provozuje čtecí MCP server pro Confluence Cloud.
- Umožnit získání jedné stránky podle jejího číselného ID nebo URL; obsah vyžádat přímo v Markdownu z Confluence API bez lokálního převodu HTML.
- Vrátit obsah společně s metadaty stránky, uplatnit limity a zřetelně hlásit chyby, nedostupný Markdown i neúplný výstup.
- Volitelně uložit Markdown na disk serveru do výchozí nakonfigurované úplné cesty nebo úplné cesty zadané klientem; parametr `overwrite` řídí přepis existujícího souboru a výchozí hodnotou je `false`.
- Použít interaktivně přihlášenou prohlížečovou relaci bez PAT; chránit MCP přístup a citlivé údaje.
- Ověřit chování pomocí umělých dat bez testování na reprezentativní skutečné stránce. Dostupnost nedokumentovaného Markdown formátu na cílové instanci zůstane do samostatného ověření neznámá.

## Capabilities

### New Capabilities

- `atlassian-confluence-export-markdown`: MCP přístup k jedné Confluence stránce v Markdownu včetně metadat, volitelného uložení na disk, bezpečného provozu a diagnostiky.

### Modified Capabilities

Žádné.

## Impact

- `apphosts/AgentPlatform.AppHost/` a nový server nebo podpůrné projekty v repozitáři; existující resource `llm-gateway` se nemění.
- Confluence Cloud REST API, lokální prohlížečová relace, MCP klienti komunikující přes HTTP a souborový systém serveru.
- Konkrétní konverze na Markdown probíhá na straně Confluence; parametr je podle dostupných zdrojů nedokumentovaný a na cílové instanci neověřený.
- Mimo rozsah jsou sady a stromy stránek, stránkování jejich výsledků, zápis do Confluence, Jira, ukládání příloh a obcházení firemních pravidel.
