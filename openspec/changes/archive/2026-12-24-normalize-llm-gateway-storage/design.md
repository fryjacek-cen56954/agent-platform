# Design

## Context

Motivace je popsána v `proposal.md`. Aktuální `compose.yaml` spouští LiteLLM a Postgres, připojuje `config.yaml` read-only a načítá nejprve lokální `.env`, potom kořenový `.env`. LiteLLM dostává master key a salt key prostřednictvím proměnných `LITELLM_MASTER_KEY` a `LITELLM_SALT_KEY`.

Průzkum aktuálního Podman připojení potvrdil:

| Úloha | Pozorovaný stav | Cílový stav |
| --- | --- | --- |
| Databáze gateway | `llm-gateway_postgres_data` existuje | Znovu použít a explicitně pojmenovat |
| Původní databáze | `litellm_postgres_data` existuje | Odstranit na požadavek uživatele |
| Zdroj Copilot autentizace | `llm-gateway_copilot-auth` existuje | Přenést data a následně odstranit |
| Cíl Copilot autentizace | `llm-gateway_copilot_auth` neexistuje | Vytvořit ověřenou kopii zdroje |
| Jiná historická autentizace | `litellm_copilot-auth` existuje | Není zdrojem ani cílem této migrace |
| Auth jméno v Compose | `litellm-copilot-auth` neexistuje | Nahradit skutečným cílovým názvem |

Lokální `.env` gateway obsahuje definice master key, salt key i další proměnné; kořenový `.env` při průzkumu neobsahoval přiřazení. Hodnoty secretů nebyly pro návrh potřeba. Podman zde používá externí Docker Compose provider a CLI nabízí `volume export` a `volume import`.

## Goals / Non-Goals

**Goals:**
- Mít jedinou explicitní identitu pro každý persistentní mount gateway, i když se změní adresář spouštěče.
- Provést jednorázovou lokální migraci na macOS, která je kontrolovatelná a při přerušení nepřepíše neznámá data.
- Umožnit stejný kontrakt prostředí pro ruční spuštění a pro budoucí spuštění Compose z C# AppHostu.

**Non-Goals:**
- Zavádět AppHost, jeho bootstrap, health resources nebo dashboard.
- Přejmenovávat volumes ostatních služeb, měnit modely, image, síť nebo porty; přesun salt key mění jeho úložiště a způsob předání, nikoli jeho hodnotu.
- Automatizovat destruktivní jednorázovou migraci při každém startu gateway.

## Decisions

### 1. Explicitní Podman volumes, deklarované u služby

Zachovat pojmenovaná volumes spravovaná Podmanem uvnitř Linuxového VM. V Compose nastavit:

```yaml
volumes:
  copilot-auth:
    name: llm-gateway_copilot_auth
  postgres_data:
    name: llm-gateway_postgres_data
```

Logické klíče `copilot-auth` a `postgres_data` mohou zůstat stejné; důležitá jsou skutečná jména z `name`. Databázi nepřejmenovávat ani nekopírovat. Pro tuto již existující gateway mají potvrzené názvy přednost před obecnou konvencí diskutovanou pro budoucí služby.

Alternativy: automatický Compose prefix by zachoval závislost na názvu projektu; bind mount databáze do repozitáře by přesunul runtime data do sdíleného macOS filesystemu. Ani jedno neřeší požadovanou stabilní identitu tak přímo.

### 2. Migrace auth volume exportem a importem

Použít `podman volume export --output <archiv> llm-gateway_copilot-auth`, vytvořit prázdný cíl a importovat archiv pomocí `podman volume import llm-gateway_copilot_auth <archiv>`. Jde o přenos obsahu, nikoli přejmenování objektu Podmanu.

Export/import provádět při zastavených zápisech do obou volumes. Dočasné archivy ukládat mimo repozitář do privátního adresáře s oprávněním `0700` a soubory `0600`. Archivy obsahují autentizační data a nesmějí být vypisovány do logu.

Po importu exportovat i cíl. Porovnat normalizované manifesty archivů: relativní cesty včetně kořene, typ položky, hash obsahu běžného souboru, numerické UID/GID, oprávnění a cíl symbolického či pevného odkazu. Pořadí položek a technické hlavičky taru nejsou důkazem rozdílného obsahu; porovnání pouhých hashů celých tar souborů proto nestačí. Manifesty zpracovat lokálně, například standardní knihovnou Pythonu, a vypsat jen výsledek kontroly.

Pokud již cíl existuje, neimportovat do něj naslepo: import slučuje obsah a přepisuje stejnojmenné položky. Při shodě manifestů lze dokončit úklid, při rozdílu operaci zastavit. Jestliže zdroj chybí a cíl existuje, zaznamenat stav jako možnou již provedenou migraci a ověřit cílové mounty; nevytvářet zpětně prázdný zdroj a netvrdit dodatečně ověřenou shodu. Pokud chybí oba, migraci nelze prohlásit za úspěšnou.

Alternativa pomocného kontejneru s oběma mounty by přidala image a další běhovou závislost. Export/import poskytuje přímo dostupná CLI rozhraní a nezávislé ověření výsledku.

### 3. Pass načítá zsh, Compose dostává obě proměnné

Dokumentovaný start ze zsh načte první řádek každé z položek `ai/litellm/master-key` a `ai/litellm/salt-key` a exportuje oba klíče:

```zsh
export LITELLM_MASTER_KEY="$(pass show ai/litellm/master-key | head -n1)"
export LITELLM_SALT_KEY="$(pass show ai/litellm/salt-key | head -n1)"
```

Před exportem v konečném spouštěcím příkladu samostatně ověřit úspěch obou čtení z `pass` a neprázdnost obou hodnot; samotný návratový kód `export` chybu příkazové substituce neověřuje. Selhání kteréhokoli čtení zastaví spouštěcí postup před voláním Compose. Nezapínat výpis shellových příkazů s expandovanými hodnotami.

Compose doplnit o:

```yaml
services:
  litellm:
    environment:
      LITELLM_MASTER_KEY: "${LITELLM_MASTER_KEY:?LITELLM_MASTER_KEY is required}"
      LITELLM_SALT_KEY: "${LITELLM_SALT_KEY:?LITELLM_SALT_KEY is required}"
```

Před odstraněním definic z `.env` zajistit, že obě položky v `pass` existují a lze je načíst. Existující master key v `pass` nepřepisovat; pokud položka chybí, uložit do ní současný master key bez zobrazení hodnoty a bez generování nového klíče. GPG může vyžadovat interaktivní odemknutí uživatelem.

U salt key nejprve zjistit účinnou hodnotu před migrací se stejnou prioritou jako v dosavadním Compose: kořenový `.env` má přednost před `.env` gateway. Chybějící položku `ai/litellm/salt-key` naplnit přesně touto hodnotou a znovu ji načíst. U nové i existující položky porovnat první řádek s účinnou hodnotou v paměti a vypsat pouze výsledek shody. Při rozdílu, prázdné hodnotě nebo nemožnosti ověřit výchozí hodnotu migraci zastavit před odstraněním definic z `.env` a spuštěním stacku; žádnou z hodnot automaticky nepřepisovat a negenerovat nový salt key. Tento přesun musí zachovat schopnost dešifrovat existující credentials v databázi.

Po ověření obou položek a shody salt key odstranit definice `LITELLM_MASTER_KEY` a `LITELLM_SALT_KEY` z obou místních `.env` souborů, pokud je obsahují. To je součást migrace kontraktu: Compose může `.env` využívat i pro interpolaci `${...}`, takže samotné přidání `environment` nenahrazuje odstranění starých zdrojů klíčů. Zachovat `env_file` pro ostatní proměnné ve stávajícím pořadí.

Alternativy: spouštění `pass` v kontejneru by vyžadovalo přístup ke GPG; zápis plaintext klíčů zpět do `.env` by odporoval zvolenému zdroji pravdy. Načtení v shellu je použitelné i před budoucím spuštěním AppHostu, jehož podproces Compose prostředí zdědí.

### 4. Jednorázová migrace oddělená od běžného startu

Postup bude v `infrastructure/llm-gateway/LiteLLM-README.md`, včetně správných cest `compose.yaml` a `config.yaml`. Běžný start používá stabilní Compose projekt `llm-gateway` a `up -d --no-recreate`.

Pro jednorázové uplatnění změněného mountu nebo prostředí je potřeba `up -d` s povoleným znovuvytvořením dotčeného kontejneru. `--no-recreate` by běžící kontejner ponechalo se starou konfigurací. Odstranění starého auth volume následuje až po ověření přenosu a odpojení případných starých kontejnerů; nepoužívat `down -v`, `volume prune` ani nucené mazání.

## Risks / Trade-offs

- Záměna podobných názvů může odstranit jiné úložiště → používat výhradně přesná jména z tabulky a před operací ověřit aktuální připojení a mounty kontejnerů.
- Import do existujícího cíle může přepsat data → před importem vyžadovat nově vytvořený prázdný cíl; existující cíl jen porovnat.
- Vlastníci nebo oprávnění mohou ovlivnit použití Copilot tokenů → ověřit metadata archivů před odstraněním zdroje a následně skutečný mount gateway.
- GPG není v neinteraktivním kontextu odemčené → načíst oba klíče v uživatelském zsh před spuštěním Compose; případné odemknutí provede uživatel.
- Změna salt key by znemožnila dešifrování existujících credentials → před odstraněním jeho definice z `.env` ověřit přesnou shodu hodnoty v `pass` s dosavadní účinnou hodnotou a při konfliktu migraci zastavit.
- `config` či `inspect` mohou zobrazit celé prostředí → pro validaci používat tichý režim a z diagnostiky vybírat jen názvy mountů a výsledky kontrol, nikoli resolved secrety.
- Odstranění `litellm_postgres_data` je nevratný požadovaný úklid → provést až po ověření, že konfigurace používá existující `llm-gateway_postgres_data`; neprezentovat jej jako vratné přejmenování.

## Migration Plan

1. Znovu ověřit přesné názvy volumes a jejich uživatele v aktuálním Podman připojení. Databázové cílové volume musí již existovat; jeho absenci neřešit vytvořením prázdné náhrady. Případné zapisující kontejnery před migrací zastavit.
2. Připravit obě položky v `pass`, ověřit jejich načtení a shodu salt key s dosavadní účinnou hodnotou. Teprve poté odstranit definice obou klíčů z místních `.env` souborů. Hodnoty ostatních nastavení zachovat.
3. Exportovat zdroj auth, vytvořit cíl, importovat a ověřit shodu manifestů. Při chybě ponechat zdroj a operaci zastavit.
4. Upravit Compose a provozní dokumentaci. Ověřit vyhodnocení konfigurace s oběma neprázdnými klíči a samostatně odmítnutí chybějícího i prázdného master key a salt key při platné druhé proměnné. Při izolovaných kontrolách použít zástupné klíče a nevypisovat reálné prostředí.
5. Spustit stack s oběma klíči z `pass`, pro migrační běh povolit znovuvytvoření změněného kontejneru. Ověřit jména a cíle mountů, shodu salt key předaného kontejneru s hodnotou ověřenou při migraci a dostupnost gateway přes `/health/readiness`; autentizaci ověřit přes `/v1/models`, bez inference modelů. Porovnání hodnot provést v paměti a vypsat jen jeho výsledek. U image `v1.108.15-lts` ověřit konkrétní odezvu readiness místo předpokladu podle jiné verze.
6. Po úspěšné kontrole a odpojení původního auth volume odstranit `llm-gateway_copilot-auth`. Odstranit nepoužívané `litellm_postgres_data`. Každé odstranění provést samostatným příkazem s přesným názvem.
7. Ověřit finální seznam volumes a mounty. Odstranit dočasné archivy po dokončení ověřené migrace; při přerušení sdělit jejich chráněné umístění pro pokračování.

Při chybě před odstraněním zdroje lze přesměrovat auth mount zpět na `llm-gateway_copilot-auth` a kontejner znovu vytvořit; použít skutečný původní zdroj, nikoli neexistující název ze starého Compose. Po odstranění zdroje je do ukončení migrace k dispozici ověřený archiv. Smazané staré databázové volume nelze tímto postupem obnovit. Oba klíče i při návratu mountu zůstávají předávány z `pass`, salt key s ověřenou původní hodnotou.
