# Design

## Context

Viz `proposal.md` – Why. Compose stack `llm-gateway` provozuje LiteLLM jako API server a publikuje jeho API na hostitelském portu `4100`; `LITELLM_MASTER_KEY` chrání požadavky. Virtuální klíč `LLM_GATEWAY_ALL_MODELS_KEY` je již vytvořen v LiteLLM a uložen v `pass` jako `ai/litellm/all-models-key`. Repozitář zatím nemá AppHost ani Aspire extension projekt v `apphosts/extensions/`. Požadavky jsou v `specs/llm-gateway-aspire-resource/spec.md`.

## Goals / Non-Goals

**Goals:**
- Zobrazit LiteLLM jako externí custom resource v Aspire Dashboardu.
- Autorizovaně ověřit readiness bez volání modelu a zadržet závislé služby, dokud gateway není připravená.
- Poskytnout referencujícím službám endpoint a virtual key pod `LLM_GATEWAY_ALL_MODELS_KEY`.
- Poskytnout jednu společnou base URL, kterou ověří hostitel macOS i služby Aspire.

**Non-Goals:**
- Přesunout LiteLLM/Postgres do Aspire nebo měnit Compose vlastnictví jejich životního cyklu.
- Automaticky vytvářet, obnovovat či rotovat virtual key při startu AppHostu.
- Provádět startup inference test nebo měnit konfiguraci modelů LiteLLM.
- Přidat konkrétní workflow či agentní službu do prázdného AppHostu.

## Decisions

### Externí custom resource místo Aspire container resource

V C# projektu pod `apphosts/extensions/` vznikne resource a registrační extension podle vzoru custom resources Aspire. Resource reprezentuje celý externí Compose stack `llm-gateway` a odkazuje na API LiteLLM běžící uvnitř něj; sám žádné OpenAI-kompatibilní API neimplementuje ani neproxyuje. Nepoužije container image ani příkazy start/stop. `AgentPlatform.AppHost` na tento projekt odkáže a zaregistruje resource jako sdílenou službu.

Alternativou je pouze `AddExternalService`; ta ale neposkytuje požadované chování s autorizovanou readiness kontrolou a odděleným předáním dvou různých klíčů. Compose zůstává zdrojem pravdy pro gateway i její databázi.

### Autorizovaný readiness health check a Aspire `WaitFor`

AppHost přes endpoint `llm-gateway` provádí `GET /health/readiness` na LiteLLM s `Authorization: Bearer <LITELLM_MASTER_KEY>`. Kontrola vyhodnotí HTTP úspěch a pole readiness odpovědi LiteLLM i databáze. Neposílá inference požadavek. Zdravotní check se připojí k custom resource a závislé Aspire resources použijí `WaitFor`.

Při neúspěchu zůstane AppHost spuštěný, aby dashboard zobrazoval nezdravý stav; závislé služby zůstanou čekat. Použití samotného `WithHttpHealthCheck` nestačí, protože tento jednoduchý HTTP check nenastavuje bearer hlavičku.

### Jedna společná base URL

Aspire extension předá hostiteli i službám Aspire stejnou nakonfigurovanou base URL API, které poskytuje LiteLLM za `llm-gateway`, včetně `/v1`. Pro lokální spuštění je výchozím kandidátem `http://localhost:4100/v1`; před dokončením se ověří její dosažitelnost z obou prostředí. URL se nastaví centrálně pro sdílený Compose stack, ne zvlášť pro jednotlivé klienty.

OpenAI-kompatibilní API i jeho modelové endpointy (`/chat/completions` nebo `/responses`) obsluhuje LiteLLM; Aspire extension pouze předává base URL a klíč. Konkrétní API cestu vybírá klient podle schopností zvoleného modelu.

### Oddělení administrativního a inference klíče

`LITELLM_MASTER_KEY` načte runtime proces AppHostu z `pass` a použije ji pouze health check. Předem vytvořený virtual key se čte z `ai/litellm/all-models-key`; je typu `llm_api`, nemá modelový allowlist a předá se jen službám deklarujícím referenci na gateway jako `LLM_GATEWAY_ALL_MODELS_KEY`. AppHost klíč negeneruje. Služby bez reference nedostanou ani endpoint, ani klíč.

K přenosu z `pass` se použijí runtime proměnné procesu AppHostu a existující zsh helper `get_env_variable`; C# kód nebude číst password store přímo. Hodnoty se nesmí objevit v resource properties, diagnostice, logu ani verzovaných konfiguračních souborech. Přesný způsob označení proměnné jako secret v Aspire se ověří při implementaci.

Alternativou je dát master key každé aplikaci. Ta se odmítá, protože master key poskytuje administrativní oprávnění; inference používá virtual key.

### Env kontrakt, nikoli sdílený inference klient

`WithLlmGateway` z projektu v `apphosts/extensions/` předá pouze referencujícím službám proměnné `LLM_GATEWAY_BASE_URL` a `LLM_GATEWAY_ALL_MODELS_KEY`. Aspire ani extension neimplementují/proxyují OpenAI API a nevytvářejí společnou runtime klientskou knihovnu. Každá konzumentská služba si z těchto proměnných nakonfiguruje vlastní OpenAI-kompatibilní SDK nebo HTTP klienta a ten posílá `Authorization: Bearer <virtual key>` LiteLLM. Master key zůstává jen v procesu AppHostu pro readiness.

Extension poskytne `AddLlmGatewayAllModelsKey`, který naváže runtime konfiguraci `LLM_GATEWAY_ALL_MODELS_KEY` na Aspire `ParameterResource` označený `secret: true` a povinný. `WithLlmGateway` odmítne parametr, který není secret nebo není required, ještě před přidáním klíče do prostředí služby. Tím se tajnost a povinná přítomnost virtual key nevkládá jako neověřený předpoklad na každého volajícího.

## Risks / Trade-offs

- **Virtual key bez modelového allowlistu zpřístupní i modely přidané později** → zachovat typ `llm_api`, nepředávat master key a omezit předání jen na služby, které gateway referencují.
- **Aspire dashboard nebo resource metadata mohou nechtěně odhalit tajemství** → do resource properties ukládat pouze necitlivá data a při implementaci ověřit redakci secret environment variables; přidat test/log kontrolu bez zobrazení hodnot.
- **Společná base URL nemusí být dosažitelná ze všech prostředí** → před přijetím výchozí URL ověřit přístup z hostitele i služeb Aspire; řešit konektivitu sdílené služby bez vytváření dalších instancí nebo per-service endpointů.
- **Health check může při přechodném výpadku držet závislé služby ve stavu čekání** → dashboard ukáže stav gateway; AppHost zůstává dostupný a po úspěšném dalším checku může pokračovat.
- **Nesprávný nebo expirovaný klíč znemožní readiness či inference** → selhání zobrazit jako diagnostický stav bez vypsání klíče; obnova/rotace zůstává samostatnou administrativní operací.

## Migration Plan

1. Vygenerovat nebo ověřit přítomnost klíčů v `pass`; nepřidávat tajné hodnoty do repozitáře.
2. Vytvořit C# Empty AppHost a Aspire extension projekt v `apphosts/extensions/`.
3. Spustit či ověřit gateway jejím stávajícím vlastníkem `gateway_compose`.
4. Spustit AppHost s runtime proměnnými, ověřit dashboard, readiness check a blokování testovací závislé služby.
5. Ověřit, že stejná base URL a virtual key fungují z hostitele i ze služby Aspire; obě cesty míří na tutéž Compose-owned instanci LiteLLM.

Rollback spočívá v zastavení AppHostu a odstranění jeho reference. LiteLLM Compose a jeho volumes se nemění ani nezastavují; případný virtual key lze nezávisle zablokovat nebo odstranit v LiteLLM.
