# Proposal

## Why

The repository already contains a containerized LiteLLM gateway under `infrastructure/llm-gateway`, but it is started separately from Aspire orchestration. Adding an Aspire host for this gateway enables a single, repeatable developer workflow for running and observing the gateway alongside other local platform components.

## What Changes

- Add a new C# Aspire app host dedicated to the LLM gateway.
- Configure the app host to run the existing gateway container stack from `infrastructure/llm-gateway` using Podman-compatible container orchestration.
- Ensure gateway runtime configuration (compose file, environment files, mounted config) is wired through the app host without duplicating gateway definitions.
- Document how developers start and stop the gateway through Aspire and what prerequisites are required (Podman and expected network/env setup).

## Capabilities

### New Capabilities
- `aspire/llm-gateway-host`: Defines how developers launch, manage, and observe the existing LiteLLM gateway stack through a C# Aspire app host.

### Modified Capabilities
- None.

## Impact

- Affected code: new Aspire host project/files under `apphosts/` and related solution/repo wiring as needed.
- Affected systems: local developer runtime for the LiteLLM gateway and its Postgres dependency.
- Dependencies/runtime: .NET Aspire hosting packages, Podman compose availability, and existing `infrastructure/llm-gateway` artifacts.
