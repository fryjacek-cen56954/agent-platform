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


# echo "--- Test health: liveliness ---"
# curl --fail-with-body --max-time 180 \
#   http://localhost:4100/health/liveliness \
#   -H "Authorization: Bearer $LITELLM_MASTER_KEY" \
#   -H "Content-Type: application/json"
# echo ""

# echo "--- Models ---"
# curl --fail-with-body --max-time 180 http://localhost:4100/v1/models \
#   -H "Authorization: Bearer $LITELLM_MASTER_KEY" | jq

echo "--- Test model: gpt-6-luna (Responses API) ---"
curl --fail-with-body --max-time 180 \
  http://localhost:4100/v1/responses \
  -H "Authorization: Bearer $LITELLM_MASTER_KEY" \
  -H "Content-Type: application/json" \
  -d '{"model":"gpt-6-luna","input":"What Github Copilot model is the cheapest?","max_output_tokens":128}'
echo ""
