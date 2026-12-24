# Proposal

## Why

Konfigurace LiteLLM odkazuje na jiné auth volume, než které obsahuje data určená k dalšímu použití, a název databázového volume závisí na identitě Compose projektu. Před navazujícím bootstrapem z AppHostu potřebujeme jednoznačné úložiště a kontrakt pro předání master key i salt key ze správce `pass`.

## What Changes

- Nastavit explicitní názvy volumes `llm-gateway_postgres_data` a `llm-gateway_copilot_auth` v `infrastructure/llm-gateway/compose.yaml`.
- **BREAKING**: Přenést obsah `llm-gateway_copilot-auth` do `llm-gateway_copilot_auth`, ověřit shodu dat a metadat a teprve poté odstranit zdrojové volume.
- **BREAKING**: Na výslovný požadavek uživatele odstranit nepoužívané volume `litellm_postgres_data`. Aktivním databázovým úložištěm bude existující `llm-gateway_postgres_data`.
- **BREAKING**: Master key a salt key předávat z exportovaných proměnných `LITELLM_MASTER_KEY` a `LITELLM_SALT_KEY`, které zsh získá z položek `ai/litellm/master-key` a `ai/litellm/salt-key` v `pass`; přestat oba klíče načítat z `.env`. Ostatní nastavení nadále načítat přes existující `env_file`.
- Při přesunu salt key zachovat jeho současnou hodnotu a před odstraněním definice z `.env` ověřit shodu s položkou v `pass`. Rozdílná hodnota migraci zastaví, aby zůstaly dostupné credentials uložené v databázi.
- Zdokumentovat jednorázovou migraci, načtení obou klíčů a spuštění služby na macOS v `infrastructure/llm-gateway/LiteLLM-README.md`.

## Capabilities

### New Capabilities

- `llm-gateway-runtime`: Stabilní identita perzistentních úložišť gateway a předávání runtime konfigurace včetně master key a salt key při spuštění přes Podman Compose.

### Modified Capabilities

Žádné; projekt zatím nemá existující hlavní specifikace.

## Impact

- Verzované soubory: `infrastructure/llm-gateway/compose.yaml` a `infrastructure/llm-gateway/LiteLLM-README.md`.
- Lokální stav: migrace auth volume, odstranění jednoho určeného databázového volume, příprava obou položek v `pass` a odstranění definic master key a salt key z lokálních `.env` souborů po ověření přenosu.
- Nástroje: Podman na macOS, stávající Compose provider, zsh a `pass`/GPG. Migrace používá export/import volumes a nezavádí nový image služby.
- Tato změna připravuje runtime kontrakt pro budoucí C# AppHost. Vytvoření AppHostu, automatický bootstrap a diagnostika v Aspire dashboardu jsou navazující práce mimo tento návrh.
