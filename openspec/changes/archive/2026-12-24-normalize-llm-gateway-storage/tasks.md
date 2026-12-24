# Tasks

## 1. Příprava lokální konfigurace a obou klíčů

- [x] 1.1 Na macOS znovu ověřit aktuální Podman připojení, existenci `llm-gateway_postgres_data`, zdrojového `llm-gateway_copilot-auth`, případného cíle a `litellm_postgres_data`; ověřit jejich použití výpisem mountů kontejnerů bez výpisu prostředí a zajistit zastavení zápisů před migrací.
- [x] 1.2 Zajistit čitelnou položku `ai/litellm/master-key` v `pass`; existující položku použít, chybějící naplnit současným klíčem z lokální konfigurace bez zobrazení hodnoty. Ověřit úspěšné čtení a neprázdný první řádek, s případným interaktivním odemknutím GPG uživatelem.
- [x] 1.3 Zjistit dosavadní účinnou hodnotu `LITELLM_SALT_KEY` podle priority `.env` souborů a zajistit položku `ai/litellm/salt-key` v `pass`; pokud chybí, uložit do ní přesně současnou hodnotu. Opětovným čtením a porovnáním v paměti ověřit shodu, bez výpisu hodnot a bez regenerace. Na zástupných datech ověřit, že neshoda, prázdná či neověřitelná hodnota zastaví migraci před odstraněním definic z `.env` a spuštěním stacku a nepřepíše existující položku.
- [x] 1.4 Po ověření obou položek v `pass` a shody salt key odstranit definice `LITELLM_MASTER_KEY` a `LITELLM_SALT_KEY` z místních `.env` souborů; porovnáním v paměti ověřit, že ostatní proměnné včetně databázové konfigurace zůstaly stejné a definice obou klíčů chybí. Výstupem kontroly bude jen výsledek, nikoli hodnoty secretů.
- [x] 1.5 Do `infrastructure/llm-gateway/LiteLLM-README.md` doplnit načtení obou klíčů z `pass` v zsh, podmínku zachování salt key, kontrolu selhání každého čtení a export do prostředí. Ověřit syntaxi příkladu pomocí `zsh -n`, skutečné načtení obou klíčů bez výpisu hodnot a na zástupném `pass` zastavení postupu před Compose při selhání či prázdném výsledku kteréhokoli čtení, i když shell obsahuje starší hodnotu.

## 2. Přenos Copilot autentizace

- [x] 2.1 Připravit dokumentovaný postup exportu/importu a porovnání manifestů archivů v `LiteLLM-README.md`, včetně větví pro existující cíl, chybějící zdroj a selhání kopírování. Na malých dočasných tar vzorcích ověřit, že porovnání akceptuje shodný obsah při jiném pořadí položek a odmítne změněný obsah nebo oprávnění.
- [x] 2.2 Exportovat `llm-gateway_copilot-auth` do privátního dočasného umístění mimo repozitář; při neexistujícím cíli vytvořit `llm-gateway_copilot_auth` a importovat data. Ověřit návratové kódy a existenci cíle; při existujícím cíli použít porovnání místo přepisování.
- [x] 2.3 Exportovat cíl a porovnat obsah, relativní cesty, typy položek, UID/GID, oprávnění a cíle odkazů podle designu. Ověřit shodu a dostupnost zdroje pro návrat; při neshodě zastavit migraci před spuštěním gateway a před odstraněním zdroje.

## 3. Kontrakt Compose a jeho ověření

- [x] 3.1 V `infrastructure/llm-gateway/compose.yaml` explicitně nastavit `llm-gateway_postgres_data` a `llm-gateway_copilot_auth` a doplnit povinné `environment.LITELLM_MASTER_KEY` a `environment.LITELLM_SALT_KEY` s interpolacemi `${LITELLM_MASTER_KEY:?LITELLM_MASTER_KEY is required}` a `${LITELLM_SALT_KEY:?LITELLM_SALT_KEY is required}`. Ověřit tichou validací `podman compose ... config --quiet` s oběma zástupnými klíči a kontrolou pouze názvů a cest mountů z vyhodnocené konfigurace.
- [x] 3.2 Samostatně pro každý klíč při platné druhé proměnné ověřit, že chybějící i prázdná hodnota zastaví vyhodnocení konfigurace; oba neprázdné klíče musí projít. V izolované dočasné kopii Compose a `.env` se zástupnými hodnotami ověřit přednost explicitního prostředí pro oba klíče před `env_file` a prioritu kořenového `.env` pro ostatní nastavení; reálné secrety nevypisovat.
- [x] 3.3 Vyhodnotit konfiguraci z kořene repozitáře i adresáře gateway a se dvěma různými názvy Compose projektu; porovnáním vybraných polí ověřit totožná skutečná jména volumes bez spuštění duplicitních stacků.
- [x] 3.4 Aktualizovat v `LiteLLM-README.md` cesty ke `compose.yaml` a `config.yaml`, stabilní projekt `llm-gateway`, pořadí načítání `.env` a rozdíl mezi migračním `up -d` a běžným `up -d --no-recreate`. Ověřit, že uvedené příkazy odkazují na existující soubory a projdou validací konfigurace.

## 4. Uplatnění a dokončení lokální migrace

- [x] 4.1 Spustit stack s oběma klíči z `pass` a povoleným znovuvytvořením změněného kontejneru; ověřit skutečné mounty `litellm` a `litellm-db`, shodu salt key předaného kontejneru s hodnotou ověřenou při migraci, odpověď `/health/readiness` a autentizovaný přístup k `/v1/models` bez inference. Hodnoty porovnat v paměti a vypsat jen výsledek; při selhání zachovat zdroj auth a popsat konkrétní blokující chybu.
- [x] 4.2 Po úspěšném ověření přenosu a spuštění odstranit nepřipojené `llm-gateway_copilot-auth` a samostatně nepoužívané `litellm_postgres_data`, vždy přesným názvem bez force/prune. Výpisem volumes ověřit jejich absenci a přítomnost obou cílových volumes i nesouvisejícího `litellm_copilot-auth`; nepřipojení ověřit bezprostředně před odstraněním.
- [x] 4.3 Doplnit do provozní dokumentace dokončení a obnovu přerušené migrace podle designu; proti skutečně provedeným krokům ověřit správné názvy a podmínky úklidu. Po úspěšném dokončení odstranit dočasné auth archivy a ověřit jejich absenci.
- [x] 4.4 Ověřit opakovaný dokumentovaný start `up -d --no-recreate`: identita kontejnerů a připojená volumes se nezmění, gateway zůstane dostupná a nevzniknou další úložiště. Do souhrnu implementace uvést výsledky ověření bez secretů.
