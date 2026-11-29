# LiteLLM pro vývoj AI

## Instalace a nastavení LiteLLM

Spuštím v Podman jako Compose:

```bash
podman compose -f litellm.yml up -d
```

Port pro UI je 4100.
Konfigurace je v config.yml

## Napojení na Langfuse

Langfuse běží v jiném kontejneru v Podman.
Potřebují komunikovat po jedné síti.
