# Design

## Context

See `proposal.md` (Why) for motivation. The repository already has an Aspire host pattern (`apphosts/Review.AppHost/apphost.cs`) and already contains a containerized LiteLLM gateway stack under `infrastructure/llm-gateway` with `compose.yaml`, `config.yaml`, and env-file references. Today the gateway is run separately via container tooling. The design must keep the existing gateway artifacts as source-of-truth and expose execution through a C# Aspire host.

## Goals / Non-Goals

**Goals:**
- Add a dedicated Aspire host that orchestrates the existing LLM gateway stack.
- Keep `infrastructure/llm-gateway` as the single source for gateway container configuration.
- Support Podman-based local execution through Aspire-run host commands.
- Provide clear startup failure diagnostics when prerequisites are missing.

**Non-Goals:**
- Replacing LiteLLM with a different gateway.
- Redesigning gateway internals, model list contents, or database schema.
- Deploying this host to cloud environments in this change.

## Decisions

1. **Create a new dedicated app host under `apphosts/`**  
   - **Why:** Keeps gateway orchestration isolated from the existing review workflow host and follows current repository organization.  
   - **Alternatives considered:**
     - Extend `Review.AppHost` with gateway resources (rejected: mixes unrelated concerns).
     - Run gateway outside Aspire and only document scripts (rejected: does not satisfy unified orchestration goal).

2. **Use executable/container orchestration that points to `infrastructure/llm-gateway/compose.yaml`**  
   - **Why:** Avoids duplicate definitions and drift between Aspire and direct compose usage.  
   - **Alternatives considered:**
     - Re-declare LiteLLM and Postgres as separate Aspire resources (rejected: duplicates compose semantics and config wiring).
     - Copy compose/config files into app host directory (rejected: introduces maintenance divergence).

3. **Resolve repository-relative paths in host startup logic**  
   - **Why:** Existing host pattern already derives repo root; matching this pattern keeps command execution stable across working directories.  
   - **Alternatives considered:**
     - Use fixed relative paths from current working directory (rejected: brittle in CI/local shells).

4. **Fail fast with actionable messages for missing prerequisites**  
   - **Why:** Podman/runtime and file prerequisites are frequent setup issues; explicit messages reduce onboarding friction.  
   - **Alternatives considered:**
     - Let downstream compose errors surface raw output only (rejected: less clear and inconsistent).

## Risks / Trade-offs

- **[Risk] Podman compose command differences across environments** → **Mitigation:** Keep runtime invocation configurable where practical and document expected command path/version.
- **[Risk] External network dependency (`agent-platform-shared`) may not exist** → **Mitigation:** Document prerequisite network creation and include clear startup error guidance.
- **[Trade-off] Reusing compose limits fine-grained Aspire resource introspection** → **Mitigation:** Prefer configuration single-source and accept reduced per-container Aspire modeling in this iteration.

## Migration Plan

1. Add the new app host project/files under `apphosts/` using existing Aspire host conventions.
2. Wire startup command(s) to run gateway compose from `infrastructure/llm-gateway`.
3. Validate local run with Podman-ready environment (start and stop flow).
4. Add/update documentation for prerequisites and usage.
5. Rollback path: remove host project and docs changes; existing direct compose workflow remains available.

## Open Questions

- Should the host invoke `podman compose` directly, or should it call a wrapper script to abstract runtime command differences?
