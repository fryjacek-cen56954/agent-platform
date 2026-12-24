# Spec Delta

## Purpose

Umožnit MCP klientům získat jednu přístupnou stránku Confluence Cloud jako Markdown přímo z Confluence API, včetně metadat, volitelného uložení a srozumitelné diagnostiky.

## ADDED Requirements

### Requirement: Aspire resource pro Confluence MCP
Aspire AppHost MUST registrovat MCP server jako resource `atlassian-confluence` a spravovat jeho životní cyklus nezávisle na `llm-gateway`. MCP klient MUST mít k dispozici endpoint serveru.

#### Scenario: Spuštění AppHostu
- **WHEN** je AppHost spuštěn s platnou konfigurací MCP serveru
- **THEN** dashboard zobrazí resource `atlassian-confluence` a klient může použít jeho MCP endpoint
- **AND** AppHost nemění životní cyklus externí `llm-gateway`

### Requirement: Zadání jedné stránky
MCP server MUST přijmout buď číselné ID jedné stránky, nebo její HTTPS URL na nakonfigurovaném Confluence hostiteli a určit z ní jednoznačné číselné ID. Neplatný, nepodporovaný nebo cizí vstup MUST odmítnout před požadavkem na Confluence.

#### Scenario: Zadání ID
- **WHEN** klient zadá platné číselné ID stránky
- **THEN** server požádá o odpovídající jedinou stránku

#### Scenario: Zadání URL
- **WHEN** klient zadá podporovanou HTTPS URL nakonfigurovaného hostitele s jednoznačným číselným ID stránky
- **THEN** server vyžádá stejnou stránku jako při zadání tohoto ID

#### Scenario: Neplatný nebo cizí vstup
- **WHEN** vstup není platné ID ani podporovaná URL nakonfigurovaného hostitele
- **THEN** server vrátí srozumitelnou chybu a neodešle požadavek na Confluence

### Requirement: Markdown přímo z Confluence
Server MUST pro obsah požádat Confluence API o reprezentaci Markdown a vrátit text získaný z odpovědi. MUST neprovádět lokální převod z HTML ani na něj při selhání tiše přepínat.

#### Scenario: Dostupný Markdown
- **WHEN** API vrátí stránku s platnou reprezentací Markdown
- **THEN** MCP klient obdrží její obsah jako Markdown a nikoli lokálně převedené HTML

#### Scenario: Markdown není dostupný
- **WHEN** API odmítne formát nebo jeho odpověď neobsahuje platný Markdown
- **THEN** klient obdrží chybu nedostupného či neplatného formátu a žádná náhradní HTML konverze neproběhne

### Requirement: Metadata stránky
Při úspěšném získání stránky MUST server vrátit její číselné ID, název, URL, číslo verze a čas poslední změny. Chybějící nebo neplatné povinné metadata MUST oznámit jako chybu, ne nahrazovat smyšlenou hodnotou.

#### Scenario: Metadata jsou dostupná
- **WHEN** API vrátí obsah a všechna požadovaná metadata
- **THEN** klient dostane Markdown a metadata odpovídající téže stránce a verzi

#### Scenario: Metadata chybí
- **WHEN** API nevrátí některé povinné metadata nebo vrátí neplatnou hodnotu
- **THEN** klient dostane srozumitelnou chybu označující chybějící či neplatné pole

### Requirement: Volitelné uložení Markdownu
Server MUST umožnit klientovi výslovně požádat o uložení získaného Markdownu na disk serveru. Bez požadavku na uložení MUST vrátit obsah a metadata bez zápisu souboru.

#### Scenario: Bez uložení
- **WHEN** klient požádá o stránku bez požadavku na uložení
- **THEN** server vrátí obsah a metadata a nevytvoří ani nezmění soubor

#### Scenario: Uložení úplného obsahu
- **WHEN** klient požádá o uložení a server získá úplný Markdown a požadovaná metadata
- **THEN** server uloží získaný Markdown a vrátí klientovi obsah, metadata a výsledek uložení

#### Scenario: Neúplný obsah
- **WHEN** získání obsahu nebo povinných metadat selže či je obsah neúplný
- **THEN** server neuloží neúplný export jako úspěšný výsledek a chybu oznámí klientovi

### Requirement: Cesta k cílovému souboru
Server MUST umožnit nastavit výchozí úplnou cestu k souboru v konfiguraci a klient MUST mít možnost ji pro uložení nahradit libovolnou úplnou cestou k souboru na disku serveru. Cesta klienta MUST mít přednost. Pokud potřebná cesta chybí nebo je neplatná, MUST server vrátit chybu.

#### Scenario: Výchozí cesta
- **WHEN** klient požádá o uložení bez vlastní cesty a výchozí cesta je platně nastavena
- **THEN** server použije nakonfigurovanou cestu

#### Scenario: Cesta klienta
- **WHEN** klient požádá o uložení a zadá platnou úplnou cestu k souboru
- **THEN** server použije zadanou cestu i tehdy, když je nastavena jiná výchozí cesta

#### Scenario: Chybějící nebo neúplná cesta
- **WHEN** klient požádá o uložení bez použitelné úplné cesty
- **THEN** server oznámí chybu a soubor nezapíše

### Requirement: Řízení přepisu existujícího souboru
Parametr `overwrite` MUST mít výchozí hodnotu `false`. Existující soubor MUST být přepsán jen při `overwrite=true`; při `false` MUST zůstat beze změny a server MUST vrátit chybu. Pokud soubor neexistuje, MUST být vytvořen. Odpověď MUST rozlišit vytvoření a přepsání.

#### Scenario: Přepsání existujícího souboru
- **GIVEN** cílový soubor existuje
- **WHEN** klient požádá o uložení s `overwrite=true`
- **THEN** server soubor přepíše a v odpovědi uvede, že byl přepsán

#### Scenario: Existující soubor bez povolení přepisu
- **GIVEN** cílový soubor existuje
- **WHEN** klient požádá o uložení s `overwrite=false` nebo parametr vynechá
- **THEN** server vrátí chybu a existující soubor nezmění

#### Scenario: Nový soubor
- **GIVEN** cílový soubor neexistuje
- **WHEN** klient požádá o uložení s libovolnou hodnotou `overwrite`
- **THEN** server vytvoří soubor a v odpovědi uvede, že byl vytvořen

### Requirement: Oznámení chyb uložení
Server MUST klientovi oznámit chyby zápisu, včetně nedostatečných oprávnění a nedostupné cílové cesty, a MUST nehlásit neúspěšné uložení jako úspěšné.

#### Scenario: Zápis selže
- **WHEN** server nemůže soubor vytvořit nebo přepsat
- **THEN** klient dostane srozumitelnou chybu uložení bez vyzrazení tajných hodnot

### Requirement: Limity a úplnost odpovědi
Server MUST omezit čas požadavku a velikost přijímané a vracené odpovědi. Při překročení limitu MUST klientovi výslovně oznámit chybu nebo zkrácení; neúplný obsah MUST neoznačit za úplný export.

#### Scenario: Překročení velikosti
- **WHEN** odpověď API nebo výsledný Markdown překročí nastavený limit
- **THEN** server oznámí překročení limitu nebo výslovně označí neúplný výstup

#### Scenario: Překročení času
- **WHEN** požadavek na Confluence nedokončí v nastaveném časovém limitu
- **THEN** server vrátí chybu časového limitu

### Requirement: Viditelné chyby a stav relace
Server MUST klientovi srozumitelně hlásit chyby připojení, autentizace, oprávnění, nenalezené stránky, omezení služby a chyby či neplatné odpovědi API. Chyba MUST nezpřístupnit tajné hodnoty ani obsah nesouvisející odpovědi.

#### Scenario: Relace vypršela
- **WHEN** přihlášená prohlížečová relace není dostupná nebo vypršela
- **THEN** klient dostane chybu s pokynem k opětovnému interaktivnímu přihlášení

#### Scenario: Confluence odmítne požadavek
- **WHEN** Confluence vrátí chybu oprávnění, nenalezenou stránku nebo omezení požadavků
- **THEN** klient dostane odpovídající kategorii chyby a dostupný HTTP stav bez citlivého těla odpovědi

### Requirement: Přístup přes přihlášenou relaci
Server MUST podporovat čtení prostřednictvím uživatelovy interaktivně přihlášené prohlížečové relace bez PAT nebo API tokenu. Vypršení relace MUST nevyvolat automatické obcházení autentizace ani omezení přístupu.

#### Scenario: Interaktivní přihlášení
- **WHEN** uživatel dokončí přihlášení v určeném prohlížeči a relace umožňuje volání API
- **THEN** server může číst stránky přístupné této relaci bez PAT či API tokenu

### Requirement: Ochrana MCP endpointu a citlivých dat
MCP endpoint MUST odmítat neautorizované klienty a být ve výchozím stavu dostupný pouze lokálně. Přístupové údaje, cookies, obsah stránek a autorizační hlavičky MUST nebýt zapisovány do logů, diagnostiky ani verzované konfigurace.

#### Scenario: Neautorizované volání
- **WHEN** se klient pokusí volat MCP bez platného lokálního přístupového oprávnění
- **THEN** server volání odmítne a obsah stránky neposkytne

#### Scenario: Diagnostika serveru
- **WHEN** server zpracuje úspěch nebo chybu
- **THEN** provozní logy ani diagnostika neobsahují cookies, přístupové údaje, autorizační hlavičky ani obsah stránky

### Requirement: Ověření bez skutečné reprezentativní stránky
Automatické ověření MUST používat umělé odpovědi a testovací data, nikoli reprezentativní skutečnou stránku Confluence. Výsledek MUST nezaměňovat úspěch simulace s potvrzením funkčnosti na cílové instanci.

#### Scenario: Testy simulovaného API
- **WHEN** proběhne automatické ověření úspěchu, limitů a chyb
- **THEN** používá umělá data a výsledek neprohlašuje podporu Markdownu na cílové instanci za ověřenou
