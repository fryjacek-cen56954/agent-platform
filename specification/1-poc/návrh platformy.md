# Návrh Aspire pro modulární agentní platformu

## 1. Základní princip

Platforma bude jedno monorepo se samostatnými projekty v různých jazycích.

- **Aspire AppHosty v C#** skládají konkrétní aplikace a agentní flows.
- **AgentPlatform.Hosting** obsahuje znovupoužitelnou registraci a
  konfiguraci komponent pro AppHosty.
- **Sdílené služby** běží jednou v kontejnerech Podmanu a více AppHostů
  se k nim připojuje.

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
│   └── shared-services/               # konfigurace sdílených MCP serverů
│
├── services/
│   ├── knowledge-mcp-python/          # samostatný projekt v Pythonu
│   ├── jira-mcp-typescript/           # samostatný projekt v Node.js
│   └── ingestion-python/              # samostatný projekt v Pythonu
```

Konkrétní podoba projektu závisí na jazyce:

- .NET: `.csproj` a vlastní závislosti;
- Python: `pyproject.toml` a lockfile;
- Node.js: `package.json` a lockfile;

**Referencování projektu do AppHostu nemusí být vždy `ProjectReference` z .NET.**
Projekty v .NET lze napojit jako projekty .NET; Python, Node.js a další
komponenty se podle potřeby registrují jako aplikace nebo image.
Důležitý je společný kontrakt registrace, nikoli stejný formát projektu.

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
- Společný příkaz nebo skript pro lokální prostředí zajistí spuštění
  požadovaných služeb přes jejich vlastníka.
- AppHost při startu ověří dostupnost služeb, které vyžaduje.
- Vypnutí AppHostu nezastaví LiteLLM.

### Pravidla startu

1. Vývojář nebo společný bootstrap spustí požadovanou infrastrukturu.
2. Pokud již běží správná instance, znovu ji nevytváří.
3. Bootstrap vyčká na její připravenost, případně vrátí chybu.
4. AppHost ověří dostupnost požadovaných endpointů.

### Co přesně ověřovat

| Služba  | Minimální kontrola     | Silnější kontrola připravenosti                              |
| ------- | ---------------------- | ------------------------------------------------------------ |
| LiteLLM | HTTP endpoint odpovídá | požadovaný alias existuje; zvlášť ověřit dostupnost backendu |

## 4. Více Aspire AppHostů

Každý AppHost je samostatný projekt v C# a vybírá vlastní kombinaci
agentních flows a dalších komponent.

AppHost používá feature `AgentPlatform.Hosting`, které poskytuje například:

- registraci externího endpointu LiteLLM;
- registraci nebo konfiguraci endpointu sdíleného MCP serveru;
- předání konfigurace do workflow;
- registraci konkrétních projektů workflow;
- společná pravidla health checků a pojmenování.

**Důležité:** znovupoužitelná registrace externí služby neznamená,
že každý AppHost službu vytváří. Registrace v tomto případě znamená
zejména konfiguraci endpointu, předání závislostí a diagnostiku.

---

## 5. AgentPlatform.Hosting

`AgentPlatform.Hosting` je knihovna pro .NET používaná více AppHosty.

```text
AgentPlatform.Hosting/
├── SharedServices/
│   ├── LiteLlmRegistration.cs
│   ├── QdrantRegistration.cs
│   └── KnowledgeMcpRegistration.cs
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

- spouštění nebo zastavování sdílených služeb každým AppHostem;
- vlastnictví konfigurace Compose pro LiteLLM;

Pro projekty v různých jazycích je potřeba rozhodnout, zda je AppHost v lokálním
vývoji spustí jako lokální proces, nebo jako vlastní kontejner.
V obou případech musí dostat správné endpointy pro své prostředí.

---

## 6. Síť a endpointy

Nejdůležitější je rozlišit, **odkud se klient připojuje**:

| Klient                        | Typická síťová situace                      |
| ----------------------------- | ------------------------------------------- |
| AppHost na hostiteli macOS    | může používat port publikovaný na hostitele |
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

## 9. Musí AppHost běžet v DevContaineru?

**Nemusí.** AppHost běží **na hostiteli macOS**.

```text
hostitel macOS
├── Aspire AppHost
├── llama.cpp
└── virtuální stroj Podmanu
    ├── LiteLLM
    └── případně další kontejnery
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
- **Logy a traces:** používat identifikátor běhu, workflow a AppHostu.
- **Životní cyklus:** zastavení jednoho AppHostu nesmí vypnout
  infrastrukturu používanou ostatními.

Spustit více flow současně je technicky možné, ale jejich skutečná
paralelní propustnost závisí na kapacitě a limitech použitého modelu.
Počet spuštěných flow se nerovná počtu současně obsloužených inferencí.

---

## 11. Ověřovací milník sdílené infrastruktury

Úplné ověření sdílené infrastruktury:

1. Existující Compose pro LiteLLM se spustí nebo znovu použije.
2. AppHost pozná nedostupný LiteLLM a zobrazí srozumitelnou chybu.
3. Ověří se přístup z hostitele i z kontejneru s workflow.
4. Funkční je AppHost na hostiteli macOS.
