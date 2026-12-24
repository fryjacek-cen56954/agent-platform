# Tasks

## 1. Scaffold LLM gateway Aspire host

- [ ] 1.1 Create a new C# Aspire host project under `apphosts/` for the LLM gateway and verify the host entry file and project file exist and build with `dotnet build`.
- [ ] 1.2 Add repository-root/path resolution for `infrastructure/llm-gateway` artifacts and verify startup reports a clear error when a required file path is intentionally invalid.

## 2. Wire gateway container orchestration through host

- [ ] 2.1 Implement host execution that starts the gateway stack from `infrastructure/llm-gateway/compose.yaml` (Podman-ready) and verify `litellm` and `litellm-db` containers appear after starting the host.
- [ ] 2.2 Implement host-managed stop/teardown flow for the gateway stack and verify containers are removed or stopped after the shutdown command.
- [ ] 2.3 Ensure host startup uses existing gateway config/env sources (no copied compose/config definitions) and verify the host references repository gateway paths during execution.
- [ ] 2.4 Add actionable runtime prerequisite error handling for compose/container runtime failures and verify an unavailable runtime produces an explicit prerequisite error message.

## 3. Documentation and run validation

- [ ] 3.1 Document prerequisites and start/stop usage for the new Aspire host (including Podman/network expectations) and verify the documented commands run as written on a Podman-ready setup.
- [ ] 3.2 Run end-to-end local validation (start host, confirm gateway reachable, stop host) and verify expected behavior with captured command output or checklist evidence.

## Workflow follow-up

- Archive the change after review/implementation is complete.
- Run `openspec validate --strict` before archive to confirm artifacts stay consistent.
