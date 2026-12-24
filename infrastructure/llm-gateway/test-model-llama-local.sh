#!/bin/bash
set -euo pipefail

if [[ -z "${LITELLM_MASTER_KEY:-}" ]]; then
  if ! pass_entry="$(pass show ai/litellm/master-key)"; then
    echo "Nelze načíst ai/litellm/master-key z pass." >&2
    exit 1
  fi
  LITELLM_MASTER_KEY="${pass_entry%%$'\n'*}"
fi

if [[ -z "$LITELLM_MASTER_KEY" ]]; then
  echo "LITELLM_MASTER_KEY je prázdný." >&2
  exit 1
fi

echo "--- Test model: llama-local ---"
curl --fail-with-body --max-time 180 \
    http://localhost:4100/v1/chat/completions \
    -H "Authorization: Bearer $LITELLM_MASTER_KEY" \
    -H "Content-Type: application/json" \
    -d "{\"model\":\"llama-local\",\"messages\":[{\"role\":\"user\",\"content\":\"Co je LLM?\"}],\"max_tokens\":128}"
  echo ""