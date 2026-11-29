# Install and configure Aspire

Podle: https://aspire.dev/get-started/install-cli/

CLI pro Aspire instaluju přes Homebrew (je v Self Service+):

```bash
brew install --cask microsoft/aspire/aspire
```

Aktuální verze je 17.0.0. (Je to nová verze a byly breaking change - pozor na staré návody)

## Connet Aspire to Podman

Propojeni Aspire na Podman zajistí nastavení v .zshenv:

```bash
export ASPIRE_CONTAINER_RUNTIME=podman
```

## Turn-off telemetry to Microsoft

Do ~./zshenv přidat:

```bash
export ASPIRE_CLI_TELEMETRY_OPTOUT="true"
```

## VS Code Extension

Do VS Code jsem instaloval oficiální rozšíření "microsoft-aspire.aspire-vscode".

## HTTPS certificates for development

Developer certificates pro HTTPS servery jsou nedůvěryhodné, je třeba je nastavit::

```bash
aspire certs trust
```

## Check Aspire status

Kontrola našla Aspire, Podman, Developer Control Plane, certifikáty a rozšíření.

```bash
aspire doctor
```
