# llm-gateway-runtime Specification

## Purpose

Zajistit jednoznačnou identitu perzistentních úložišť lokální LLM gateway a opakovatelné předávání její konfigurace při spuštění přes Podman Compose na macOS.

## Requirements

### Requirement: Stabilní názvy perzistentních úložišť

Gateway MUST používat auth volume `llm-gateway_copilot_auth` v `/app/github-copilot-tokens` a databázová služba MUST používat volume `llm-gateway_postgres_data` v `/var/lib/postgresql/data`. Jejich názvy MUST být explicitní a nezávislé na pracovním adresáři a názvu Compose projektu.

#### Scenario: Použití existujících úložišť
- **GIVEN** cílová volumes existují a obsahují data
- **WHEN** je gateway spuštěna podporovaným Compose příkazem
- **THEN** služby připojí přesně tato volumes do uvedených cest
- **AND** konfigurace nevytvoří alternativní prázdná volumes s odvozenými názvy

#### Scenario: Vyhodnocení Compose z jiného adresáře
- **WHEN** je stejný Compose soubor vyhodnocen z jiného pracovního adresáře nebo s jiným názvem projektu
- **THEN** výsledná konfigurace odkazuje na stejná dvě explicitně pojmenovaná volumes

### Requirement: Bezeztrátová migrace Copilot autentizace

Migrace MUST přenést data z `llm-gateway_copilot-auth` do `llm-gateway_copilot_auth` se zachováním obsahu, relativních cest, typů položek, oprávnění, vlastníků a cílů odkazů. Zdrojové volume MUST být odstraněno až po úspěšném ověření shody. Migrace MUST odmítnout kopírování za souběžného zápisu a nesmí přepsat odlišná data existujícího cíle.

#### Scenario: Úspěšná migrace
- **GIVEN** zdroj existuje, cíl neexistuje a ke zdroji nezapisuje žádný kontejner
- **WHEN** je provedena migrace
- **THEN** cílové volume obsahuje ověřenou kopii dat a požadovaných metadat zdroje
- **AND** původní `llm-gateway_copilot-auth` je následně odstraněno

#### Scenario: Neúspěšný přenos nebo ověření
- **WHEN** kopírování selže nebo se obsah či požadovaná metadata neshodují
- **THEN** migrace ohlásí chybu a zdrojové volume zůstane zachováno
- **AND** gateway není spuštěna nad neověřenou kopií

#### Scenario: Kolize s existujícím cílem
- **GIVEN** zdroj i cíl existují a jejich obsah se liší
- **WHEN** je migrace vyvolána znovu
- **THEN** ohlásí konflikt bez přepsání cíle a bez odstranění zdroje

#### Scenario: Dokončení přerušené migrace
- **GIVEN** zdroj i cíl existují, nejsou používány a jejich obsah i požadovaná metadata se shodují
- **WHEN** je migrace vyvolána znovu
- **THEN** již ověřený cíl může být použit a zdroj odstraněn bez dalšího přepisování dat

#### Scenario: Zdroj je právě používán
- **WHEN** je při přípravě migrace zjištěn běžící kontejner používající zdroj nebo cíl
- **THEN** migrace vyžaduje jeho zastavení před přenosem a ověřením dat
- **AND** neprovádí vynucené odstranění volume ani kontejneru

### Requirement: Přesně vymezené odstranění starého databázového volume

Jednorázový úklid MUST odstranit pouze určené staré databázové volume `litellm_postgres_data`, pokud není používáno. MUST zachovat databázové volume `llm-gateway_postgres_data`, samostatné auth volume `litellm_copilot-auth` a ostatní nesouvisející úložiště.

#### Scenario: Odstranění určeného starého úložiště
- **GIVEN** `litellm_postgres_data` existuje a není připojeno ke kontejneru
- **WHEN** je proveden úklid
- **THEN** toto volume přestane existovat
- **AND** ostatní volumes nejsou tímto úklidem odstraněna ani změněna

#### Scenario: Volume již bylo odstraněno nebo je používáno
- **WHEN** je úklid opakován a určené volume chybí nebo je připojeno ke kontejneru
- **THEN** chybějící volume je považováno za již odstraněné
- **AND** připojené volume vyvolá konkrétní chybu bez vynuceného odstranění

### Requirement: Master key z prostředí naplněného z pass

Podporovaný postup spuštění MUST získat první řádek položky `ai/litellm/master-key` z `pass` a exportovat jej jako `LITELLM_MASTER_KEY`. Gateway MUST dostat tuto proměnnou explicitně přes Compose `environment`. Lokální `.env` soubory po migraci MUST neobsahovat definici master key a postup MUST nevypisovat jeho hodnotu.

#### Scenario: Předání master key do gateway
- **GIVEN** položka v `pass` obsahuje neprázdný master key a salt key je platně připraven
- **WHEN** uživatel spustí gateway dokumentovaným postupem ze zsh
- **THEN** prostředí kontejneru obsahuje hodnotu prvního řádku položky pod názvem `LITELLM_MASTER_KEY`
- **AND** hodnota se neobjeví ve verzované konfiguraci ani ve výstupu spouštěcího postupu

#### Scenario: Chybějící nebo prázdný master key
- **GIVEN** migrace konfigurace odstranila oba klíče z lokálních `.env` souborů a `LITELLM_SALT_KEY` je platně nastavena
- **WHEN** je Compose vyvolán bez neprázdné proměnné `LITELLM_MASTER_KEY`
- **THEN** vyhodnocení konfigurace skončí s chybou pojmenovávající chybějící proměnnou před spuštěním služeb

#### Scenario: Přednost explicitního master key
- **GIVEN** exportovaná proměnná obsahuje master key z `pass`, salt key je platně připraven a ve službou načítaném `env_file` zůstala starší hodnota master key
- **WHEN** Compose připraví prostředí gateway
- **THEN** použije explicitně předanou hodnotu z prostředí procesu

### Requirement: Salt key z prostředí naplněného z pass

Podporovaný postup spuštění MUST získat první řádek položky `ai/litellm/salt-key` z `pass` a exportovat jej jako `LITELLM_SALT_KEY`. Gateway MUST dostat tuto proměnnou explicitně přes Compose `environment`. Lokální `.env` soubory po migraci MUST neobsahovat definici salt key a postup MUST nevypisovat jeho hodnotu.

#### Scenario: Předání salt key do gateway
- **GIVEN** položka `ai/litellm/salt-key` obsahuje ověřený neprázdný salt key a master key je platně připraven
- **WHEN** uživatel spustí gateway dokumentovaným postupem ze zsh
- **THEN** prostředí kontejneru obsahuje hodnotu prvního řádku položky pod názvem `LITELLM_SALT_KEY`
- **AND** hodnota se neobjeví ve verzované konfiguraci ani ve výstupu spouštěcího postupu

#### Scenario: Chybějící nebo prázdný salt key
- **GIVEN** migrace konfigurace odstranila oba klíče z lokálních `.env` souborů a `LITELLM_MASTER_KEY` je platně nastavena
- **WHEN** je Compose vyvolán bez neprázdné proměnné `LITELLM_SALT_KEY`
- **THEN** vyhodnocení konfigurace skončí s chybou pojmenovávající chybějící proměnnou před spuštěním služeb

#### Scenario: Selhání načtení salt key z pass
- **GIVEN** master key lze načíst, ale čtení položky `ai/litellm/salt-key` selže nebo vrátí prázdný první řádek
- **WHEN** uživatel provede dokumentovaný postup spuštění
- **THEN** postup skončí s konkrétní chybou před voláním Compose
- **AND** nepoužije náhradní vygenerovanou hodnotu ani starou hodnotu z prostředí shellu

#### Scenario: Přednost explicitního salt key
- **GIVEN** exportovaná proměnná obsahuje ověřený salt key z `pass`, master key je platně připraven a ve službou načítaném `env_file` zůstala starší hodnota salt key
- **WHEN** Compose připraví prostředí gateway
- **THEN** použije explicitně předanou hodnotu salt key z prostředí procesu

### Requirement: Zachování hodnoty salt key při přesunu

Migrace MUST přenést současnou účinnou hodnotu `LITELLM_SALT_KEY` do `ai/litellm/salt-key` bez regenerace. Před odstraněním definic klíčů z `.env` MUST ověřit přesnou shodu prvního řádku položky s dosavadní hodnotou. Při neshodě, prázdné hodnotě nebo nemožnosti ověřit výchozí hodnotu MUST migraci zastavit před odstraněním definic a spuštěním stacku, bez automatického přepsání hodnot.

#### Scenario: Vytvoření chybějící položky se současnou hodnotou
- **GIVEN** dosavadní účinný salt key je znám a položka `ai/litellm/salt-key` dosud neexistuje
- **WHEN** je připravována migrace klíčů
- **THEN** je do nové položky uložen přesně současný salt key a jeho opětovné načtení ověří shodu
- **AND** teprve po ověření obou klíčů lze odstranit jejich definice z `.env`

#### Scenario: Existující shodná položka
- **GIVEN** první řádek existující položky `ai/litellm/salt-key` odpovídá dosavadní účinné hodnotě
- **WHEN** je ověřován přesun salt key
- **THEN** migrace použije existující položku a zaznamená pouze výsledek shody

#### Scenario: Konfliktní nebo neověřitelná hodnota
- **GIVEN** položka v `pass` obsahuje jiný salt key, prázdnou hodnotu nebo není možné ověřit dosavadní účinnou hodnotu
- **WHEN** je ověřován přesun salt key
- **THEN** migrace ohlásí konkrétní problém bez výpisu hodnot a bez přepsání položky v `pass`
- **AND** definice klíčů zůstanou v `.env` a stack není migračním postupem spuštěn

### Requirement: Načítání ostatní konfigurace z env souborů

Gateway MUST nadále načítat nastavení kromě master key a salt key z `infrastructure/llm-gateway/.env` a poté z kořenového `.env`. Při kolizi těchto souborů MUST mít přednost kořenový soubor. Migrace MUST zachovat databázovou konfiguraci a hodnoty ostatních nastavení.

#### Scenario: Zachování konfigurace a její priority
- **GIVEN** oba `.env` soubory existují a obsahují konfiguraci kromě master key a salt key
- **WHEN** je vyhodnocena konfigurace gateway
- **THEN** proměnné z obou souborů jsou předány kontejneru a při kolizi rozhoduje kořenový soubor
- **AND** migrace sama nemění připojení k databázi ani ostatní nastavení z těchto souborů
