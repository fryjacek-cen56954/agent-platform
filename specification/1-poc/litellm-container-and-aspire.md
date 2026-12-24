# LiteLLM in Podman container and Aspire

V hlavní slože jsem vytvořil podsložku "litellm" a nastavení LiteLLM bude v ní.

- Pro konfiguraci LiteLLM: litellm_config.yaml
- Pro sestavení serveru LiteLLM v Podman Compose: litellm-standalone-compose.yaml
- Konfigurační klíče čte z rodičovské složky z .env

V podman je třeba vytvořit síť "agent-platform-shared" pro komunikaci mezi nezávislými kontejnery Podmanu. Tahle síť propojí LiteLLM s LangFuse - který spouštím nezávisle na Aspire a LiteLLM.

```bash
podman network create agent-platform-shared
```

## Start a ukončení služby

### Start

Doplní nebo nastartuje služby a ponechá běžící kontejnery. Chyba autentizace, obsazený port nebo běžící nepřipravená gateway se zobrazí jako konkrétní problém.

```bash
podman compose -f litellm-standalone-compose.yaml up -d --no-recreate
```

### Stop

```bash
podman compose -f litellm-standalone-compose.yaml down
```

## Dále

chci v Aspire spustit kontejner lokáně (## Spouštění kontejnerů lokálně (`AddContainer`, `AddDockerfile`, `AddRedis`…))
Konkrétně LiteLLM v /Users/cen56954/dev/agent-platform/infrastructure/llm-gateway/compose.yaml
Projdi celou složku /Users/cen56954/dev/agent-platform/infrastructure/llm-gateway
