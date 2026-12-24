# llm-gateway-aspire-resource Specification

## Purpose

Definuje, jak Aspire AppHosty používají externí Compose stack `llm-gateway`, který provozuje LiteLLM jako API server, ověřují jeho připravenost a bezpečně předávají LiteLLM endpoint a modelový klíč závislým službám.

## Requirements

### Requirement: Externí vlastnictví llm-gateway stacku
Aspire AppHost MUST reprezentovat Compose stack `llm-gateway` jako externí resource a MUST nepřebírat jeho spouštění ani zastavování; OpenAI-kompatibilní API poskytuje LiteLLM uvnitř stacku.

#### Scenario: AppHost registruje již spravovanou gateway
- **WHEN** AppHost vytvoří resource pro `llm-gateway`
- **THEN** resource odkazuje na externí endpoint LiteLLM provozované stackem
- **AND** AppHost nevytvoří ani nezastaví Compose stack, LiteLLM ani její databázový kontejner

### Requirement: Autorizovaná kontrola připravenosti
Resource MUST přes `llm-gateway` ověřit LiteLLM endpoint `/health/readiness` pomocí `LITELLM_MASTER_KEY` a označit službu připravenou pouze při úspěšné HTTP odpovědi a zdravém stavu LiteLLM i její databáze.

#### Scenario: Gateway a databáze jsou připravené
- **GIVEN** AppHost má neprázdný master key a LiteLLM za `llm-gateway` vrátí úspěšný readiness stav
- **WHEN** resource provede kontrolu připravenosti
- **THEN** resource je v Aspire zobrazen jako připravený

#### Scenario: Chybí klíč nebo gateway není připravená
- **GIVEN** master key chybí, readiness požadavek selže nebo odpověď hlásí nezdravou gateway či databázi
- **WHEN** resource provede kontrolu připravenosti
- **THEN** resource zůstane nezdravý nebo čekající a zobrazí diagnostický stav bez vypsání klíče

### Requirement: Čekání závislých služeb
Služba deklarující závislost na LiteLLM MUST zůstat ve stavu čekání a nesmí se spustit, dokud resource gateway není připravený.

#### Scenario: Gateway není připravená při startu
- **GIVEN** aplikace závisí na LiteLLM a readiness kontrola gateway selhává
- **WHEN** AppHost spouští závislou službu
- **THEN** služba zůstane čekat a její start neproběhne
- **AND** AppHost zůstane běžet, aby stav gateway zůstal viditelný v dashboardu

#### Scenario: Gateway se stane připravenou
- **GIVEN** závislá služba čeká na LiteLLM
- **WHEN** readiness kontrola gateway uspěje
- **THEN** Aspire může pokračovat ve startu závislé služby

### Requirement: Předání společného LiteLLM API endpointu
Resource MUST předat hostiteli i závislým službám Aspire jednu společnou konfigurovatelnou base URL OpenAI-kompatibilního API, které poskytuje LiteLLM za `llm-gateway`.

#### Scenario: Hostitel a služby Aspire používají společnou gateway
- **GIVEN** endpoint LiteLLM za `llm-gateway` je dostupný hostiteli i službám Aspire
- **WHEN** hostitel nebo služba obdrží referenci na gateway
- **THEN** použije stejnou nakonfigurovanou base URL LiteLLM API včetně cesty `/v1`

#### Scenario: Společná base URL je nedostupná
- **GIVEN** nakonfigurovaná base URL není dosažitelná z hostitele nebo služby Aspire
- **WHEN** proběhne readiness kontrola nebo test konektivity služby
- **THEN** selhání je zobrazeno jako problém dostupnosti sdílené gateway
- **AND** konfigurace nevytvoří další instanci LiteLLM ani adresu specifickou pro danou službu

### Requirement: Oddělení master a modelového klíče
AppHost MUST používat `LITELLM_MASTER_KEY` pouze pro administrativní readiness kontrolu a MUST předat inference klientům virtual key typu `llm_api` pod názvem `LLM_GATEWAY_ALL_MODELS_KEY`.

#### Scenario: Služba referencuje LiteLLM
- **GIVEN** virtual key je předán procesu AppHostu a služba deklaruje referenci na gateway
- **WHEN** Aspire připraví konfiguraci služby
- **THEN** služba obdrží modelový virtual key a endpoint gateway
- **AND** nedostane `LITELLM_MASTER_KEY`

#### Scenario: Služba gateway nereferencuje
- **GIVEN** služba nedeklaruje závislost na LiteLLM
- **WHEN** Aspire připraví její konfiguraci
- **THEN** služba nedostane modelový virtual key ani endpoint gateway

### Requirement: Virtual key bez modelového allowlistu
Modelový virtual key MUST být určen pro inference API a MUST umožnit volání všech modelů dostupných v LiteLLM bez výčtu aliasů; AppHost MUST klíč při startu sám nevytvářet.

#### Scenario: Volání libovolného dostupného modelu
- **GIVEN** model je nakonfigurován v LiteLLM a nejsou uplatněna další omezení přístupu
- **WHEN** služba zavolá model přes gateway pomocí virtual key
- **THEN** požadavek není odmítnut kvůli modelovému allowlistu klíče

#### Scenario: Klíč nemá administrativní oprávnění
- **GIVEN** služba používá modelový virtual key
- **WHEN** se pokusí použít administrativní API LiteLLM
- **THEN** požadavek není autorizován jako administrativní operace

### Requirement: Ochrana tajných hodnot
AppHost a závislé služby MUST načítat klíče z runtime konfigurace, MUST je nevkládat do verzovaných souborů a MUST zabránit jejich výpisu do logů nebo diagnostiky.

#### Scenario: Spuštění s runtime klíči
- **GIVEN** klíče byly načteny z `pass` do prostředí procesu
- **WHEN** AppHost provádí readiness kontrolu nebo připravuje závislou službu
- **THEN** použije příslušný klíč bez uložení jeho hodnoty do verzované konfigurace
- **AND** výstup AppHostu ani Aspire Dashboardu hodnotu klíče nezobrazí

#### Scenario: Chybějící virtual key
- **GIVEN** modelový virtual key není dostupný v runtime konfiguraci
- **WHEN** AppHost připravuje službu závislou na LiteLLM
- **THEN** oznámí chybějící konfiguraci bez vypsání tajných hodnot a službu nespustí
