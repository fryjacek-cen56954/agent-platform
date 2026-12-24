# Infrastructure

## Koncept

Infrastrukturou rozumím služby, které mohou běžet nezávisle na Aspire a které jsou sdílené mezi více aplikacemi.

## LLM-Gateway (LiteLLM)

Host: Podman Compose
Endpoint: localhost:4100

## Llama.cpp

Lokální server pro lokální LLM. Modely jsou stažené z Hugging Face.

Host: local computer
Endpoint: localhost:4101

## Langfuse

Telemetrie podle standardu Open Telemetry. Je napojená na LLM-Gateway.

Host: Podman Compose
Endpoint: localhost:4102


