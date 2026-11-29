# Instalace Podman

V ČSAS mám v Self Service+ možnost instalovat Podman a Podman Desktop. Instaloval jsem obojí.
Aktuální verze je 5.6.1. Novější verze 6 není ještě v nabídce.

Aby byl Pdoman kompatibliní s Docker, tak v .zshenv mám nastaveno:

```bash
export DOCKER_HOST="unix://$HOME/.local/share/containers/podman/machine/podman.sock"
```

## Podman machine

V Podman mám rootles machine "rootless-6cpu-12ram" se 6 CPU a 12GB RAM.
Spouštím to po restartu Mac ručně.

## Image registry

Registry pro image pull mám docker.io a ghcr.io.
Je to nastavené v Podman Desktop.

## Networks for containers

litellm-internal: interní síť pro LiteLLM. Spojení mezi LiteLLM Gateway a databází Postgress. Izolovaná síť; nevidí ven.

agent-platform-shared: externí síť a bridge. Je v ní LiteLLM. Sdílená síť platformy se stabilními DNS.

### Create network "agent-platform-shared"

```bash
podman network exists agent-platform-shared || podman network create agent-platform-shared
```
