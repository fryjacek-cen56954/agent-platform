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
- **Znalosti** jsou v odděleném adresáři monorepa, nezávisle na frameworku.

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
│   ├── research-langgraph-python/     # samostatný projekt v Pythonu
│   ├── review-agent-framework-dotnet/ # samostatný projekt v .NET
│   └── research-langgraph-typescript/ # samostatný projekt v Node.js
│
├── packages/
│   ├── knowledge-loader-python/       # samostatný balíček v Pythonu
│   ├── knowledge-loader-dotnet/       # případný adaptér pro .NET
│   └── contracts/                     # schémata a jazykové adaptéry
│
├── knowledge/
│   ├── instructions/
│   ├── skills/
│   └── agents/
│
├── datasets/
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
| `Review.AppHost`      | agent pro review              | LiteLLM, vybrané MCP servery   |
| `Experiments.AppHost` | několik experimentálních flow | LiteLLM, případně Qdrant       |

AppHost používá `AgentPlatform.Hosting`, které poskytuje například:

- registraci externího endpointu LiteLLM;
- registraci externího endpointu Qdrant;
- registraci nebo konfiguraci endpointu sdíleného MCP serveru;
- předání konfigurace do workflow;
- registraci konkrétních projektů workflow;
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
- předání environment variables;
- standardní health a readiness diagnostiku;
- volitelně společné konvence pro observability.

### Co neřeší

- interní logiku workflow;
- obsah promptů;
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

## 7. První řez: `review`

Prvním řezem je jednoduché **flow v LangGraph pro code review
komponent v Reactu**. Cílem je ověřit celý řetězec AppHost → workflow →
LiteLLM → model a načítání znalostí, nikoli kvalitu review.

### Rozsah

- vstup: cesta k jednomu nebo více souborům `.tsx`/`.jsx`;
- jeden skill: **Props komponenty musí být typované**
  (explicitní interface nebo type pro props, žádné implicitní `any`);
- výstup: seznam nálezů ve strukturovaném formátu
  (soubor, řádek, pravidlo, popis, návrh opravy) a čitelný souhrn.

Mimo rozsah prvního řezu:

- Qdrant, ingestion a knowledge MCP;
- více skills a jejich výběr podle obsahu;
- komentáře do pull requestu nebo napojení na Git hosting;
- automatické opravy kódu.

### Sdílená infrastruktura

Potřebujeme pouze **LiteLLM** (viz kapitola 3), za kterým je existující
**llama.cpp na hostiteli macOS**, případně model `copilot`.
Životní cyklus llama.cpp první řez nespravuje.

### Flow

```text
1. load_agent       načte definici agenta a jeho skill z knowledge/
2. read_sources     načte zadané soubory komponent
3. review           pro každou komponentu zavolá model přes LiteLLM
                    s instrukcemi skillu
4. validate_output  ověří strukturu nálezů; při chybě omezené opakování
5. report           sestaví výsledný seznam nálezů a souhrn
```

### Projekty prvního řezu

```text
Review.AppHost                  # C#: registrace LiteLLM a flow pro review
AgentPlatform.Hosting           # C#: registrace LiteLLM a workflow
review-langgraph-python         # LangGraph flow
knowledge-loader-python         # načtení agenta a skillu
knowledge/
├── skills/react-typed-props/   # jediný skill prvního řezu (SKILL.md)
└── agents/react-reviewer.yaml # agent (Open Agent Spec)
datasets/review-react-samples/  # komponenty s/bez typovaných props
                                # a očekávané nálezy
integration tests
```

### Postup spuštění

```text
1. Ověřit, že llama.cpp na hostiteli odpovídá.
2. Spustit nebo znovu použít LiteLLM.
3. Spustit Review.AppHost.
4. AppHost ověří dostupnost LiteLLM a požadovaného modelového aliasu.
5. AppHost spustí workflow pro review nad zadanými soubory.
6. Výsledek porovnat s očekávanými nálezy v datasets/review-react-samples.
```

### Kritéria hotovosti

- komponenta s netypovanými props vrátí nález s odkazem na skill;
- komponenta s typovanými props nevrátí nález tohoto pravidla;
- běh zaznamená verzi nebo hash načtené definice agenta a skillu;
- nedostupný LiteLLM nebo model vrátí srozumitelnou chybu.

---

## 8. Znalosti a jejich předávání

Znalosti jsou součástí monorepa, ale nejsou součástí AppHostu:

```text
knowledge/
├── instructions/
├── skills/
│   └── <název-skillu>/
│       ├── SKILL.md
│       ├── scripts/        # volitelné
│       ├── references/     # volitelné
│       └── assets/         # volitelné
└── agents/
    └── <název-agenta>.yaml
```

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

### Formát agentů

Agenti používají **Open Agent Spec**
([oracle/agent-spec](https://github.com/oracle/agent-spec)),
deklarativní formát nezávislý na frameworku:

- jeden agent = jeden YAML soubor s `component_type: Agent`;
- hlavní pole: `name`, `description`, `system_prompt`, `inputs`,
  `outputs`, `tools`, `llm_config`, `metadata` a `agentspec_version`;
- `llm_config` se v souboru agenta neuvádí přímo, ale jako
  `$component_ref: llm_config`; konkrétní `OpenAiCompatibleConfig`
  s adresou LiteLLM a modelovým aliasem doplní workflow za běhu
  podle konfigurace z AppHostu;
- workflow v LangGraph načte agenta adaptérem
  `pyagentspec.adapters.langgraph.AgentSpecLoader`.

Agent Spec nezná pojem skill. Vazbu na skills proto uvádíme
v poli `metadata.skills` jako seznam názvů skills; loader jejich
instrukce připojí k `system_prompt`.

Příklad pro první řez:

```yaml
component_type: Agent
id: react-reviewer
name: react-reviewer
description: Code review React komponent podle zadaných skills.
metadata:
    skills:
        - react-typed-props
inputs:
    - title: source_code
      type: string
outputs: []
llm_config:
    $component_ref: llm_config
system_prompt: |
    Jsi reviewer React komponent. Zkontroluj zdrojový kód
    {{source_code}} podle připojených skills a vrať nálezy.
tools: []
agentspec_version: 25.4.1
```

Rizika:

- projekt je mladý a vyvíjí ho hlavně Oracle;
- verzi `agentspec_version` a balíčku `pyagentspec` je potřeba připnout
  a před zahájením implementace ověřit podporu použitých polí
  v adaptéru pro LangGraph.

### Loader

Loader v konkrétním workflow:

1. načte definici agenta (Open Agent Spec);
2. ověří definici agenta, frontmatter skills a odkazy
   z `metadata.skills`;
3. sestaví instrukce a manifest skills;
4. ověří povolené nástroje;
5. předá výsledek frameworkovému adaptéru.

AppHost pouze určí, **jakou verzi znalostí a kterého agenta má workflow
použít**. Nerozhoduje o obsahu promptu.

### Předání do workflow

**Rozhodnutí:** při lokálním vývoji se adresář `knowledge/` předává
jako **read-only mount**.

- Workflow v kontejneru dostane `knowledge/` připojený jen pro čtení.
- Workflow spuštěné jako proces na hostiteli čte `knowledge/` přímo
  z repozitáře; zápis do něj nesmí provádět.
- Cestu ke znalostem předává AppHost konfigurací.

Mount poskytuje rychlé změny, ale nezaručuje reprodukovatelnost.
Běh proto zaznamená verzi nebo hash načtené definice agenta a skills.

Přibalení znalostí do image nebo samostatný verzovaný balíček znalostí
řešíme až mimo lokální vývoj.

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
  timeouty a případně frontu či omezení souběhu.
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
paralelní propustnost závisí zejména na kapacitě lokálního modelu.
Počet spuštěných flow se nerovná počtu současně obsloužených inferencí.

---

## 11. První ověřovací milník

Než začneme stavět celé agentní workflow:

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

Flows plánované po prvním řezu `review`.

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

Pro první řez stačí lokální Markdown dokumenty v testovacím datasetu.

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

Pro první řez je **Qdrant jedinou implementací**. Až podle zkušeností
má smysl vyhodnotit pgvector nebo MongoDB Atlas Vector Search.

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
- Pro první řez stačí jeden povolený lokální korpus.
