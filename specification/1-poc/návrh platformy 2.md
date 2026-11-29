# Návrh Aspire pro modulární agentní platformu

## 1. Základní princip

Platforma bude jedno monorepo se samostatnými projekty v různých jazycích.

- **C# Aspire AppHosty** skládají konkrétní aplikace a agentní flows.
- **AgentPlatform.Hosting** obsahuje znovupoužitelnou registraci a
  konfiguraci komponent pro AppHosty.
- **Sdílené služby** běží jednou v Podman kontejnerech a více AppHostů
  se k nim připojuje.
- **Workflow a služby** mohou být v C#/.NET, TypeScriptu/Node.js
  nebo Pythonu.
- **Znalosti** jsou v odděleném adresáři monorepa, nezávisle na frameworku.

Existující Podman Compose konfigurace pro LiteLLM zůstává zachována.
LiteLLM používá již existující llama.cpp na hostiteli macOS.
**Nenasazujeme Ollamu ani další model server.**

---

## 2. Struktura monorepa

```text
agent-platform/
├── apphosts/
│   ├── Research.AppHost/              # C#: research flows
│   ├── Review.AppHost/                # C#: review flows
│   └── Experiments.AppHost/           # C#: experimenty
│
├── hosting/
│   └── AgentPlatform.Hosting/         # C#: opakovaná registrace komponent
│
├── infrastructure/
│   ├── litellm/                       # existující Podman Compose + config
│   ├── qdrant/                        # definice sdíleného Qdrantu
│   └── shared-services/               # konfigurace sdílených MCP serverů
│
├── services/
│   ├── knowledge-mcp-python/          # samostatný Python projekt
│   ├── jira-mcp-typescript/           # samostatný Node.js projekt
│   └── ingestion-python/              # samostatný Python projekt
│
├── workflows/
│   ├── research-langgraph-python/     # samostatný Python projekt
│   ├── review-agent-framework-dotnet/ # samostatný .NET projekt
│   └── research-langgraph-typescript/ # samostatný Node.js projekt
│
├── packages/
│   ├── knowledge-loader-python/       # samostatný Python balíček
│   ├── knowledge-loader-dotnet/       # případný .NET adaptér
│   └── contracts/                     # schémata a jazykové adaptéry
│
├── knowledge/
│   ├── instructions/
│   ├── skills/
│   ├── agents/
│   └── profiles/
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

**Referencování projektu do AppHostu nemusí být vždy `.NET ProjectReference`.**
.NET projekty lze napojit jako .NET projekty; Python, Node.js a další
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

- Existující LiteLLM Compose zůstává zdrojem pravdy pro LiteLLM.
- Qdrant spravuje samostatná definice sdílené infrastruktury.
- Shared MCP servery se k infrastruktuře přidají, až budou potřeba.
- Společný příkaz nebo skript pro lokální prostředí zajistí spuštění
  požadovaných služeb přes jejich vlastníka.
- AppHost při startu ověří dostupnost služeb, které vyžaduje.
- Vypnutí AppHostu nezastaví LiteLLM, Qdrant ani sdílené MCP servery.

Skript musí používat **stabilní identitu projektů a služeb** v Compose,
nikoli pouze zjištění, že na nějakém portu odpovídá proces. Volání
`up` je potřeba navrhnout jako opakovatelnou operaci nad stejným
Compose projektem a ověřit jeho chování s konkrétním Podman providerem.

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
| MCP server | HTTP endpoint odpovídá | MCP handshake a dostupnost požadovaných nástrojů             |

Pouhé **alive** neprokazuje, že je stažený model, vytvořený index
nebo dostupný backend llama.cpp. Proto rozlišujeme:

- **liveness:** proces/služba odpovídá;
- **readiness:** služba je připravená na požadovaný provoz;
- **funkční smoke test:** skutečný zkušební dotaz, například v CI
  nebo při cílené diagnostice.

---

## 4. Více Aspire AppHostů

Každý AppHost je samostatný C# projekt a vybírá vlastní kombinaci
agentních flows a dalších komponent.

### Příklad

| AppHost               | Workflow                      | Sdílené služby                 |
| --------------------- | ----------------------------- | ------------------------------ |
| `Research.AppHost`    | LangGraph research            | LiteLLM, Qdrant, knowledge MCP |
| `Review.AppHost`      | review agent                  | LiteLLM, vybrané MCP servery   |
| `Experiments.AppHost` | několik experimentálních flow | LiteLLM, případně Qdrant       |

AppHost používá `AgentPlatform.Hosting`, které poskytuje například:

- registraci externího LiteLLM endpointu;
- registraci externího Qdrant endpointu;
- registraci nebo konfiguraci sdíleného MCP endpointu;
- předání konfigurace do workflow;
- registraci konkrétních workflow projektů;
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
      profile = local-research
  )
```

Skutečné Aspire API a health-check mechanismus je potřeba vybrat
podle použité verze Aspire.

---

## 5. AgentPlatform.Hosting

`AgentPlatform.Hosting` je .NET knihovna používaná více AppHosty.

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
- vlastnictví LiteLLM Compose konfigurace;
- univerzální abstrakci všech databází a agentních frameworků.

Pro polyglot projekty je potřeba rozhodnout, zda je AppHost v lokálním
vývoji spustí jako lokální proces, nebo jako vlastní kontejner.
V obou případech musí dostat správné endpointy pro své prostředí.

---

## 6. Síť a endpointy

Nejdůležitější je rozlišit, **odkud se klient připojuje**:

| Klient                       | Typická síťová situace                     |
| ---------------------------- | ------------------------------------------ |
| AppHost na macOS hostiteli   | může používat hostitelský publikovaný port |
| Workflow v kontejneru        | jeho `localhost` je daný kontejner         |
| DevContainer                 | jeho `localhost` je DevContainer           |
| Kontejner v jiné Podman síti | nemusí vidět DNS jména z první sítě        |

Doporučený návrh:

- externí endpointy předávat konfigurací;
- pro klienty v kontejnerech použít společnou Podman síť
  se stabilními názvy: agent-platform-shared;
- ověřit přístup z LiteLLM kontejneru k llama.cpp na macOS;
- nepublikovat služby zbytečně do veřejné sítě;
- vypisovat do diagnostiky používané endpointy bez tajných údajů.

Konkrétní hostitelské jméno pro přístup z Podman VM na macOS
závisí na nastavení a verzi Podmanu. Nepředpokládat, že `localhost`
nebo jedno pevné jméno bude fungovat ve všech prostředích.

Pokud některé AppHosty spouštějí workflow jako proces a jiné jako
kontejner, může stejná služba potřebovat různé adresy podle místa klienta.

---

## 7. První řez: `local-research`

### Sdílená infrastruktura

Na začátku startujeme pouze:

1. **LiteLLM** pomocí existující Podman Compose konfigurace.
2. **Qdrant** pomocí samostatné definice sdílené infrastruktury.

Za LiteLLM je existující **llama.cpp na hostiteli macOS**.
Jeho životní cyklus první řez nespravuje.

Knowledge MCP server přidáme až po jeho implementaci; pak bude
sdílenou službou spravovanou stejným principem jako ostatní MCP servery.

### Projekty prvního řezu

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

### Postup spuštění

```text
1. Ověřit, že llama.cpp na hostiteli odpovídá.
2. Spustit nebo znovu použít LiteLLM.
3. Spustit nebo znovu použít Qdrant.
4. Po implementaci spustit nebo znovu použít knowledge MCP.
5. Spustit Research.AppHost.
6. AppHost ověří požadované sdílené služby.
7. AppHost spustí research workflow.
8. Indexaci dokumentů spustit explicitně jako samostatný job.
```

Bootstrap může zjednodušit kroky 2–4 do jedné operace.
Nesmí ale znovu vytvářet již běžící instance ani zastavovat služby
používané jiným AppHostem.

---

## 8. Znalosti a jejich předávání

Znalosti jsou součástí monorepa, ale nejsou součástí AppHostu:

```text
knowledge/
├── instructions/
├── skills/
├── agents/
└── profiles/
```

Loader v konkrétním workflow:

1. načte agentní profil;
2. ověří jeho schéma a odkazy;
3. sestaví instrukce a manifest skills;
4. ověří povolené nástroje;
5. předá výsledek frameworkovému adaptéru.

AppHost pouze určí, **jakou verzi znalostí a který profil má workflow
použít**. Nerozhoduje o obsahu promptu.

### Předání do workflow

Možnosti:

- při lokálním vývoji read-only mount adresáře `knowledge/`;
- pro reprodukovatelný image přibalení konkrétní verze znalostí;
- později samostatný verzovaný balíček znalostí.

Vývojový mount poskytuje rychlé změny, ale nezaručuje reprodukovatelnost.
Běh by proto měl zaznamenat verzi nebo hash načteného manifestu.

---

## 9. Musí AppHost běžet v DevContaineru?

**Nemusí.** DevContainer a AppHost řeší odlišné problémy:

- DevContainer sjednocuje vývojové nástroje a závislosti.
- AppHost skládá a spouští aplikaci.

Dají se provozovat společně, ale jeden nevyžaduje druhý.

### Varianta A: AppHost na macOS hostiteli

```text
macOS host
├── Aspire AppHost
├── llama.cpp
└── Podman machine
    ├── LiteLLM
    ├── Qdrant
    └── případně workflow kontejnery

DevContainer: vývoj a nástroje, případně samostatně
```

**Výhody:**

- jednodušší přístup k Podman klientovi a jeho konfiguraci;
- méně vrstev mezi AppHostem a hostitelským llama.cpp;
- jednodušší řešení některých cest a bind mountů;
- méně problémů s předáváním Podman socketu do DevContaineru.

**Nevýhody:**

- na hostiteli musí být správná verze .NET SDK a Aspire nástrojů;
- rozdíly v hostitelském prostředí mohou snižovat reprodukovatelnost;
- část vývoje a spouštění může probíhat mimo DevContainer.

### Varianta B: AppHost uvnitř DevContaineru

```text
macOS host
├── llama.cpp
└── Podman machine
    ├── DevContainer
    │   └── Aspire AppHost
    ├── LiteLLM
    ├── Qdrant
    └── případně workflow kontejnery
```

**Výhody:**

- sjednocené verze .NET SDK, Aspire CLI a dalších nástrojů;
- jednodušší onboarding, pokud je prostředí dobře připravené;
- méně nástrojů instalovaných přímo na hostiteli.

**Nevýhody:**

- složitější přístup AppHostu k Podman runtime;
- je nutné správně předat socket, klienta a oprávnění;
- cesty uvnitř DevContaineru nemusí odpovídat cestám, které Podman
  potřebuje pro bind mounty;
- složitější networking mezi DevContainerem, Podman VM a macOS;
- přístup ke container socketu poskytuje významná oprávnění;
- konfigurace závisí na konkrétním DevContainer klientovi a Podman setupu.

### Doporučení

Pro tento první řez bych začal **AppHostem na macOS hostiteli**.
Je to jednodušší vzhledem k existujícímu llama.cpp a Podman Compose.

DevContainer lze používat pro vývoj jednotlivých projektů. Spouštění
AppHostu uvnitř DevContaineru je pozdější alternativa, pokud přínos
jednotného prostředí převáží složitost Podman socketu, sítí a cest.

---

## 10. Lze spustit více agentních flows najednou?

**Ano.** Jsou dvě nezávislé možnosti:

### Více flows v jednom AppHostu

```text
Research.AppHost
├── research-flow-a
├── research-flow-b
└── evaluation-flow
```

AppHost zaregistruje více workflow projektů nebo více instancí jednoho
workflow s odlišnou konfigurací a agentními profily.

### Více AppHostů současně

```text
Research.AppHost ──┐
Review.AppHost ────┼──▶ sdílené LiteLLM, Qdrant a MCP
Experiments.AppHost┘
```

Každý AppHost vlastní své workflow resources. Sdílené služby spravuje
nezávislá infrastruktura.

### Co musí být vyřešeno

- **Porty:** dynamické nebo odlišné hostitelské porty pro AppHosty,
  dashboardy a workflow služby.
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

1. Existující LiteLLM Compose se spustí nebo znovu použije.
2. Qdrant se spustí nebo znovu použije bez duplicit.
3. Dva AppHosty současně vidí stejné instance služeb.
4. Zastavení jednoho AppHostu ponechá sdílené služby v běhu.
5. AppHost pozná nedostupný LiteLLM, Qdrant i backend modelu
   a zobrazí srozumitelnou chybu.
6. Ověří se přístup z hostitele i z workflow kontejneru.
7. Dva jednoduché flows provedou souběžně požadavky přes LiteLLM.
8. Ověří se chování při souběžném startu infrastruktury.
9. Data Qdrantu přežijí restart podle zvolené volume politiky.
10. DevContainer zůstává volitelný; funkční je nejprve hostitelský AppHost.
