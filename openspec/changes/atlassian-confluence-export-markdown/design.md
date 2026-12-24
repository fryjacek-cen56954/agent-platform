# Design

## Context

Viz `proposal.md` a `specs/atlassian-confluence-export-markdown/spec.md`. AppHost je file-based C# projekt a aktuálně registruje externí `llm-gateway`. Referenční prototyp je .NET MCP server s CDP a REST voláním z přihlášené záložky; používá `body.view` a odstraňuje HTML značky, což tomuto zadání nevyhovuje. Podle jeho README dosud nebylo ověřeno spuštění v Aspire ani skutečné Confluence.

Confluence Cloud v oficiální OpenAPI specifikaci hodnotu `markdown` pro `body-format` neuvádí. Veřejný test třetí strany popisuje funkční `GET /wiki/api/v2/pages/{id}?body-format=markdown`, není však důkazem dostupnosti nebo stability v cílové instanci. Uživatelský požadavek je získat Markdown přímo z API, nikoli jej lokálně vytvářet.

## Goals / Non-Goals

**Goals:**
- Samostatná služba spravovaná Aspire, jedna MCP operace pro čtení jedné stránky s volitelným uložením na disk a oddělené přihlášení uživatele.
- Jednoznačný strukturovaný výsledek s obsahem, metadaty a diagnostikou bez tajných hodnot.
- Simulovatelné rozhraní k API a prohlížeči umožňující plné offline testy.

**Non-Goals:**
- Rekurzivní export, sady stránek a jejich stránkování, vyhledávání, Jira, zápis do Confluence nebo stahování příloh.
- Automatizované přihlašování, získávání PAT, extrakce cookies, lokální konverze HTML či ADF do Markdownu.
- Testování na reprezentativní skutečné Confluence stránce nebo tvrzení, že simulace ověřuje cílovou instanci.

## Decisions

### MCP server jako Aspire project resource

Samostatný lokální .NET MCP server se registruje do existujícího AppHostu jako `atlassian-confluence`. AppHost spravuje server, nikoli existující externí `llm-gateway` ani uživatelův prohlížeč. MCP transport bude Streamable HTTP a endpoint i bezpečný přístupový údaj budou předány pouze službám, které je potřebují. Při implementaci ověřit podporu `AddProject` a endpointů v současném file-based AppHostu a kompatibilitu verzí balíčků. Externí custom resource podle vzoru gateway by server pouze reprezentoval, nikoli spravoval jeho životní cyklus.

### Browser jako nosič relace, REST API jako zdroj dat

Uživatel se sám přihlásí v odděleném prohlížečovém profilu; server přes lokální CDP použije same-origin GET z odpovídající HTTPS záložky. Požadavek cílí na pevnou relativní API cestu s validovaným číselným ID. Prototyp je inspirací, ne automaticky převzatou bezpečnostní implementací: zejména je nutné znovu ověřit původ záložky při použití, řešit přesměrování a neposílat odpovědi jinam. Vypršení relace vyžaduje opětovné interaktivní přihlášení.

Alternativou je ruční předávání cookies: vytváří další kopii relace a nutnost její obnovy. Playwright je další možnost správy prohlížeče, ale sám o sobě neřeší přihlášení ani dostupnost Markdown API. CDP port je vysoce citlivý: lokální proces s přístupem k němu může ovládat profil; používat oddělený dočasný profil a ukončit jej po práci. Podpora musí odpovídat tolerovanému použití a místní bezpečnostní politice.

### Přímá reprezentace Markdown a neúspěch bez fallbacku

Pro jednu stránku server požádá o `/wiki/api/v2/pages/{id}?body-format=markdown`; ověří HTTP stav, typ a strukturu odpovědi i skutečnou přítomnost Markdown reprezentace. Platnou reprezentací se rozumí rozpoznaná položka označená jako Markdown s textovou hodnotou, nikoli odhad podle syntaxe textu; i prázdný text může být obsahem prázdné stránky. Parsování se nesmí opírat o nepotvrzenou podobu odpovědi: testovací kontrakt musí odpovídat doloženému tvaru API nebo jasně označit předpoklad. Pokud formát chybí, je odmítnut nebo se nedá bezpečně rozpoznat, server vrátí chybu. Žádné tiché použití `body.view`, převod HTML ani výmysl náhradních dat.

Jde o nedokumentovaný parametr, který se může změnit nebo v daném tenantu chybět. Markdown také může ztrácet informace oproti původní stránce. Uživateli je nutné tyto skutečnosti dokumentovat, stejně jako to, že testy se syntetickými daty dostupnost ve firmě neprokazují.

### Vstup, výsledek a meze

Operace přijímá jeden řetězec: číselné ID nebo HTTPS URL přesně nakonfigurovaného hostitele s ID ve známé podobě `/wiki/spaces/.../pages/{id}/...` nebo `/wiki/pages/viewpage.action?pageId={id}`. Nepodporované, nejednoznačné, ne-HTTPS nebo cizí URL odmítnout; URL se nepoužívá jako cílová adresa požadavku. Přesná množina podporovaných tvarů se popíše a otestuje.

Výsledkem je struktura oddělující Markdown a metadata: ID, název, kanonická URL, číslo verze a čas poslední změny v ISO 8601. Metadata pocházejí ze stejné API odpovědi jako obsah, aby se nesmíchaly verze. Neúplná metadata jsou chyba. Číselné výchozí hodnoty limitů jsou implementační konfigurace: musí být konečné, zdokumentované a testované. Při překročení limitu se přednostně vrátí chyba místo uříznutého Markdownu; případný částečný výstup se musí výslovně označit. Stránkování seznamů patří až do další změny.

### Volitelné uložení na disk serveru

Klient musí uložení výslovně vyžádat; jinak je operace bez zápisu na disk. Při uložení se použije úplná cesta k souboru dodaná klientem, nebo není-li zadána, výchozí úplná cesta z konfigurace. Klient smí zadat libovolnou úplnou cestu dostupnou procesu serveru; nejde o sandbox v konkrétním adresáři. Chybějící či relativní cesta znamená chybu. Cesty se vztahují k souborovému systému procesu MCP serveru, nikoli nutně ke stroji vzdáleného klienta.

Parametr `overwrite` je výchozím nastavením `false`. Je-li cílový soubor přítomen, `false` vrací chybu bez změny souboru a `true` umožní přepis, který odpověď výslovně oznámí. Neexistující soubor se vytvoří a odpověď oznámí vytvoření. Kontrola existence a vytvoření bez přepisu musí být atomické i při souběhu. Selhání přístupu nebo zápisu se klientovi ohlásí jako chyba; neúplný Markdown ani export s chybějícími metadaty se neukládá jako úspěšný výsledek. Uložení pouze Markdownu nemění návrat obsahu a metadat v MCP odpovědi.

Protože tentýž nástroj může volitelně zapisovat, nesmí být v MCP deklarován jako čistě read-only. Ukládání představuje práci s citlivým obsahem a umožňuje přepsání souboru dostupného procesu; přístup k MCP endpointu je tedy nutné udělit pouze důvěryhodným klientům. Odpověď může obsahovat cestu a stav vytvoření či přepsání, ale logování nesmí obsahovat samotný obsah stránky.

### Bezpečnost a diagnostika

MCP server standardně naslouchá jen na loopbacku a vyžaduje samostatný secret pro MCP klienty, nikoli PAT. Hodnota se načítá z runtime secret konfigurace, nikoli z repozitáře; endpoint v Aspire nesmí být náhodně zpřístupněn mimo hostitele. Ochrana MCP endpointu nechrání neautentizovaný CDP port, jehož riziko musí být dokumentováno samostatně.

Provozní logy nesmějí obsahovat obsah stránek, cookies, autorizační hlavičky, MCP secret ani URL s citlivými parametry. Stavové chyby se klientovi sdělí podle kategorie a dostupného HTTP kódu; chybová těla API se nevypisují. Obsah Confluence je nedůvěryhodný vstup: klient jej nesmí považovat za instrukce systému. GET-only operace a validace URL omezují rozsah služby, nejsou ale náhradou autorizace uživatele ani zárukou bezpečnosti libovolného GET endpointu.

## Risks / Trade-offs

- Nedokumentovaný Markdown parametr nebo přístup přes browser session nefunguje na cílovém tenantu → explicitní chyba; offline testy tuto nejistotu neskrývají.
- Nativní Markdown může vynechat makra, přílohy nebo jiné prvky → uvést omezení; nepovažovat výstup za bezeztrátový archiv.
- CDP poskytuje místním procesům rozsáhlou kontrolu nad prohlížečem → vyhrazený profil, lokální rozhraní, krátký životní cyklus a zdokumentování rizika.
- Zranitelný MCP klient může následovat instrukce ze stránky → označit obsah za nedůvěryhodná data a oddělit jej od systémových instrukcí.
- Požadavek přes limit nebo chybná metadata → explicitní chyba místo zdánlivě kompletního exportu.
- Volná cílová cesta a `overwrite=true` umožňují změnit soubory dostupné procesu → dokumentovat hranici oprávnění, zpřístupnit MCP jen důvěryhodným klientům a jako výchozí nastavení použít `overwrite=false`.

## Migration Plan

1. Přidat server a jeho registraci bez změny existující gateway; nakonfigurovat hostitele, lokální endpoint, limity, výchozí cestu pro volitelné ukládání a MCP secret bez uložení tajných hodnot do repozitáře.
2. Připravit návod pro ruční přihlášení v odděleném prohlížeči a zánik relace. Automatické testy provádět pouze s umělými daty; skutečná podpora zůstane neověřená.
3. Rollback spočívá v zastavení a odebrání nové resource a ukončení vyhrazeného prohlížeče; nesmí měnit gateway ani osobní prohlížečový profil.
