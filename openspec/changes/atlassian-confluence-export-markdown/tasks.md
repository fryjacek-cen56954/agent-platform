# Tasks

## 1. Server a registrace v Aspire

- [x] 1.1 Vytvořit samostatný .NET MCP server s verzemi závislostí kompatibilními se současným AppHostem; ověřit restore a build bez použití Confluence.
- [x] 1.2 Registrovat server jako `atlassian-confluence` ve file-based AppHostu; testem modelu ověřit jméno, MCP endpoint a nezměněné externí vlastnictví `llm-gateway`.
- [x] 1.3 Nastavit loopback endpoint a samostatný runtime secret pro přístup k MCP; lokálními testy ověřit odmítnutí chybějícího a chybného oprávnění a nepřítomnost hodnoty v resource metadatech.

## 2. Identifikace stránky a prohlížečová relace

- [x] 2.1 Implementovat validaci číselného ID a podporovaných HTTPS URL nakonfigurovaného hostitele; unit testy pokryjí oba tvary URL, cizí hostitele, nejednoznačná a chybná ID a pokusy o vložení cesty.
- [x] 2.2 Připravit přístup přes oddělený interaktivně přihlášený prohlížečový profil a CDP se striktní kontrolou původu a GET API cest; izolovanými testy ověřit výběr záložky, odmítnutí cizího původu, přesměrování a nepřítomnost extrakce cookies.
- [x] 2.3 Zdokumentovat lokální přihlášení, opětovné přihlášení po expiraci, ukončení profilu a samostatné riziko neautentizovaného CDP portu; zkontrolovat, že návod nevyžaduje PAT ani kopírování cookies.

## 3. Získání Markdownu a metadat

- [x] 3.1 Implementovat požadavek na jednu stránku s `body-format=markdown` bez HTML fallbacku; test dvojníkem API ověří metodu, cestu a parametr a odmítnutí chybějící či jiné reprezentace.
- [x] 3.2 Implementovat strukturovaný výstup s Markdownem, ID, názvem, URL, verzí a časem změny ze stejné odpovědi; syntetické testy pokryjí platná, prázdná, chybějící a neplatná pole.
- [x] 3.3 Stanovit konfigurovatelné konečné časové a velikostní limity, dokumentovat jejich výchozí hodnoty; testy ověří timeout a odmítnutí či výslovné označení neúplné odpovědi.
- [x] 3.4 Implementovat chybové kategorie pro relaci, připojení, autentizaci, oprávnění, nenalezenou stránku, omezení služby, chyby a neplatné odpovědi API; simulovanými testy ověřit konkrétní oznámení bez chybových těl a bez tichého fallbacku.
- [x] 3.5 Zdokumentovat tvar MCP vstupu a výstupu, podporované URL, nejistotu nedokumentovaného API parametru a možnou ztrátovost Markdownu; ověřit shodu příkladů se syntetickými testy.

## 4. Volitelné uložení Markdownu

- [x] 4.1 Přidat výslovnou volbu uložení a konfiguraci výchozí úplné cesty k souboru s možností klientské úplné cesty; testy ověří prioritu klientské cesty, chybějící či relativní cestu a nulový zápis bez volby uložení.
- [x] 4.2 Implementovat `overwrite` s výchozí hodnotou `false` a rozlišením vytvoření a přepsání; testy v izolovaném dočasném adresáři ověří všechny kombinace existence a hodnoty parametru včetně souběžného vytváření bez přepisu.
- [x] 4.3 Ošetřit chyby přístupu a zápisu a zabránit úspěšnému uložení neúplného exportu; syntetické testy ověří chyby, stav odpovědi a zachování obsahu souboru při odmítnutém přepisu.
- [x] 4.4 Zdokumentovat parametry, úplné cesty na stroji serveru, výchozí `overwrite=false`, návratové stavy a riziko libovolné cesty; ověřit, že zapisující MCP nástroj není označen jako read-only.

## 5. Integrační ověření

- [x] 5.1 Spustit integrační test MCP požadavku přes Aspire proti izolovanému dvojníkovi API/prohlížeče; ověřit jednu stránku podle ID a URL, metadata, volitelné uložení, autorizaci a propagaci chyb bez kontaktu se skutečnou Confluence.
- [x] 5.2 Prověřit logy a diagnostiku úspěšných i chybových testů pomocí syntetických sentinelů; ověřit, že neobsahují cookies, autorizační hodnoty, MCP secret ani obsah stránky.
- [x] 5.3 Spustit související testy a build, zaznamenat jejich výsledek a výslovně uvést, že podpora Markdown API a browser relace na cílovém tenantu nebyla ověřena; netestovat na reprezentativní skutečné stránce.
