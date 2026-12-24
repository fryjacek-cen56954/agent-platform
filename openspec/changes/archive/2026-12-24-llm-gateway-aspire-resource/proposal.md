# Proposal

## Why

Aspire AppHosty potřebují opakovatelný způsob, jak využívat sdílený Compose stack `llm-gateway`, který provozuje LiteLLM, aniž by přebíraly jeho životní cyklus nebo duplikovaly konfiguraci endpointu a klíčů. Chybí také dashboardový readiness stav, který zabrání spuštění závislých služeb při nedostupné gateway.

## What Changes

- Přidá se C# Aspire Empty AppHost `AgentPlatform` pod `apphosts/` a znovupoužitelný custom resource pro externí Compose stack `llm-gateway`, v němž běží LiteLLM.
- AppHost bude kontrolovat LiteLLM `/health/readiness` přes gateway s `LITELLM_MASTER_KEY`, zobrazovat stav v Aspire Dashboardu a blokovat start závislých služeb přes Aspire `WaitFor`, dokud LiteLLM nebude připravené.
- Služby, které resource referencují, dostanou endpoint OpenAI-kompatibilního API poskytovaného LiteLLM a virtual key `LLM_GATEWAY_ALL_MODELS_KEY`; virtual key typu `llm_api` nebude mít modelový allowlist.
- Master key se použije jen pro administraci a readiness kontrolu. Virtual key se použije pro inference; oba klíče se načtou z `pass` při spuštění a nebudou zapsány do repozitáře ani logů.
- LiteLLM Compose zůstane jediným vlastníkem životního cyklu gateway. Aspire ji nebude vytvářet ani zastavovat.

## Capabilities

### New Capabilities
- `llm-gateway-aspire-resource`: Reprezentace externího Compose stacku `llm-gateway` (s LiteLLM jako API serverem) v Aspire, autentizovaná readiness kontrola a předání LiteLLM endpointu a virtual key závislým službám.

### Modified Capabilities
- Žádné. Stávající `llm-gateway-runtime` nadále pokrývá Compose a perzistentní úložiště.

## Impact

- Nový projekt `apphosts/AgentPlatform.AppHost` a znovupoužitelný C# Aspire extension projekt pro LiteLLM resource v `apphosts/extensions/`.
- Aspire konfigurace a způsob spouštění z macOS musí předat `LITELLM_MASTER_KEY` a `LLM_GATEWAY_ALL_MODELS_KEY` z `pass` do procesu AppHostu; hodnota virtual key se následně předá pouze službám, které gateway referencují.
- Hostitel i služby Aspire použijí jednu společnou base URL OpenAI-kompatibilního API, které LiteLLM vystavuje přes `llm-gateway` na `/v1`; dostupnost této adresy se ověří z obou prostředí.
- Existující `infrastructure/llm-gateway/compose.yaml` a LiteLLM konfigurace zůstávají vlastníkem infrastruktury a modelů; změna nepřidává další model server.
