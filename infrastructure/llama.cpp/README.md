# Test local LLM models

Skript benchmark-llama.js testuje rchlost inference lokálních modelů.

## Modely

Testuje moje lokální modely v ~/.cache/huggingface/hub.

K dispozici jsou:

| Model | Místo na disku | Staženo dne |
| --- | --- | --- |
| Qwen2.5‑14B‑Instruct (Qwen, 3 díly)  | 8,4GB | 2026-03-23 |
| Muse‑Glimmer‑30B (lmstudio‑community) | 15,6 GB | 2026-10-17 |

## Start Llama.cpp

```bash
./run-models.sh muse # Muse-Glimmer-30B
./run-models.sh qwen25-14b # Qwen2.5-14B-Instruct (3 díly, načte se přes 1. díl)
./run-models.sh muse --port 8099 -c 32768 # další argumenty se předají llama-serveru
```

