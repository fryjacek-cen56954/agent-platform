#!/usr/bin/env bash
# Examples for running local GGUF models from the HuggingFace cache with llama.cpp.
# Usage: ./run-models.sh <muse|qwen25-14b> [extra llama-server args]
# Server then listens on http://127.0.0.1:8080 (OpenAI-compatible API at /v1).
set -euo pipefail

HF="$HOME/.cache/huggingface/hub"
# snapshot dirs are resolved by glob, so a model update does not break the script
snap() { ls -d "$HF/$1"/snapshots/*/ | head -n1; }

MUSE="$(snap models--lmstudio-community--Muse-Glimmer-30B-GGUF)"
QWEN="$(snap models--Qwen--Qwen2.5-14B-Instruct-GGUF)"

case "${1:-}" in
  muse)         # Muse-Glimmer-30B (dense, ~15.6 GB), text only, ~8 tok/s on M3 Pro 36 GB
    shift
    exec llama-server -m "$MUSE/Muse-Glimmer-30B-KQuant-17GB-Q4_K_M.gguf" \
      -ngl 99 -c 16384 -fa on --jinja "$@" ;;
  qwen25-14b)   # Qwen2.5-14B-Instruct (~8.4 GB); point to part 1, llama.cpp loads the other parts itself
    shift
    exec llama-server -m "$QWEN/qwen2.5-14b-instruct-q4_k_m-00001-of-00003.gguf" \
      -ngl 99 -c 16384 -fa on --jinja "$@" ;;
  *)
    echo "Usage: $0 <muse|qwen25-14b> [extra llama-server args]" >&2
    exit 1 ;;
esac
