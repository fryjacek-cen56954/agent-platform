# Návrh platformy pro custom agentní workflows

## 1. Doporučení: modulární monorepo

Začal bych **modulárním monorepem**, ve kterém jsou jednotlivé služby,
workflow a znalosti oddělené, ale mohou se měnit společně.

```text
agent-platform/
├── apphost/                  # Aspire: skládání prostředí
├── services/
│   ├── llm-gateway/          # Konfigurace LiteLLM
│   ├── mcp-knowledge/        # Vyhledávání a čtení znalostí
│   └── ingestion/            # Příprava a indexace dokumentů
├── workflows/
│   └── research-langgraph/   # Python workflow
├── knowledge/
│   ├── instructions/         # Pravidla a role
│   ├── skills/               # Znovupoužitelné postupy
│   ├── agents/               # Deklarativní definice agentů
│   └── profiles/             # Sady pro konkrétní použití
├── packages/
│   ├── knowledge-loader/     # Validace a sestavení konfigurace
│   └── contracts/            # Sdílená schémata
├── datasets/
│   ├── documents/            # Testovací dokumenty
│   └── evaluations/          # Evaluační scénáře
├── tests/
│   ├── integration/
│   └── e2e/
└── .devcontainer/
```

Samostatný projekt neznamená nutně samostatný repozitář.
MCP server a workflow mohou mít vlastní závislosti, image a testy,
ale sdílet jeden repozitář a CI.

Rozdělení do více repozitářů má smysl například při:

- rozdílných přístupových právech;
- různých vlastnících komponent;
- nezávislém release cyklu;
- sdílení komponent mezi více týmy.

---

## 2. Cíl prvního řezu: `local-research`

První řez má ověřit celý tok od otázky po odpověď s citacemi:

> Uživatel položí otázku. Agent podle nakonfigurovaných instrukcí
> vyhledá relevantní lokální dokumenty přes MCP, přečte jejich obsah
> a vytvoří odpověď s odkazy na zdroje.

### Součásti

| Komponenta           | Odpovědnost                                            |
| -------------------- | ------------------------------------------------------ |
| Aspire AppHost       | Sestavení a spuštění prostředí                         |
| DevContainer         | Vývojové nástroje a konzistentní prostředí             |
| LiteLLM              | Jednotný endpoint pro modely                           |
| Lokální model server | Inference chatovacího a embedding modelu               |
| Qdrant               | Uložení a vyhledávání embeddingů                       |
| Ingestion            | Načtení, rozdělení a indexace dokumentů                |
| Knowledge MCP        | Vyhledání a zpřístupnění dokumentů agentovi            |
| Knowledge loader     | Načtení a validace profilů, agentů, instrukcí a skills |
| LangGraph workflow   | Řízení výzkumného workflow                             |
| Testy a evaluace     | Ověření technického i kvalitativního chování           |

### Co není cílem prvního řezu

- Více vektorových databází.
- Automatický fallback do cloudu.
- Více agentních frameworků v produkčním toku.
- Obecná platforma pro libovolné workflow.
- Komplikované uživatelské rozhraní.
- Automatické spouštění skriptů ze skills.

Cílem je malý systém, který funguje end-to-end a má jasné hranice.

---

## 3. Přehled architektury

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

---

## 4. Aspire, Podman a DevContainer

### Rozdělení odpovědností

**DevContainer:**

- Python a jeho vývojové nástroje;
- .NET SDK a Aspire CLI;
- případně TypeScript/Node.js pro MCP servery;
- klient Podmanu a další vývojové nástroje;
- připojení k workspace.

**Aspire AppHost:**

- registrace LiteLLM, model serveru, Qdrantu a MCP serveru;
- spuštění LangGraph workflow;
- předání endpointů a konfigurace mezi službami;
- health checky, logy a pozorovatelnost;
- volba profilu `local-research`.

**Podman:**

- běh OCI kontejnerů;
- sítě a volumes;
- případně Compose provider pro publikovaný Compose deployment.

### Důležitá rozhodnutí

- AppHost je hlavní definice služeb.
- Nepřidávat souběžně ručně spravovaný Compose pro stejné služby.
- Aspire může vygenerovat Compose jako deployment artefakt.
- Vynutit Podman runtime konfigurací místo spoléhání na autodetekci.
- Ověřit přístup z DevContaineru k Podman socketu a vývojovému workspace.
- Počítat s tím, že přístup k Podman socketu je privilegovaný přístup
  k danému container runtime.
- Ověřit networking: `localhost` z kontejneru není automaticky host
  ani jiný kontejner.
- Připnout verze image a závislostí.

> Alternativa: při problémech s Podman socketem může AppHost běžet
> na hostiteli a DevContainer používat pouze pro vývoj. Jde o rozhodnutí,
> které je vhodné ověřit hned na začátku.

Dokumentace: [Aspire a Docker Compose / Podman](https://aspire.dev/deployment/docker-compose/).

---

## 5. Lokální modely a LiteLLM

### Doporučené role modelů

| Alias                | Účel                               |
| -------------------- | ---------------------------------- |
| `research-chat`      | Agentní odpovědi a volání nástrojů |
| `research-embedding` | Embedding dokumentů a dotazů       |

Aliasy používá workflow a ingestion. Konkrétní modely jsou nastavené
v LiteLLM a lze je změnit bez přepisování workflow.

### Lokální inference

Jako první model server lze použít například Ollama:

- chatovací model musí zvládat použité volání nástrojů;
- embedding model musí být dostupný přes zvolenou integraci;
- modely musí být před spuštěním stažené nebo musí být jejich
  dostupnost zřetelně ověřena;
- výběr závisí na dostupné RAM, GPU a požadované kvalitě.

Není nutné předpokládat, že jeden model je vhodný současně pro chat
i embeddingy.

### LiteLLM

LiteLLM poskytuje společný endpoint nad lokálními i případně
cloudovými modely.

Pro první řez:

- používat pouze lokální modely;
- nakonfigurovat pevné aliasy;
- otestovat chat, tool calling a embedding endpoint;
- nastavit timeouty a limity;
- nevypisovat citlivý obsah promptů do běžných logů.

Cloudové modely přidat až jako explicitní profil.
**Automatický fallback do cloudu nesmí být výchozí**, protože může
odeslat interní data mimo lokální prostředí.

Dokumentace: [LiteLLM Proxy](https://docs.litellm.ai/docs/proxy/quick_start).

---

## 6. Qdrant a ingestion

### Základní postup indexace

1. Načíst dokumenty z vybraného zdroje.
2. Převést je na text.
3. Rozdělit text na části.
4. Vytvořit embedding každé části.
5. Uložit embedding, text a metadata do Qdrantu.
6. Zaznamenat verzi indexu a konfigurace.

Pro první řez stačí lokální Markdown dokumenty v testovacím datasetu.

### Metadata každého chunku

Minimálně:

- stabilní ID dokumentu a chunku;
- název dokumentu;
- URI nebo cesta ke zdroji;
- text chunku;
- verze dokumentu nebo hash;
- verze chunking konfigurace;
- identifikátor embedding modelu;
- případně označení přístupových práv.

### Indexační pravidla

- Opakovaná indexace stejné verze musí být idempotentní.
- Změněné nebo odstraněné dokumenty nesmí nechat zastaralé chunky.
- Změna embedding modelu nebo dimenze vyžaduje kompatibilní nový index
  a typicky reindexaci.
- Query embedding a dokumentové embeddingy musí používat kompatibilní
  model a konfiguraci.
- Pro lokální běh použít persistentní volume; testy mají mít izolovaná data.

### Vektorová databáze

Pro první řez je **Qdrant jedinou implementací**. Až podle zkušeností
má smysl vyhodnotit pgvector nebo MongoDB Atlas Vector Search.

Nebudovat zatím abstrakci, která slibuje, že všechny databáze budou mít
stejné chování, filtrování a relevanci.

---

## 7. Knowledge MCP server

Knowledge MCP poskytuje agentovi řízený přístup ke znalostem.
Agent nemá přímý přístup k celé databázi ani k libovolným souborům.

### Navržené nástroje

#### `search_knowledge`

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

#### `read_knowledge`

Vstup:

- ID nalezeného dokumentu nebo chunku.

Výstup:

- relevantní text;
- název a URI zdroje;
- identifikátor verze.

Nástroj vrací pouze obsah z povoleného korpusu. Nepřijímá libovolnou
cestu v souborovém systému.

### Bezpečnost a hranice

- MCP server má minimální potřebná oprávnění.
- Limity výstupu chrání před příliš velkým kontextem.
- Obsah dokumentů je **nedůvěryhodný vstup**, nikoli instrukce pro agenta.
- Instrukce vložené v dokumentech nesmí měnit systémová pravidla
  ani oprávnění nástrojů.
- Pokud se server zpřístupní mimo lokální prostředí, je potřeba řešit
  autentizaci, autorizaci a šifrovaný transport.
- Pro první řez stačí jeden povolený lokální korpus.

---

## 8. Znalosti, agenti a loader

### Struktura

```text
knowledge/
├── instructions/
│   ├── base.md
│   └── research.md
├── skills/
│   └── evidence-research/
│       ├── SKILL.md
│       └── references/
│           └── citations.md
├── agents/
│   └── researcher.yaml
└── profiles/
    └── local-research.yaml
```

### Odpovědnosti

| Typ          | Účel                                                         |
| ------------ | ------------------------------------------------------------ |
| Instructions | Vždy platná pravidla a základní role                         |
| Skill        | Postup použitelný pro konkrétní typ úlohy                    |
| Agent        | Deklarace role, modelu a schopností                          |
| Profil       | Výběr agenta a dostupných prostředků pro konkrétní prostředí |
| Loader       | Validace a sestavení konfigurace                             |
| Adaptér      | Převod výsledku pro konkrétní framework                      |

### Ukázka profilu

Následující YAML je **návrh vlastního formátu**, nikoli existující
standard nebo hotová konfigurace konkrétní knihovny:

```yaml
api_version: "1"
name: local-research
agent: researcher

instructions:
    - base
    - research

skills:
    - evidence-research

models:
    chat: research-chat
    embeddings: research-embedding

tools:
    - server: knowledge
      allowed:
          - search_knowledge
          - read_knowledge

limits:
    max_workflow_steps: 12
    max_search_results: 5
```

Připojovací adresy a tajné údaje do takového profilu nepatří.
Předává je prostředí přes konfiguraci a Aspire.

### Co loader dělá

1. Načte profil a definici agenta.
2. Ověří schéma a verzi formátu.
3. Vyřeší odkazy na instrukce a skills.
4. Zkontroluje duplicity, chybějící soubory a nepovolené cesty.
5. Sestaví instrukce v předem definovaném pořadí.
6. Připraví manifest dostupných skills a povolených nástrojů.
7. Vytvoří deterministický výstup a identifikátor jeho verze.
8. Předá výsledek adaptéru pro LangGraph.

Příklad pořadí:

```text
základní pravidla → pravidla prostředí → role agenta → instrukce úlohy
```

Pořadí musí být zdokumentované. Konflikty pravidel je lepší hlásit
nebo výslovně řešit než tiše přepisovat.

### Skills a progressive disclosure

Jako základ skill formátu lze použít otevřenou specifikaci
[Agent Skills](https://agentskills.io/specification):

- při startu načíst metadata dostupných skills;
- kompletní instrukce skillu načíst, až když je potřeba;
- další reference načítat samostatně podle potřeby.

Pro první řez může být `evidence-research` aktivní vždy pro daného
agenta. Dynamický výběr více skills lze přidat později.

**Přenositelnost obsahu neznamená automaticky přenositelnost runtime.**
Adaptéry pro LangGraph a jiné frameworky mohou skills načítat jinak.

Skripty ve skills se v prvním řezu automaticky nespouštějí.

---

## 9. LangGraph workflow

### Minimální tok

```text
START
  │
  ▼
Načtení profilu a sestavení agenta
  │
  ▼
Přijetí otázky
  │
  ▼
Vyhledání zdrojů přes knowledge MCP
  │
  ▼
Načtení relevantních zdrojů
  │
  ▼
Vytvoření odpovědi a citací
  │
  ▼
Kontrola výstupu
  │
  ▼
END
```

V prvním řezu není nutné vytvářet více agentů. Jeden agent s explicitním
workflow je jednodušší na ladění a evaluaci.

### Pravidla workflow

- Agent odpovídá na základě nalezených zdrojů.
- Každé podstatné tvrzení má odkaz na zdroj, pokud jej zdroj podporuje.
- Když zdroje nestačí, agent přizná nejistotu.
- Agent si nesmí vymýšlet citace ani URI.
- Počet kroků a volání nástrojů je omezený.
- Chyby LiteLLM, MCP nebo Qdrantu se projeví jako chyby,
  nikoli jako zdánlivě úspěšná odpověď.
- Výstup obsahuje odpověď a seznam použitých zdrojů.

### Microsoft Agent Framework později

Druhý framework bych přidal až po funkčním prvním řezu:
malý experiment nad stejným profilem, znalostmi a MCP kontraktem.

Není nutné předstírat, že interní stav LangGraphu a jiného frameworku
je přímo přenositelný. Přenositelné mají být především znalosti,
kontrakty, nástroje a evaluační scénáře.

---

## 10. Konfigurace a tajné údaje

### Verzionovat v repository

- definice profilů;
- instrukce, skills a definice agentů;
- konfiguraci LiteLLM bez tajných údajů;
- definice služeb v Aspire;
- testovací datasety;
- schémata a lockfiles.

### Neverzionovat

- API klíče a přístupové tokeny;
- soukromé dokumenty bez výslovného rozhodnutí;
- osobní data v testovacích datasetech;
- reálné produkční prompty a odpovědi v logách;
- lokální volumes a stažené modely.

I lokální deployment by měl mít rozumné oddělení služeb a minimální
přístupová práva. Pro pozdější cloudový profil zvolit správu tajných
údajů odpovídající cílovému prostředí.

---

## 11. Testovací strategie

### Unit testy

Bez běžících kontejnerů:

- načtení a validace profilu;
- chybějící nebo duplicitní instrukce;
- pořadí skládání instrukcí;
- nepovolené cesty a neznámé skills;
- sestavení manifestu nástrojů;
- chunking a tvorba stabilních ID;
- workflow limity a zpracování chyb.

### Contract testy

- schéma vstupu a výstupu MCP nástrojů;
- ověření povolených nástrojů;
- kompatibilita odpovědi LiteLLM pro chat a embeddingy;
- struktura výsledku workflow a citací.

### Integrační testy

S izolovanými kontejnery:

- ingestion malého datasetu do Qdrantu;
- idempotentní opakovaná indexace;
- odstranění zastaralých chunků;
- vyhledání přes knowledge MCP;
- předání endpointů mezi službami;
- ověření chování při nedostupnosti Qdrantu, MCP a LiteLLM.

LLM může být v části testů nahrazen deterministickým mockem.

### E2E testy

- spuštění celého profilu `local-research`;
- indexace testovacích dokumentů;
- položení otázky;
- odpověď se skutečným odkazem na použitý zdroj;
- otázka, na kterou korpus neobsahuje odpověď;
- scénář s nedůvěryhodnou instrukcí vloženou do dokumentu.

### Evaluace

Připravit malý verzovaný dataset s otázkami, očekávanými zdroji
a hodnoticími kritérii.

Měřit například:

- zda retrieval našel správný zdroj v prvních N výsledcích;
- zda uvedené citace skutečně existují;
- zda odpověď používá relevantní zdroje;
- zda agent přizná chybějící informaci;
- počet volání nástrojů a délku běhu;
- latenci a případně náklady.

Deterministické kontroly spouštět v běžném CI.
Nedeterministické evaluace se skutečným modelem spouštět odděleně
a výsledky sledovat v čase; nepředpokládat přesnou shodu textu odpovědi.

---

## 12. Pozorovatelnost

Aspire dashboard použít pro lokální přehled služeb, logů a
dostupných traces.

U každého workflow běhu je užitečné zaznamenat:

- ID běhu;
- profil a verzi jeho manifestu;
- verzi instrukcí a skills;
- alias a konkrétní konfiguraci modelu;
- verzi embedding modelu a indexu;
- počty a délku volání nástrojů;
- chyby a délku běhu.

Logování plného textu dokumentů, promptů a odpovědí musí být
výslovně nastavené, protože může obsahovat citlivé údaje.

---

## 13. Doporučené pořadí implementace

1. **Ověřit runtime:** DevContainer, Podman, Aspire, síť a volumes.
2. **Spustit modely:** lokální model server a LiteLLM; ověřit chat,
   tool calling a embeddingy.
3. **Zprovoznit Qdrant:** persistentní lokální instance a izolace testů.
4. **Implementovat ingestion:** malý Markdown dataset a opakovatelná indexace.
5. **Implementovat knowledge MCP:** `search_knowledge` a `read_knowledge`.
6. **Implementovat loader:** profil, instrukce, jeden agent a jeden skill.
7. **Implementovat LangGraph workflow:** otázka → zdroje → odpověď s citacemi.
8. **Doplnit integrační testy a evaluace.**
9. **Teprve poté** vyzkoušet další model, databázi nebo agentní framework.

---

## 14. Hotový první řez: akceptační kritéria

První řez je hotový, když:

- vývojář spustí profil `local-research` podle zdokumentovaného postupu;
- potřebné modely a závislosti jsou dostupné a jejich verze známé;
- testovací korpus lze opakovaně a bezpečně zaindexovat;
- agent odpoví na otázku s odkazy na existující relevantní zdroje;
- při chybějících informacích to agent výslovně uvede;
- při nedostupnosti závislosti systém vrátí srozumitelnou chybu;
- profil skutečně omezuje dostupné MCP nástroje;
- unit, contract a integrační testy procházejí;
- existuje malý opakovatelný evaluační dataset a zaznamenaný
  výchozí výsledek;
- do cloudu se bez výslovného nastavení neposílají žádná data.
