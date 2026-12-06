# Návrh Aspire pro modulární agentní platformu

## 1. Základní princip

Platforma bude jedno monorepo se samostatnými projekty v různých jazycích.

- **Aspire AppHosty v C#** skládají konkrétní aplikace a agentní flows.
- **AgentPlatform.Hosting** obsahuje znovupoužitelnou registraci a
  konfiguraci komponent pro AppHosty.
- **Sdílené služby** běží jednou v kontejnerech Podmanu a více AppHostů
  se k nim připojuje.
- **Workflow a služby** mohou být v C#/.NET, TypeScriptu/Node.js
  nebo Pythonu.
- **Znalosti** jsou v lokálních adresářích nezávislých na frameworku.
  Mohou být součástí monorepa nebo jiného projektu na disku.
- **Resource registry** je jednoduchá evidence pojmenovaných adresářů
  se skills, tools a instructions. Konkrétní zdroje pro agenta stále
  vybírá definice v kódu AppHostu.

Z [alternativního architektonického zadání](../agent-platform-architecture.md)
přebíráme možnost externích zdrojů knowledge a použití Copilot SDK
pro první řez `review`. Původní LangGraph review bude druhým řezem.
Agenti zůstávají definovaní v C# přes `AgentPlatform.Hosting`;
nezavádíme samostatný control plane, workspace manifesty ani obecné
chatové CLI. Git SHA v první verzi neřešíme: čteme aktuální obsah
lokálních adresářů. Přesná identifikace Git verzí je odložená.

Existující konfigurace Podman Compose pro LiteLLM zůstává zachována.
LiteLLM používá již existující llama.cpp na hostiteli macOS.
**Nenasazujeme Ollamu ani další model server.**

---

## 2. Struktura monorepa

```text
agent-platform/
├── apphosts/
│   ├── Research.AppHost/              # C#: flows pro research
│   ├── Review.AppHost/                # C#: flows pro review
│   └── Experiments.AppHost/           # C#: experimenty
│
├── hosting/
│   └── AgentPlatform.Hosting/         # C#: opakovaná registrace komponent
│
├── infrastructure/
│   ├── litellm/                       # existující konfigurace Podman Compose
│   ├── qdrant/                        # definice sdíleného Qdrantu
│   └── shared-services/               # konfigurace sdílených MCP serverů
│
├── services/
│   ├── knowledge-mcp-python/          # samostatný projekt v Pythonu
│   ├── jira-mcp-typescript/           # samostatný projekt v Node.js
│   └── ingestion-python/              # samostatný projekt v Pythonu
│
├── workflows/
│   ├── review-copilot-sdk-typescript/ # první řez: Copilot SDK
│   ├── review-langgraph-python/       # druhý řez: LangGraph přes LiteLLM
│   ├── research-langgraph-python/     # samostatný projekt v Pythonu
│   ├── review-agent-framework-dotnet/ # samostatný projekt v .NET
│   └── research-langgraph-typescript/ # samostatný projekt v Node.js
│
├── packages/
│   ├── knowledge-loader-typescript/   # načítání znalostí pro SDK review
│   ├── knowledge-loader-python/       # samostatný balíček v Pythonu
│   ├── knowledge-loader-dotnet/       # případný adaptér pro .NET
│   └── contracts/                     # schémata a jazykové adaptéry
│
├── knowledge/
│   ├── instructions/
│   ├── skills/
│   └── tools/
│
├── datasets/
│   ├── review-react-samples/          # společné vstupy pro oba review řezy
│   ├── research-documents/            # samostatný datový projekt/balíček
│   └── research-evaluations/          # samostatný evaluační dataset
│
├── tests/
│   ├── integration/                   # samostatný testovací projekt
│   └── e2e/                           # samostatný testovací projekt
│
└── .devcontainer/
```

Konkrétní podoba projektu závisí na jazyce:

- .NET: `.csproj` a vlastní závislosti;
- Python: `pyproject.toml` a lockfile;
- Node.js: `package.json` a lockfile;
- datasety: manifest, verze a pravidla pro distribuci;
- integrační testy: vlastní projekt a závislosti.

**Referencování projektu do AppHostu nemusí být vždy `ProjectReference` z .NET.**
Projekty v .NET lze napojit jako projekty .NET; Python, Node.js a další
komponenty se podle potřeby registrují jako aplikace nebo image.
Důležitý je společný kontrakt registrace, nikoli stejný formát projektu.

Jednotlivé adresáře jsou příklady: první řez nepotřebuje všechny
uvedené workflow ani jazykové adaptéry.
Adresář `knowledge/` je jeden možný zdroj. Externí knowledge projekty
zůstávají na svých místech a do monorepa se nekopírují.

---

## 3. Sdílené služby a životní cyklus

### Hlavní rozhodnutí

Sdílené služby mají **jednoho vlastníka životního cyklu**,
nezávislého na jednotlivých AppHostech.

```text
                Sdílená infrastruktura
┌─────────────────────────────────────────────────────────┐
│ Podman                                                  │
│                                                         │
│  LiteLLM ───────────────▶ llama.cpp na hostiteli macOS │
│  Qdrant                                                 │
│  Knowledge MCP          # až bude implementován         │
│  Další MCP servery      # podle potřeby                 │
└──────────▲──────────────────▲──────────────────▲────────┘
           │                  │                  │
┌──────────┴──────┐  ┌────────┴────────┐  ┌─────┴────────────┐
│ Research AppHost│  │ Review AppHost  │  │ Experiments      │
│ + jeho flows    │  │ + jeho flows    │  │ AppHost + flows  │
└─────────────────┘  └─────────────────┘  └──────────────────┘
```

**Proč jeden vlastník:** pokud každý AppHost samostatně registruje
a vytváří LiteLLM nebo Qdrant, mohou vzniknout duplicity, konflikty portů
a nejasnosti při vypnutí jednoho z AppHostů.

Aspire AppHosty proto sdílené kontejnery **nevlastní ani nezastavují**.
Pouze dostanou jejich endpointy a ověří jejich dostupnost.

### Konkrétní návrh

- Existující konfigurace Compose pro LiteLLM zůstává zdrojem pravdy.
- Qdrant spravuje samostatná definice sdílené infrastruktury.
- Sdílené MCP servery se k infrastruktuře přidají, až budou potřeba.
- Společný příkaz nebo skript pro lokální prostředí zajistí spuštění
  požadovaných služeb přes jejich vlastníka.
- AppHost při startu ověří dostupnost služeb, které vyžaduje.
- Vypnutí AppHostu nezastaví LiteLLM, Qdrant ani sdílené MCP servery.

Skript musí používat **stabilní identitu projektů a služeb** v Compose,
nikoli pouze zjištění, že na nějakém portu odpovídá proces. Volání
`up` je potřeba navrhnout jako opakovatelnou operaci nad stejným
Compose projektem a ověřit jeho chování s konkrétním providerem Podmanu.

> Kontrola „is alive → když ne, spusť“ provedená nezávisle každým
> AppHostem není sama o sobě bezpečná: dva AppHosty mohou současně
> zjistit, že služba neběží, a oba ji zkusit vytvořit.
> Serializaci nebo souběžné spuštění musí řešit společný správce,
> například zamykáním kolem startovací operace.

### Pravidla startu

1. Vývojář nebo společný bootstrap spustí požadovanou infrastrukturu.
2. Pokud již běží správná instance, znovu ji nevytváří.
3. Bootstrap vyčká na její připravenost, případně vrátí chybu.
4. AppHost ověří dostupnost požadovaných endpointů.
5. AppHost spustí svoje workflow a další **nesdílené** komponenty.
6. Pokud se sdílená služba později odpojí, workflow vrátí srozumitelnou
   chybu a případně použije omezené opakování požadavku.

Pokud existující instance běží s jinou verzí nebo konfigurací,
bootstrap nesmí potichu tvrdit, že je vše v pořádku. Má rozdíl oznámit
a aktualizaci provést jen podle předem stanovené politiky.

### Co přesně ověřovat

| Služba     | Minimální kontrola     | Silnější kontrola připravenosti                              |
| ---------- | ---------------------- | ------------------------------------------------------------ |
| LiteLLM    | HTTP endpoint odpovídá | požadovaný alias existuje; zvlášť ověřit dostupnost backendu |
| Qdrant     | endpoint odpovídá      | dostupná kolekce a kompatibilní konfigurace                  |
| MCP server | HTTP endpoint odpovídá | handshake protokolu MCP a dostupnost požadovaných nástrojů   |

Pouhé **alive** neprokazuje, že je stažený model, vytvořený index
nebo dostupný backend llama.cpp. Proto rozlišujeme:

- **liveness:** proces/služba odpovídá;
- **readiness:** služba je připravená na požadovaný provoz;
- **funkční smoke test:** skutečný zkušební dotaz, například v CI
  nebo při cílené diagnostice.

---

## 4. Více Aspire AppHostů

Každý AppHost je samostatný projekt v C# a vybírá vlastní kombinaci
agentních flows a dalších komponent.

### Příklad

| AppHost               | Workflow                      | Sdílené služby                 |
| --------------------- | ----------------------------- | ------------------------------ |
| `Research.AppHost`    | research v LangGraph          | LiteLLM, Qdrant, knowledge MCP |
| `Review.AppHost`      | první řez: Copilot SDK review  | žádné                         |
| `Review.AppHost`      | druhý řez: LangGraph review    | LiteLLM                       |
| `Experiments.AppHost` | několik experimentálních flow | LiteLLM, případně Qdrant       |

AppHost používá `AgentPlatform.Hosting`, které poskytuje například:

- registraci externího endpointu LiteLLM;
- registraci externího endpointu Qdrant;
- registraci nebo konfiguraci endpointu sdíleného MCP serveru;
- předání konfigurace do workflow;
- registraci konkrétních projektů workflow;
- předání vybraných zdrojů knowledge z lokálních adresářů;
- společná pravidla health checků a pojmenování.

**Důležité:** znovupoužitelná registrace externí služby neznamená,
že každý AppHost službu vytváří. Registrace v tomto případě znamená
zejména konfiguraci endpointu, předání závislostí a diagnostiku.

### Koncepční podoba skládání

Nejde o hotové API ani přímo zkompilovatelný kód:

```text
Research AppHost:

  shared = ReferenceSharedServices(
      litellm,
      qdrant,
      knowledgeMcp
  )

  AddResearchWorkflow(
      project = research-langgraph-python,
      llm = shared.litellm,
      knowledge = shared.knowledgeMcp,
      agent = local-researcher
  )
```

Skutečné Aspire API a health-check mechanismus je potřeba vybrat
podle použité verze Aspire.

---

## 5. AgentPlatform.Hosting

`AgentPlatform.Hosting` je knihovna pro .NET používaná více AppHosty.

```text
AgentPlatform.Hosting/
├── SharedServices/
│   ├── LiteLlmRegistration.cs
│   ├── QdrantRegistration.cs
│   └── KnowledgeMcpRegistration.cs
├── Workflows/
│   ├── AgentDefinition.cs
│   ├── ReviewWorkflowRegistration.cs
│   └── ResearchWorkflowRegistration.cs
├── Configuration/
│   └── SharedServiceOptions.cs
└── Health/
    └── SharedServiceChecks.cs
```

### Co knihovna řeší

- jednotné názvy nastavení a endpointů;
- napojení externích sdílených služeb;
- registraci konkrétního projektu nebo image do AppHostu;
- definici agentů v kódu (viz kapitola 8);
- evidenci pojmenovaných adresářů knowledge, včetně externích projektů;
- předání environment variables;
- standardní health a readiness diagnostiku;
- volitelně společné konvence pro observability.

### Co neřeší

- interní logiku workflow;
- obsah promptů a skills (ty jsou ve vybraných adresářích knowledge);
- spouštění nebo zastavování sdílených služeb každým AppHostem;
- vlastnictví konfigurace Compose pro LiteLLM;
- univerzální abstrakci všech databází a agentních frameworků.

Pro projekty v různých jazycích je potřeba rozhodnout, zda je AppHost v lokálním
vývoji spustí jako lokální proces, nebo jako vlastní kontejner.
V obou případech musí dostat správné endpointy pro své prostředí.

---

## 6. Síť a endpointy

Nejdůležitější je rozlišit, **odkud se klient připojuje**:

| Klient                        | Typická síťová situace                      |
| ----------------------------- | ------------------------------------------- |
| AppHost na hostiteli macOS    | může používat port publikovaný na hostitele |
| Workflow v kontejneru         | jeho `localhost` je daný kontejner          |
| DevContainer                  | jeho `localhost` je DevContainer            |
| Kontejner v jiné síti Podmanu | nemusí vidět DNS jména z první sítě         |

Doporučený návrh:

- externí endpointy předávat konfigurací;
- pro klienty v kontejnerech použít společnou síť Podmanu
  `agent-platform-shared` se stabilními názvy;
- ověřit přístup z kontejneru LiteLLM k llama.cpp na hostiteli macOS;
- nepublikovat služby zbytečně do veřejné sítě;
- vypisovat do diagnostiky používané endpointy bez tajných údajů.

Konkrétní jméno hostitele pro přístup z virtuálního stroje Podmanu na macOS
závisí na nastavení a verzi Podmanu. Nepředpokládat, že `localhost`
nebo jedno pevné jméno bude fungovat ve všech prostředích.

Pokud některé AppHosty spouštějí workflow jako proces a jiné jako
kontejner, může stejná služba potřebovat různé adresy podle místa klienta.

---

## 7. Řezy POC: `review`

Oba řezy provádějí stejné **code review komponent v Reactu**, používají
stejný skill, dataset a formát výstupu. Liší se agentním runtime:

1. **Copilot SDK v TypeScriptu/Node.js**.
2. **LangGraph v Pythonu přes LiteLLM**.

Definice agenta zůstává v kódu C# AppHostu. Cílem je ověřit napojení
runtime a načítání znalostí, nikoli kvalitu obecného code review.

### Společný rozsah

- vstup: cesta k jednomu nebo více souborům `.tsx`/`.jsx`;
- jeden skill: **Props komponenty musí být typované**
  (explicitní interface nebo type pro props, žádné implicitní `any`);
- výstup: seznam nálezů ve strukturovaném formátu
  (soubor, řádek, pravidlo, popis, návrh opravy) a čitelný souhrn.

Mimo rozsah obou review řezů:

- Qdrant, ingestion a knowledge MCP;
- více skills a jejich výběr podle obsahu;
- komentáře do pull requestu nebo napojení na Git hosting;
- automatické opravy kódu;
- obecný interaktivní chat, workspace manifesty a governance platforma;
- Git SHA, automatické checkouty a zamykání verzí knowledge;
- ukládání obsahu knowledge do databáze.

### První řez: `review-copilot-sdk`

#### Runtime a infrastruktura

AppHost spustí samostatný TypeScript/Node.js projekt používající
**GitHub Copilot SDK** a předá mu definici agenta, model a vybrané
zdroje knowledge. SDK si vytvoří vlastní session; nejde o session
Copilot Chatu ve VS Code.

První řez používá model dostupný přes Copilot SDK přímo.
**LiteLLM, llama.cpp, Qdrant ani MCP servery nejsou jeho závislostí.**
Musí být dostupná podporovaná verze SDK/runtime a potřebné přihlášení.
Použití LiteLLM jako modelového provideru SDK není součástí tohoto řezu.

Jde o dávkové review nad zadanými soubory, nikoli obecný chat.
Soubory načítá kód workflow; agent nepotřebuje nástroje pro jejich
úpravu ani spouštění shellu. Konfigurace SDK musí odpovídat tomuto
rozsahu a nesmí povolit automatické opravy.

#### Flow

```text
1. load_knowledge   podle definice z AppHostu načte instrukce a skill
                    z vybraného lokálního nebo externího adresáře
2. read_sources     načte zadané soubory komponent
3. create_session   předá načtené instrukce a skill do Copilot SDK
                    a vytvoří session podle definice agenta
4. review           pro každou komponentu vyžádá strukturované nálezy
5. validate_output  ověří strukturu; při chybě omezené opakování
6. report           sestaví nálezy a souhrn, zaznamená použité znalosti
7. close_session    ukončí SDK session a uvolní runtime
```

Konkrétní API pro konfiguraci agenta a předání načteného skillu
se ověří podle zvolené verze SDK. Nezavádíme obecný resolver ani compiler.
Neplatný výstup po vyčerpání opakování je chyba, nikoli prázdný
seznam nálezů.

#### Projekty prvního řezu

```text
Review.AppHost                  # C#: spouští SDK review
AgentPlatform.Hosting           # C#: definice agenta a zdrojů knowledge
review-copilot-sdk-typescript   # dávkové review přes Copilot SDK
knowledge-loader-typescript    # načtení instrukcí a skillu
knowledge source               # monorepo nebo externí adresář
├── instructions/react-reviewer.md
└── skills/react-typed-props/SKILL.md
datasets/review-react-samples/  # komponenty a očekávané nálezy
integration tests
```

#### Postup spuštění

```text
1. Nastavit adresář zdroje knowledge a model pro Copilot SDK.
2. Ověřit dostupnost SDK/runtime a přihlášení.
3. Spustit Review.AppHost s SDK review.
4. Workflow ověří adresář, načte vybrané znalosti a provede review.
5. Výsledek porovnat s očekávanými nálezy v datasets/review-react-samples.
```

#### Kritéria hotovosti

- splněna společná kritéria review uvedená níže;
- stejný scénář funguje s knowledge v monorepu i v externím adresáři;
- běh nevyžaduje LiteLLM ani lokální model server;
- nedostupný SDK/runtime, přihlášení nebo model vrátí srozumitelnou chybu;
- session se ukončí i při chybě review.

### Druhý řez: `review-langgraph`

Původně plánované review zůstává zachováno jako druhý řez.
Ověřuje řetězec AppHost → LangGraph workflow → LiteLLM → model.

#### Sdílená infrastruktura

Potřebujeme pouze **LiteLLM** (viz kapitola 3), za kterým je existující
**llama.cpp na hostiteli macOS**, případně model `copilot`.
Životní cyklus llama.cpp druhý řez nespravuje.

#### Flow

```text
1. load_knowledge   podle definice agenta načte instrukce a skill
                    z vybraného lokálního nebo externího adresáře
2. read_sources     načte zadané soubory komponent
3. review           pro každou komponentu zavolá model přes LiteLLM
                    s instrukcemi skillu
4. validate_output  ověří strukturu nálezů; při chybě omezené opakování
5. report           sestaví výsledný seznam nálezů a souhrn
```

#### Projekty druhého řezu

```text
Review.AppHost                  # C#: skládá LiteLLM a flow pro review
AgentPlatform.Hosting           # C#: registrace LiteLLM, workflow
                                # a definice agenta react-reviewer
review-langgraph-python         # LangGraph flow
knowledge-loader-python         # načtení instrukcí a skillu
knowledge source               # monorepo nebo externí adresář
├── instructions/react-reviewer.md  # systémový prompt agenta
└── skills/react-typed-props/   # stejný skill jako v SDK řezu (SKILL.md)
datasets/review-react-samples/  # komponenty s/bez typovaných props
                                # a očekávané nálezy
integration tests
```

#### Postup spuštění

```text
1. Ověřit, že llama.cpp na hostiteli odpovídá.
2. Spustit nebo znovu použít LiteLLM.
3. Spustit Review.AppHost s LangGraph review.
4. AppHost ověří dostupnost LiteLLM a požadovaného modelového aliasu.
5. AppHost spustí workflow pro review nad zadanými soubory.
6. Výsledek porovnat s očekávanými nálezy v datasets/review-react-samples.
```

#### Kritéria hotovosti

- splněna společná kritéria review uvedená níže;
- stejné instrukce, skill a dataset jako v prvním řezu;
- nedostupný LiteLLM nebo model vrátí srozumitelnou chybu.

### Společná kritéria hotovosti review

- komponenta s netypovanými props vrátí nález s odkazem na skill;
- komponenta s typovanými props nevrátí nález tohoto pravidla;
- běh zaznamená ID a adresář každého použitého zdroje, relativní cesty
  a obsahové hashe načtených instrukcí a skillu;
- chybějící adresář, instrukce nebo skill vrátí srozumitelnou chybu;
- výstup má požadovanou strukturu a workflow neupravuje vstupní soubory;
- první verze nevyžaduje Git repository ani čistý pracovní strom.

---

## 8. Znalosti a jejich předávání

Znalosti nejsou součástí kódu AppHostu. Mohou být v monorepu nebo
v jiném projektu na disku. Každý zdroj má vlastní kořenový adresář;
cesty instrukcí, skills a tools se vztahují k tomuto kořeni.

```text
knowledge/
├── instructions/
│   └── <název-agenta>.md   # systémový prompt agenta
├── skills/
│   └── <název-skillu>/
│       ├── SKILL.md
│       ├── scripts/        # volitelné
│       ├── references/     # volitelné
│       └── assets/         # volitelné
└── tools/                  # volitelné definice nebo implementace nástrojů
```

### Resource registry: lokální zdroje

Registry je v první verzi pouze **evidence pojmenovaných adresářů**,
nikoli samostatná služba nebo databáze. Registrace zdrojů je součástí
konfigurace AppHostu a obsahuje:

- stabilní ID zdroje, například `repo` nebo `shared`;
- cestu ke kořenovému adresáři;
- odkazy na vybrané soubory či adresáře v definici agenta.

Příklad:

```text
repo   → <monorepo>/knowledge
shared → <jiný-lokální-projekt>/knowledge
```

Absolutní cesty specifické pro počítač se předávají lokální konfigurací
AppHostu; nejsou natvrdo zapsané v definici agenta. Definice může vybrat
instrukce z jednoho zdroje a skill z jiného.

Registry neskenuje celý disk, neklonuje repository a nekopíruje externí
projekty do monorepa. Existující zdroj také automaticky neznamená,
že agent dostane všechny jeho skills nebo nástroje.

Tools mohou mít definici či implementaci v externím projektu,
ale jejich konkrétní připojení a oprávnění určuje kód registrace
agenta/workflow. Samotná přítomnost souboru v `tools/` nic nespouští.
V obou review řezech je seznam agentních nástrojů prázdný.

Chybějící či nečitelný zdroj, neplatný odkaz nebo duplicitní ID jsou
chyby konfigurace. Nesmí vést k tichému použití jiného adresáře.

### Formát skills

Skills používají otevřený standard
[Agent Skills](https://agentskills.io/specification):

- skill je adresář s povinným souborem `SKILL.md`;
- `SKILL.md` začíná YAML frontmatterem s povinnými poli `name`
  a `description`, následuje Markdown s instrukcemi;
- `name` obsahuje jen malá písmena, číslice a pomlčky a musí se shodovat
  s názvem adresáře;
- `description` popisuje, co skill dělá a kdy se má použít;
- volitelně `license`, `compatibility`, `metadata` a `allowed-tools`;
- doplňkové soubory patří do `scripts/`, `references/` a `assets/`.

Příklad pro první řez:

```markdown
---
name: react-typed-props
description: Kontroluje, že props React komponent mají explicitní typ
    (interface nebo type) a nepoužívají implicitní any. Použij při code
    review souborů .tsx a .jsx.
metadata:
    version: "1"
---

# Typované props

...
```

### Definice agenta

Agent se definuje **v kódu** v `AgentPlatform.Hosting/Workflows/`,
nikoli samostatným souborem v `knowledge/`. Definice určuje:

- projekt workflow, který agenta provádí;
- odkazy na instrukce a skills, vždy s ID zdroje a relativní cestou;
- model dostupný přes Copilot SDK nebo modelový alias v LiteLLM,
  podle vybraného workflow;
- povolené nástroje.

Obsah promptu v kódu není. Systémový prompt je v Markdownu
v `instructions/<název-agenta>.md` vybraného zdroje, pravidla jsou ve skills.

Koncepční podoba (nejde o hotové API):

```text
ReviewWorkflowRegistration:

  knowledge = KnowledgeSources(
      repo   = configured-repo-knowledge-directory,
      shared = configured-external-knowledge-directory
  )

  agent = AgentDefinition(
      name         = react-reviewer,
      instructions = shared:instructions/react-reviewer.md,
      skills       = [shared:skills/react-typed-props],
      model        = configured-copilot-model,
      tools        = []
  )

  AddCopilotReviewWorkflow(
      project   = review-copilot-sdk-typescript,
      agent     = agent,
      knowledge = knowledge   # read-only zdroje
  )
```

Registrace předá definici agenta workflow přes environment variables
(ID a cesty zdrojů, odkazy na instrukce a skills, model a povolené
nástroje). LangGraph workflow navíc dostane endpoint LiteLLM.
Zápis `shared:cesta` je pouze konceptuální označení odkazu, nikoli
nový formát workspace manifestu.

### Loader

Loader v konkrétním workflow:

1. převezme definici agenta z konfigurace od AppHostu;
2. vyhledá vybrané zdroje podle ID a ověří jejich adresáře;
3. načte instrukce a skills a ověří frontmatter skills
   a existenci odkazovaných souborů;
4. zaznamená cesty a obsahové hashe skutečně načtených souborů;
5. sestaví instrukce a seznam vybraných skills;
6. ověří povolené nástroje;
7. předá výsledek konkrétnímu workflow/runtime.

AppHost určí, **jaké zdroje, instrukce, skills a definici agenta má
workflow použít**. Nerozhoduje o obsahu promptu. V první verzi se
načítá aktuální lokální obsah, nikoli vybraný Git commit.

### Předání do workflow

**Rozhodnutí:** při lokálním vývoji se vybrané adresáře knowledge,
včetně externích zdrojů, předávají pouze pro čtení.

- Workflow v kontejneru dostane každý potřebný zdroj připojený
  jako read-only mount a používá jeho cestu uvnitř kontejneru.
- Workflow spuštěné jako proces na hostiteli čte zdroje přímo
  z nastavených adresářů; zápis do nich nesmí provádět.
- Mapování ID zdrojů na cesty pro daný proces či kontejner předává
  AppHost konfigurací.

Read-only mount nebrání změnám zdroje z editoru na hostiteli.
První verze nevytváří neměnný snapshot celého knowledge projektu;
obsahové hashe identifikují načtené texty, ale samy neumožňují
obnovit celý původní zdroj. Za běhu znalosti znovu nenačítáme.

Přibalení znalostí do image nebo samostatný verzovaný balíček znalostí
řešíme až mimo lokální vývoj.

### Git verze: odloženo

Git SHA **není součástí první verze ani podmínkou obou review řezů**.
Zdroj nemusí být Git repository a lokální změny se neodmítají.

Později lze pro každý zdroj evidovat plnou Git commit SHA a cestu
uvnitř repository. Při zavedení bude nutné výslovně řešit necommitnuté
a nesledované soubory: samotná SHA neidentifikuje jejich obsah.
Konkrétní způsob zamykání a obnovení verzí zatím nenavrhujeme.

### Uložení knowledge v databázi

Pro POC databázi pro obsah knowledge nezavádíme. Soubory lze přímo
editovat, verzovat a udržovat společně se scripts, references a assets.

Databáze může později pomoci jako katalog metadat a vyhledávací index
nad těmito zdroji. Přesun obsahu do databáze by navíc vyžadoval vlastní
verzování, export a správu doprovodných souborů; pro nynější řezy
není potřebný.

---

## 9. Musí AppHost běžet v DevContaineru?

**Nemusí.** AppHost běží **na hostiteli macOS**.

```text
hostitel macOS
├── Aspire AppHost
├── llama.cpp
└── virtuální stroj Podmanu
    ├── LiteLLM
    ├── Qdrant
    └── případně kontejnery s workflow
```

**Výhody:**

- přímý přístup ke klientovi Podmanu a jeho konfiguraci;
- méně vrstev mezi AppHostem a llama.cpp na hostiteli;
- jednodušší řešení cest a bind mountů.

**Nevýhody:**

- na hostiteli musí být správná verze .NET SDK a nástrojů Aspire;
- rozdíly v prostředí hostitele mohou snižovat reprodukovatelnost.

DevContainer lze používat pro vývoj jednotlivých projektů,
AppHost ale v DevContaineru nespouštíme.

---

## 10. Lze spustit více agentních flows najednou?

**Ano.** **Současné rozhodnutí: Více flows v jednom AppHostu.**

### Více flows v jednom AppHostu

```text
Research.AppHost
├── research-flow-a
├── research-flow-b
└── evaluation-flow
```

AppHost zaregistruje více projektů workflow nebo více instancí jednoho
workflow s odlišnou konfigurací a definicemi agentů.

### Více AppHostů současně

Tuto možnost zatím nevyužíváme; popis slouží pro pozdější rozšíření.

```text
Research.AppHost ──┐
Review.AppHost ────┼──▶ sdílené LiteLLM, Qdrant a MCP
Experiments.AppHost┘
```

Každý AppHost vlastní resources svých workflow. Sdílené služby spravuje
nezávislá infrastruktura.

### Co musí být vyřešeno

- **Porty:** dynamické nebo odlišné porty na hostiteli pro AppHosty,
  dashboardy a služby workflow.
- **Model:** llama.cpp a LiteLLM musí mít nastavenou kapacitu,
  timeouty a případně frontu či omezení souběhu pro lokální flows.
  Copilot SDK má vlastní limity dostupného modelu a služby.
- **Qdrant:** správná izolace kolekcí, datasetů a práv;
  nelze míchat nekompatibilní embedding modely.
- **Stav workflow:** každý běh musí mít vlastní identifikátor
  a izolovaný stav.
- **Zápis a indexace:** zabránit vzájemnému přepisování stejného
  indexu souběžnými joby.
- **MCP servery:** ověřit, že zvládnou souběžné klienty.
- **Logy a traces:** používat identifikátor běhu, workflow a AppHostu.
- **Životní cyklus:** zastavení jednoho AppHostu nesmí vypnout
  infrastrukturu používanou ostatními.

Spustit více flow současně je technicky možné, ale jejich skutečná
paralelní propustnost závisí na kapacitě a limitech použitého modelu.
Počet spuštěných flow se nerovná počtu současně obsloužených inferencí.

---

## 11. Ověřovací milník sdílené infrastruktury

Tento milník ověřuje infrastrukturu pro další flows. Neblokuje první
Copilot SDK review, které sdílené služby nepotřebuje. Druhý review řez
vyžaduje jen kontroly LiteLLM a jeho modelového backendu z kapitoly 7;
Qdrant a dva AppHosty nejsou podmínkou jeho dokončení.

Úplné ověření sdílené infrastruktury:

1. Existující Compose pro LiteLLM se spustí nebo znovu použije.
2. Qdrant se spustí nebo znovu použije bez duplicit.
3. Dva AppHosty současně vidí stejné instance služeb.
4. Zastavení jednoho AppHostu ponechá sdílené služby v běhu.
5. AppHost pozná nedostupný LiteLLM, Qdrant i backend modelu
   a zobrazí srozumitelnou chybu.
6. Ověří se přístup z hostitele i z kontejneru s workflow.
7. Dva jednoduché flows provedou souběžně požadavky přes LiteLLM.
8. Ověří se chování při souběžném startu infrastruktury.
9. Data Qdrantu přežijí restart podle zvolené volume politiky.
10. Funkční je AppHost na hostiteli macOS.

---

## 12. Další flows

Flows plánované po obou review řezech.

### `local-research`

#### Sdílená infrastruktura

Na začátku startujeme pouze:

1. **LiteLLM** pomocí existující konfigurace Podman Compose.
2. **Qdrant** pomocí samostatné definice sdílené infrastruktury.

Za LiteLLM je existující **llama.cpp na hostiteli macOS**.
Jeho životní cyklus toto flow nespravuje.

Server knowledge MCP přidáme až po jeho implementaci; pak bude
sdílenou službou spravovanou stejným principem jako ostatní MCP servery.

#### Přehled architektury

```text
                           ┌─────────────────────────────┐
                           │ Aspire AppHost              │
                           │ profil: local-research      │
                           └──────────────┬──────────────┘
                                          │
       ┌──────────────────────────────────┼────────────────────────────┐
       │                                  │                            │
       ▼                                  ▼                            ▼
┌──────────────┐                 ┌─────────────────┐           ┌─────────────┐
│ LangGraph    │                 │ Knowledge MCP   │           │ Qdrant      │
│ workflow     │──── MCP ───────▶│ search/read     │──────────▶│ vector DB   │
│              │                 │                 │           │             │
│ loader       │                 └────────┬────────┘           └──────▲──────┘
└──────┬───────┘                          │                           │
       │                                  │                           │
       │ chat                             │ query embedding           │ indexace
       ▼                                  ▼                           │
┌────────────────────────────────────────────────┐            ┌──────┴──────┐
│ LiteLLM gateway                                │            │ Ingestion   │
│ model alias: research-chat / research-embedding│◀───────────│ dokumentů   │
└───────────────────────┬────────────────────────┘ embedding  └─────────────┘
                        │
                        ▼
              ┌─────────────────────┐
              │ Lokální model server│
              │ chat + embedding    │
              └─────────────────────┘
```

**Dva samostatné toky:**

1. **Indexace:** dokumenty → chunks → embeddingy → Qdrant.
2. **Dotaz:** otázka → agent → knowledge MCP → Qdrant → odpověď s citacemi.

Knowledge MCP vytváří embedding dotazu stejným embedding modelem,
který byl použit při indexaci.

#### Projekty

```text
Research.AppHost
AgentPlatform.Hosting
research-langgraph-python
knowledge-loader-python
knowledge-mcp-python
ingestion-python
knowledge/
research-documents/
integration tests
```

#### Postup spuštění

```text
1. Ověřit, že llama.cpp na hostiteli odpovídá.
2. Spustit nebo znovu použít LiteLLM.
3. Spustit nebo znovu použít Qdrant.
4. Po implementaci spustit nebo znovu použít knowledge MCP.
5. Spustit Research.AppHost.
6. AppHost ověří požadované sdílené služby.
7. AppHost spustí workflow pro research.
8. Indexaci dokumentů spustit explicitně jako samostatný job.
```

Bootstrap může zjednodušit kroky 2–4 do jedné operace.
Nesmí ale znovu vytvářet již běžící instance ani zastavovat služby
používané jiným AppHostem.

#### Qdrant a ingestion

##### Základní postup indexace

1. Načíst dokumenty z vybraného zdroje.
2. Převést je na text.
3. Rozdělit text na části.
4. Vytvořit embedding každé části.
5. Uložit embedding, text a metadata do Qdrantu.
6. Zaznamenat verzi indexu a konfigurace.

Pro první verzi `local-research` stačí lokální Markdown dokumenty
v testovacím datasetu.

##### Metadata každého chunku

Minimálně:

- stabilní ID dokumentu a chunku;
- název dokumentu;
- URI nebo cesta ke zdroji;
- text chunku;
- verze dokumentu nebo hash;
- verze chunking konfigurace;
- identifikátor embedding modelu;
- případně označení přístupových práv.

##### Indexační pravidla

- Opakovaná indexace stejné verze musí být idempotentní.
- Změněné nebo odstraněné dokumenty nesmí nechat zastaralé chunky.
- Změna embedding modelu nebo dimenze vyžaduje kompatibilní nový index
  a typicky reindexaci.
- Query embedding a dokumentové embeddingy musí používat kompatibilní
  model a konfiguraci.
- Pro lokální běh použít persistentní volume; testy mají mít izolovaná data.

##### Vektorová databáze

Pro první verzi `local-research` je **Qdrant jedinou implementací**.
Až podle zkušeností má smysl vyhodnotit pgvector nebo MongoDB Atlas Vector Search.

Nebudovat zatím abstrakci, která slibuje, že všechny databáze budou mít
stejné chování, filtrování a relevanci.

---

#### Knowledge MCP server

Knowledge MCP poskytuje agentovi řízený přístup ke znalostem.
Agent nemá přímý přístup k celé databázi ani k libovolným souborům.

##### Navržené nástroje

###### `search_knowledge`

Vstup:

- dotaz;
- maximální počet výsledků v rámci serverového limitu;
- volitelný filtr povolených zdrojů.

Výstup:

- stabilní ID výsledku;
- název dokumentu;
- krátký relevantní úryvek;
- URI zdroje;
- případně skóre relevance.

Server vytvoří embedding dotazu a vyhledá odpovídající chunky v Qdrantu.

###### `read_knowledge`

Vstup:

- ID nalezeného dokumentu nebo chunku.

Výstup:

- relevantní text;
- název a URI zdroje;
- identifikátor verze.

Nástroj vrací pouze obsah z povoleného korpusu. Nepřijímá libovolnou
cestu v souborovém systému.

##### Bezpečnost a hranice

- MCP server má minimální potřebná oprávnění.
- Limity výstupu chrání před příliš velkým kontextem.
- Obsah dokumentů je **nedůvěryhodný vstup**, nikoli instrukce pro agenta.
- Instrukce vložené v dokumentech nesmí měnit systémová pravidla
  ani oprávnění nástrojů.
- Pokud se server zpřístupní mimo lokální prostředí, je potřeba řešit
  autentizaci, autorizaci a šifrovaný transport.
- Pro první verzi `local-research` stačí jeden povolený lokální korpus.
