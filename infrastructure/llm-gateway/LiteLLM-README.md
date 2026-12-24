# LiteLLM pro vývoj AI

LiteLLM a jeho Postgres běží přes Podman Compose na macOS. Gateway i UI jsou
dostupné na `http://localhost:4100`, OpenAI kompatibilní API na
`http://localhost:4100/v1`. Definice stacku je v `compose.yaml`, nastavení modelů
v `config.yaml`.

## Konfigurace a klíče

Předpoklady: běžící Podman machine, Compose provider, zsh a funkční `pass`/GPG.
LiteLLM se k samostatně provozovanému Langfuse připojuje přes existující síť
`agent-platform-shared`.

| Proměnná | Položka v `pass` |
| --- | --- |
| `LITELLM_MASTER_KEY` | `ai/litellm/master-key` |
| `LITELLM_SALT_KEY` | `ai/litellm/salt-key` |

Pro každý klíč se používá první řádek položky. Při prvním přesunu ulož do `pass`
současné hodnoty; chybějící položku lze zadat interaktivně pomocí
`pass insert ai/litellm/master-key` nebo `pass insert ai/litellm/salt-key`.
**Salt key musí přesně odpovídat hodnotě používané dosavadní databází.**
Negeneruj nový salt key: jeho změna znemožní dešifrování uložených credentials.

Před odstraněním definic klíčů z `.env` ověř čitelnost obou položek a přesnou
shodu salt key s dosavadní účinnou hodnotou. Pokud se existující položka v `pass`
liší, je prázdná nebo původní hodnotu nelze ověřit, migraci zastav před úpravou
`.env` a spuštěním stacku. Hodnoty při porovnání nevypisuj.

Ostatní nastavení Compose načítá z:

1. `infrastructure/llm-gateway/.env`
2. kořenového `.env` (má přednost při kolizi)

Oba soubory musí existovat; mohou být prázdné. Po migraci v nich nejsou definice
`LITELLM_MASTER_KEY` ani `LITELLM_SALT_KEY`. Compose dostává oba klíče explicitně
z prostředí a chybějící či prázdnou hodnotu odmítne. Ostatní konfigurace,
například `DATABASE_URL`, zůstává v `.env`.

## Spuštění ze zsh

Funkce `gateway_compose` je v tomto vývojovém prostředí definována v
`~/.zshrc` a je dostupná v nových interaktivních zsh shellech. Zjistí kořen
repozitáře z aktuálního adresáře, takže ji lze volat odkudkoli uvnitř repozitáře.
V novém prostředí zkopíruj následující definici do `~/.zshrc`:

```zsh
get_env_variable() {
    emulate -L zsh
    unsetopt xtrace

    if (( $# != 2 )); then
        print -u2 -- 'Použití: get_env_variable NAZEV_PROMENNE cesta/v/pass'
        return 2
    fi

    local variable_name="$1" pass_path="$2" pass_entry value='' valid_name_re='^[A-Za-z_][A-Za-z0-9_]*$'
    if [[ ! "$variable_name" =~ $valid_name_re ]]; then
        print -u2 -- "Neplatný název proměnné: $variable_name"
        return 2
    fi

    if (( ${+parameters[$variable_name]} )); then
        value="${(P)variable_name}"
    fi

    if [[ -z "$value" ]]; then
        if ! pass_entry="$(pass show "$pass_path")"; then
            print -u2 -- "Nelze načíst $pass_path z pass."
            return 1
        fi
        value="${pass_entry%%$'\n'*}"
    fi

    if [[ -z "$value" ]]; then
        print -u2 -- "$variable_name je prázdný."
        return 1
    fi

    print -r -- "$value"
}

gateway_compose() {
    emulate -L zsh
    unsetopt xtrace
    local root
    local -x LITELLM_MASTER_KEY='' LITELLM_SALT_KEY=''

    root="$(git rev-parse --show-toplevel)" || return 1
    if ! LITELLM_MASTER_KEY="$(get_env_variable LITELLM_MASTER_KEY ai/litellm/master-key)"; then
        return 1
    fi
    if ! LITELLM_SALT_KEY="$(get_env_variable LITELLM_SALT_KEY ai/litellm/salt-key)"; then
        return 1
    fi

    podman compose -p llm-gateway \
        -f "$root/infrastructure/llm-gateway/compose.yaml" "$@"
}
```

`get_env_variable` vrátí neprázdnou hodnotu proměnné z prostředí; jinak načte první
řádek z odpovídající položky v `pass`. Chyba načtení nebo prázdná hodnota skončí
s chybovým kódem. `gateway_compose` drží oba klíče jako lokální exportované
proměnné pouze po dobu volání; hodnoty se nevypisují a při chybě se nepoužijí
staré hodnoty ze shellu.

```zsh
# Ověření konfigurace bez výpisu resolved prostředí a secretů:
gateway_compose config --quiet

# Běžný start existující konfigurace:
gateway_compose up -d --no-recreate
```

Po změně mountů nebo prostředí při migraci použij `gateway_compose up -d`,
které umožní znovuvytvoření změněného kontejneru. `--no-recreate` již běžící
kontejner na novou konfiguraci nepřevede.

## Perzistentní úložiště

Data jsou v pojmenovaných Podman volumes uvnitř Linuxového VM, konfigurace je
v repozitáři. Compose deklaruje skutečná jména explicitně:

| Obsah | Volume | Mount v kontejneru |
| --- | --- | --- |
| Databáze | `llm-gateway_postgres_data` | `/var/lib/postgresql/data` |
| Copilot autentizace | `llm-gateway_copilot_auth` | `/app/github-copilot-tokens` |

### Jednorázová migrace Copilot auth volume

Zdroj je přesně `llm-gateway_copilot-auth`, cíl `llm-gateway_copilot_auth`.
Jde o kopii a ověřené odstranění zdroje, nikoli přejmenování příkazem Podmanu.
Samostatné `litellm_copilot-auth` není zdrojem této migrace.

1. Ověř aktuální připojení pomocí `podman system connection list` a existenci
   databáze pomocí `podman volume inspect llm-gateway_postgres_data --format '{{.Name}}'`.
   Chybějící databázi nenahrazuj prázdným volume.
2. Pomocí `podman ps -a --filter volume=<jméno> --format '{{.Names}} {{.Status}}'`
   ověř použití zdroje i cíle. Případné zapisující kontejnery zastav před exportem
   a po dobu přenosu je nespouštěj.
3. Pokud zdroj chybí a cíl existuje, může jít o již provedenou migraci: ověř
   mounty a dostupnost gateway; shodu se zaniklým zdrojem nelze zpětně potvrdit.
   Pokud chybí oba, zastav postup. Nevytvářej prázdný náhradní zdroj.
4. Při existujícím cíli jej pouze exportuj a porovnej. `volume import` slučuje
   obsah a přepisuje soubory, proto patří jen do nově vytvořeného prázdného cíle.

Při existujícím zdroji připrav chráněný dočasný adresář mimo repozitář:

```zsh
umask 077
export MIGRATION_DIR="$(mktemp -d "${TMPDIR:?}/llm-gateway-migration.XXXXXX")"
```

Následující blok při chybě skončí a zdroj ponechá. Adresář `MIGRATION_DIR`
si uchovej až do dokončení migrace; archivy obsahují autentizační data.

```zsh
(
    set -eu
    umask 077
    : "${MIGRATION_DIR:?Nejprve vytvoř migrační adresář.}"
    source_volume=llm-gateway_copilot-auth
    target_volume=llm-gateway_copilot_auth
    podman volume exists "$source_volume"
    for volume in "$source_volume" "$target_volume"; do
        running="$(podman ps -q --filter "volume=$volume")"
        if [[ -n "$running" ]]; then
            print -u2 -- "Zastav zápisy do $volume před migrací."
            exit 1
        fi
    done
    podman volume export --output "$MIGRATION_DIR/source.tar" "$source_volume"
    if podman volume exists "$target_volume"; then
        print -- 'Cíl již existuje; bude pouze porovnán.'
    else
        result=$?
        [[ "$result" == 1 ]] || exit "$result"
        podman volume create \
            --label com.docker.compose.project=llm-gateway \
            --label com.docker.compose.volume=copilot-auth "$target_volume"
        podman volume import "$target_volume" "$MIGRATION_DIR/source.tar"
    fi
    podman volume export --output "$MIGRATION_DIR/target.tar" "$target_volume"
)
```

Ověř oba archivy pomocí Pythonu 3. Porovnává se obsah souborů, relativní cesty
včetně kořene, typy položek, numeričtí vlastníci, oprávnění a cíle odkazů.
Pořadí položek a technické hlavičky taru nejsou součástí porovnání:

```python
import hashlib
import posixpath
import sys
import tarfile


def manifest(path):
    result = {}
    with tarfile.open(path, "r:*") as archive:
        for member in archive.getmembers():
            name = posixpath.normpath(member.name)
            if name.startswith("/") or name == ".." or name.startswith("../"):
                raise ValueError("Neplatná relativní cesta v archivu.")
            if name in result:
                raise ValueError("Duplicitní cesta v archivu.")
            digest = None
            if member.isfile():
                hasher = hashlib.sha256()
                with archive.extractfile(member) as stream:
                    for chunk in iter(lambda: stream.read(1024 * 1024), b""):
                        hasher.update(chunk)
                digest = hasher.hexdigest()
            link = member.linkname
            if member.islnk():
                link = posixpath.normpath(link)
            result[name] = (
                member.type, member.mode, member.uid, member.gid, link, digest
            )
    return result


if __name__ == "__main__":
    if len(sys.argv) != 3:
        raise SystemExit("Použití: compare-volumes.py source.tar target.tar")
    if manifest(sys.argv[1]) != manifest(sys.argv[2]):
        raise SystemExit("NESHODA: ponech zdroj, nepřepisuj cíl a nespouštěj gateway.")
    print("OK: obsah a požadovaná metadata volumes se shodují.")
```

Porovnávací blok ulož mimo repozitář například jako
`$MIGRATION_DIR/compare-volumes.py` a spusť:

```zsh
python3 "$MIGRATION_DIR/compare-volumes.py" \
    "$MIGRATION_DIR/source.tar" "$MIGRATION_DIR/target.tar"
```

Podman export nemusí zahrnout samotný kořen volume; prázdné volume má archiv
bez položek. Vlastníka, skupinu a oprávnění kořenů proto ověř navíc v Podman VM:
mountpointy získáš pomocí `podman volume inspect <jméno> --format '{{.Mountpoint}}'`,
jméno VM z `podman machine list`. Pro oba mountpointy spusť
`podman machine ssh "<VM>" stat -c '%u:%g:%a' "<zdrojový mountpoint>" "<cílový mountpoint>"`.
Oba výsledky se musí shodovat; při rozdílu zastav postup před odstraněním zdroje.

Při neshodě nebo chybě ponech původní volume i archivy a zastav migraci před
spuštěním gateway. Při přerušení lze znovu exportovat obě nepoužívaná volumes
a porovnat je; shodný cíl se znovu neimportuje. Původní volume odstraň až po
úspěšném ověření a uplatnění nové konfigurace.

### Dokončení a ověření migrace

Po shodě archivů i metadat kořenů spusť `gateway_compose up -d`. Ověř skutečné
mounty obou služeb bez výpisu prostředí:

```zsh
podman inspect litellm litellm-db \
    --format '{{.Name}} {{range .Mounts}}{{.Name}} -> {{.Destination}}; {{end}}'
```

Auth mount musí používat `llm-gateway_copilot_auth`, databázový mount
`llm-gateway_postgres_data`. Před úklidem také porovnej salt key v prostředí
kontejneru s hodnotou ověřenou při přesunu do `pass`; zpracuj je v paměti a
vypiš pouze výsledek shody, nikoli celý výstup `podman inspect`.

Počkej na připravenost gateway a ověř oba endpointy z hostitele. Následující
kontrola vyžaduje Python 3, načítá master key přímo z `pass` a nevolá inference:

```python
import json
import subprocess
import urllib.request

result = subprocess.run(
    ["pass", "show", "ai/litellm/master-key"],
    capture_output=True, text=True, timeout=30,
)
lines = result.stdout.splitlines()
if result.returncode or not lines or not lines[0]:
    raise SystemExit("Nelze načíst master key z pass.")
opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
for path in ("/health/readiness", "/v1/models"):
    request = urllib.request.Request(
        "http://127.0.0.1:4100" + path,
        headers={"Authorization": "Bearer " + lines[0]},
    )
    with opener.open(request, timeout=5) as response:
        data = json.load(response)
        if path == "/health/readiness":
            if data.get("status") != "healthy" or data.get("db") != "connected":
                raise SystemExit("Gateway nebo databáze není připravena.")
        elif not isinstance(data.get("data"), list):
            raise SystemExit("Neočekávaná odpověď seznamu modelů.")
        print(path, response.status)
```

Teprve po úspěšném ověření proveď přesně vymezený úklid. Kontrola zahrnuje
i zastavené kontejnery; připojené volume se neodstraní. Již chybějící volume
se považuje za uklizené:

```zsh
(
    set -eu
    for volume in llm-gateway_copilot-auth litellm_postgres_data; do
        attached="$(podman ps -aq --filter "volume=$volume")"
        if [[ -n "$attached" ]]; then
            print -u2 -- "Volume $volume je připojené; úklid se zastavil."
            exit 1
        fi
        if podman volume exists "$volume"; then
            podman volume rm "$volume"
        else
            result=$?
            [[ "$result" == 1 ]] || exit "$result"
        fi
    done
    podman volume ls --format '{{.Name}}'
)
```

Výsledný seznam obsahuje `llm-gateway_postgres_data`, `llm-gateway_copilot_auth`
a ostatní nesouvisející volumes včetně `litellm_copilot-auth`. Pro tuto migraci
nepoužívej `down -v`, `volume prune` ani vynucené mazání.

Po dokončené migraci odstraň dočasné auth archivy:

```zsh
rm -- "${MIGRATION_DIR:?}/source.tar" "$MIGRATION_DIR/target.tar"
```

Nakonec zopakuj `gateway_compose up -d --no-recreate`: ID kontejnerů, mounty
i seznam volumes se musí zachovat a kontrola endpointů znovu projít.

### Pokračování po přerušení a návrat

- Po selhání kopírování nebo porovnání ponech zdroj a chráněný migrační adresář.
  Existující cíl při dalším pokusu nejprve porovnej; odlišný cíl nepřepisuj.
- Po selhání spuštění lze před odstraněním zdroje dočasně změnit skutečné jméno
  auth volume v Compose zpět na `llm-gateway_copilot-auth` a spustit
  `gateway_compose up -d`. Původní nesprávné `litellm-copilot-auth` nepoužívej.
- Po odstranění zdroje jej lze obnovit z ověřeného `source.tar`, dokud archiv
  existuje: vytvořit chybějící volume, importovat a ověřit obsah i metadata před
  připojením. Neimportuj do již používaného nebo odlišného volume.
- Odstraněné `litellm_postgres_data` tímto postupem obnovit nelze. Databáze gateway
  je po celou dobu v `llm-gateway_postgres_data`.
- Oba klíče se i při návratu načítají z `pass`. Salt key se neregeneruje.

## Aspire AppHost a readiness LiteLLM

Compose stack `llm-gateway` zůstává samostatným vlastníkem životního cyklu. Aspire
AppHost pouze registruje sdílený custom resource; OpenAI-kompatibilní API
(`/v1`) i `/health/readiness` poskytuje LiteLLM běžící uvnitř stacku. Spuštění
nebo zastavení AppHostu Compose nerestartuje.

Před spuštěním AppHostu ověř, že LiteLLM Compose běží. Aspire extension při
startu sama načte první řádek položky `ai/litellm/master-key` z `pass` pro
readiness kontrolu. Klíč není nutné exportovat do shellu. Z kořene repozitáře
spusť AppHost:

```zsh
cd apphosts/AgentPlatform.AppHost
aspire run
```

Při použití `AddLlmGatewayAllModelsKey()` je nadále nutné předat modelový klíč
`LLM_GATEWAY_ALL_MODELS_KEY` procesu AppHostu, například pomocí
`get_env_variable` a položky `ai/litellm/all-models-key`. Klíče neukládej do
`appsettings.json`, `.env` ani do zdrojového kódu. `LITELLM_MASTER_KEY` používá
AppHost pouze pro readiness kontrolu. Modelové klienty dostanou přes Aspire
resource reference proměnné `LLM_GATEWAY_BASE_URL` a
`LLM_GATEWAY_ALL_MODELS_KEY`; master key do nich Aspire nepředá.

Extension vytvoří virtual key parametr bezpečně přes helper a odmítne chybějící
hodnotu už při sestavování AppHostu:

```csharp
var llmGateway = builder.AddLlmGateway("llm-gateway", new Uri("http://localhost:4100/v1"));
var allModelsKey = builder.AddLlmGatewayAllModelsKey();
builder.AddExecutable("consumer", "dotnet", "../ConsumerService", "run")
    .WithLlmGateway(llmGateway, allModelsKey);
```

`AddLlmGatewayAllModelsKey()` načítá `LLM_GATEWAY_ALL_MODELS_KEY` z konfigurace
procesu jako povinný secret parametr. `WithLlmGateway` odmítne parametr, který
není označen jako secret nebo je volitelný; tím se zabrání předání nechráněné
či chybějící hodnoty do služby.

Aspire extension záměrně neposkytuje sdílený runtime LLM klient. Každá služba
si z env kontraktu nakonfiguruje vlastní SDK nebo HTTP klienta. Příklad pro
konzumentskou .NET službu používající OpenAI-kompatibilní Chat Completions:

```csharp
using System.Net.Http.Headers;
using System.Net.Http.Json;

var baseUrl = Environment.GetEnvironmentVariable("LLM_GATEWAY_BASE_URL")
    ?? throw new InvalidOperationException("LLM_GATEWAY_BASE_URL is required.");
var apiKey = Environment.GetEnvironmentVariable("LLM_GATEWAY_ALL_MODELS_KEY")
    ?? throw new InvalidOperationException("LLM_GATEWAY_ALL_MODELS_KEY is required.");

using var client = new HttpClient
{
    BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/")
};
client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

using var response = await client.PostAsJsonAsync("chat/completions", new
{
    model = "llama-local",
    messages = new[] { new { role = "user", content = "Co je LLM?" } }
});
response.EnsureSuccessStatusCode();
var result = await response.Content.ReadAsStringAsync();
```

Klient posílá API klíč pouze jako Bearer hlavičku požadavku LiteLLM. Nezapisuj
ho do logů. Pro modely, které podporují pouze Responses API, použij klienta
konfigurovaného pro endpoint `/responses` místo `/chat/completions`.

Custom resource volá `GET /health/readiness` s hlavičkou
`Authorization: Bearer <LITELLM_MASTER_KEY>` a kontroluje HTTP 200, JSON
`status: healthy` a `db: connected`. Health check nevolá žádný model. V Aspire
Dashboardu se stav `llm-gateway` zobrazí jako healthy nebo unhealthy. Aspire
služby závislé přes `WaitFor(llmGateway)` zůstanou čekat, dokud kontrola
neuspěje; AppHost zůstane běžet, aby stav gateway byl viditelný.

Stav z příkazového řádku ověříš ze stejného adresáře:

```zsh
aspire wait llm-gateway --status healthy
aspire describe llm-gateway --format Json
```

Chybějící nebo nedostupná položka `ai/litellm/master-key` v `pass` se zobrazí
jako unhealthy bez vypsání klíče; po zpřístupnění položky AppHost restartuj, aby
ji znovu načetl. Nedostupný endpoint se také zobrazí jako unhealthy. Pro
bezpečný test nedostupnosti neměň ani nezastavuj sdílený Compose
stack; spusť pouze AppHost s neplatnou testovací URL:

```zsh
LLM_GATEWAY_BASE_URL=http://127.0.0.1:1/v1 \
    aspire run
```

Po testu zastav AppHost (`aspire stop`) a spusť jej znovu s výchozí
`http://localhost:4100/v1` adresou. Nezastavuj ani nerestartuj kvůli tomuto
testu běžící LiteLLM Compose.
