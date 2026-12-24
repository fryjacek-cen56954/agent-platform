# Tasks

## 1. Založení C# AppHostu a knihovny

- [ ] 1.1 Vytvořit prázdný C# Aspire AppHost `AgentPlatform` v `apphosts/AgentPlatform.AppHost` pomocí Aspire CLI; ověřit `dotnet build` na macOS.
- [ ] 1.2 Vytvořit znovupoužitelný C# Aspire extension projekt v `apphosts/extensions/` a připojit jej k AppHostu; ověřit obnovu NuGet balíčků a build obou projektů.

## 2. Custom resource a readiness

- [ ] 2.1 V projektu v `apphosts/extensions/` implementovat `LlmGatewayResource` pro externí Compose stack `llm-gateway`; resource odkazuje na LiteLLM API a sám API neimplementuje ani neproxyuje. Ověřit, že AppHost stack nevytváří ani nezastavuje.
- [ ] 2.2 Implementovat readiness kontrolu LiteLLM `GET /health/readiness` přes endpoint `llm-gateway` s Bearer `LITELLM_MASTER_KEY` a vyhodnocením HTTP i těla odpovědi; unit testy musí pokrýt healthy, unhealthy, timeout a chybějící klíč bez výpisu tajemství.
- [ ] 2.3 Připojit health stav resource do Aspire Dashboardu a přidat test AppHost modelu, že závislost s `WaitFor` zůstane čekat při neúspěchu a pokračuje po readiness úspěchu.
- [ ] 2.4 Dokumentovat readiness chování a diagnostiku v README; ověřit podle návodu stav při běžící i vypnuté gateway.

## 3. Bezpečné předání endpointu a virtual key

- [ ] 3.1 Načíst `LITELLM_MASTER_KEY` a `LLM_GATEWAY_ALL_MODELS_KEY` jen z runtime prostředí AppHostu a popsat spuštění přes `get_env_variable`/`pass`; ověřit, že build ani dokumentace neobsahují hodnoty klíčů.
- [ ] 3.2 Implementovat referenci na endpoint `/v1` poskytovaný LiteLLM uvnitř `llm-gateway` a předat virtual key pouze službám, jež resource referencují; testy musí ověřit dostupnost `LLM_GATEWAY_ALL_MODELS_KEY`, nepředání `LITELLM_MASTER_KEY` a absenci obou hodnot u nesouvisející služby.
- [ ] 3.3 Nastavit jednu společnou base URL LiteLLM API vystaveného přes `llm-gateway` a ověřit její dosažitelnost z hostitele macOS i Aspire služby; nepřidávat adresy specifické pro jednotlivé klienty.
- [ ] 3.4 Nakonfigurovat v Aspire extension projektu v `apphosts/extensions/` společného OpenAI-kompatibilního klienta, který volá LiteLLM API přes base URL gateway s Bearer virtual key; testem ověřit hlavičku autorizace a zachování `/v1`.
- [ ] 3.5 Dokumentovat názvy runtime proměnných, načítání klíčů z `pass`, omezení virtual key typu `llm_api` a příklady volání; ověřit, že návod nepředává master key modelovým klientům.

## 4. Integrační ověření

- [ ] 4.1 Ověřit, že stávající LiteLLM Compose stack běží, znovu jej použít bez restartu a spustit pouze AppHost; ověřit v Aspire Dashboardu externí resource, readiness stav a čekání/zahájení testovací závislé služby bez startup inference.
- [ ] 4.2 Ověřit modelové volání na LiteLLM API přes stejnou base URL a virtual key z hostitele i testovací Aspire služby; ověřit, že selhání klíče či nedostupnost `llm-gateway` neodhalí tajnou hodnotu v logu.
