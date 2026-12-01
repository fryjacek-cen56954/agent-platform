#!/bin/bash

KEY="sk-a7648a4589372deb693d54c3e9af7c66092ec04b07cd4028f1dee123fa139f44"

  echo "--- Test health: liveliness ---"
  curl --fail-with-body --max-time 180 \
    http://localhost:4100/health/liveliness \
    -H "Authorization: Bearer $KEY" \
    -H "Content-Type: application/json"
  echo ""

  echo "--- Models ---"
  curl -s http://localhost:4100/v1/models \
    -H "Authorization: Bearer $KEY" | jq

  echo "--- Test model: copilot ---"
  curl --fail-with-body --max-time 180 \
    http://localhost:4100/v1/chat/completions \
    -H "Authorization: Bearer $KEY" \
    -H "Content-Type: application/json" \
    -d "{\"model\":\"copilot\",\"messages\":[{\"role\":\"user\",\"content\":\"Co je LLM?\"}],\"max_tokens\":128}"
  echo ""





