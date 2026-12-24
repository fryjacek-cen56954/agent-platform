# Tasks

## 1. Založení C# AppHostu a knihovny

- [x] 1.1 Vytvořit prázdný C# Aspire AppHost `AgentPlatform` v `apphosts/AgentPlatform.AppHost` pomocí Aspire CLI; ověřit `dotnet restore apphost.cs`, `dotnet build apphost.cs --no-restore` a úspěšný start přes `aspire run --detach`, následně testovací AppHost korektně zastavit přes `aspire stop`.
- [x] 1.2 Vytvořit znovupoužitelný C# Aspire extension projekt v `apphosts/extensions/` a připojit jej k AppHostu; ověřit obnovu NuGet balíčků a build obou projektů.
- [x] 1.3 Připnout opravený `YamlDotNet` 18.1.2 v file-based AppHostu i extension knihovně, aby přebil zranitelnou transitivní 18.1.0; ověřit restore/build obou projektů bez NU1903.

## 2. Custom resource a readiness

- [x] 2.1 V projektu v `apphosts/extensions/` implementovat `LlmGatewayResource` pro externí Compose stack `llm-gateway`; resource odkazuje na LiteLLM API a sám API neimplementuje ani neproxyuje. Ověřit, že AppHost stack nevytváří ani nezastavuje.
- [x] 2.2 Implementovat readiness kontrolu LiteLLM `GET /health/readiness` přes endpoint `llm-gateway` s Bearer `LITELLM_MASTER_KEY` a vyhodnocením HTTP i těla odpovědi; unit testy musí pokrýt healthy, unhealthy, timeout a chybějící klíč bez výpisu tajemství.
- [x] 2.3 Připojit health stav resource do Aspire Dashboardu a přidat test AppHost modelu, že závislost s `WaitFor` zůstane čekat při neúspěchu a pokračuje po readiness úspěchu.
- [x] 2.4 Dokumentovat readiness chování a diagnostiku v README; ověřit podle návodu stav při běžící i vypnuté gateway.

## 3. Bezpečné předání endpointu a virtual key

- [x] 3.1 Načíst `LITELLM_MASTER_KEY` a `LLM_GATEWAY_ALL_MODELS_KEY` jen z runtime prostředí AppHostu a popsat spuštění přes `get_env_variable`/`pass`; ověřit, že build ani dokumentace neobsahují hodnoty klíčů.
- [x] 3.2 Implementovat referenci na endpoint `/v1` poskytovaný LiteLLM uvnitř `llm-gateway` a předat virtual key pouze službám, jež resource referencují; testy musí ověřit dostupnost `LLM_GATEWAY_ALL_MODELS_KEY`, nepředání `LITELLM_MASTER_KEY` a absenci obou hodnot u nesouvisející služby.
- [x] 3.3 Nastavit jednu společnou base URL LiteLLM API vystaveného přes `llm-gateway` a ověřit její dosažitelnost z hostitele macOS i Aspire služby; nepřidávat adresy specifické pro jednotlivé klienty.
- [x] 3.4 Připravit testovací konzumentský HTTP klient, který si vlastní konfigurací čte `LLM_GATEWAY_BASE_URL` a `LLM_GATEWAY_ALL_MODELS_KEY`; testem ověřit Bearer hlavičku a zachování base URL `/v1`.
- [x] 3.5 Dokumentovat env kontrakt a příklad, jak si konzumentská služba nakonfiguruje vlastní OpenAI-kompatibilní SDK/HTTP klient z `LLM_GATEWAY_BASE_URL` a `LLM_GATEWAY_ALL_MODELS_KEY`; ověřit, že příklad nepředává master key modelovým klientům.
- [x] 3.6 V extension vytvořit helper pro načtení `LLM_GATEWAY_ALL_MODELS_KEY` jako povinného secret parametru a v `WithLlmGateway` odmítnout ne-secret či optional parametry; testy musí ověřit, že vadný parametr nelze předat službě.

## 4. Integrační ověření

- [x] 4.1 Ověřit, že stávající LiteLLM Compose stack běží, znovu jej použít bez restartu a spustit pouze AppHost; ověřit v Aspire Dashboardu externí resource, readiness stav a čekání/zahájení testovací závislé služby bez startup inference.
- [x] 4.2 Ověřit modelové volání na LiteLLM API přes stejnou base URL a virtual key z hostitele i testovací Aspire služby; ověřit, že selhání klíče či nedostupnost `llm-gateway` neodhalí tajnou hodnotu v logu.
