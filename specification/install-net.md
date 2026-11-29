# Install .NET SDK

Na mém Mac nemám práva admina. Nemůžu tak použít třeba instalaci přes Homebrew.
Microsoft ale nabízí instalaci do domovského adresáře uživatele.

## Instalace

```bash
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/dotnet-install.sh

bash /tmp/dotnet-install.sh --channel 11.0 --install-dir "$HOME/.dotnet"
bash /tmp/dotnet-install.sh --channel 10.0 --install-dir "$HOME/.dotnet"
```

Do ~/.zshrc přidej:

```bash
export DOTNET_ROOT="$HOME/.dotnet"
export PATH="$DOTNET_ROOT:$PATH"
```

Zkontroluj instalaci:

```bash
dotnet --list-sdks
dotnet --list-runtimes
```
