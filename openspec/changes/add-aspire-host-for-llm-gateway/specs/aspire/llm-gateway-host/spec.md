# Spec Delta

## Purpose

Provide a consistent Aspire-managed way to run the existing LiteLLM gateway stack so developers can start, stop, and observe gateway services from one host entry point.

## ADDED Requirements

### Requirement: Aspire host launches existing LLM gateway stack
The system SHALL provide a C# Aspire app host entry point that starts the LLM gateway container stack defined in `infrastructure/llm-gateway` without requiring a separate manual compose command.

#### Scenario: Start gateway from Aspire host
- **WHEN** a developer runs the LLM gateway Aspire host
- **THEN** the LiteLLM service and its Postgres dependency are started as containerized services

### Requirement: Aspire host uses repository gateway configuration source
The system SHALL source gateway runtime configuration from the existing repository-managed gateway artifacts (`compose.yaml`, gateway config file, and referenced env files) instead of introducing a duplicate gateway definition in another location.

#### Scenario: Gateway host references existing compose artifacts
- **WHEN** the Aspire host prepares the gateway stack startup
- **THEN** it references the gateway artifacts under `infrastructure/llm-gateway`

### Requirement: Missing gateway prerequisites are surfaced clearly
The system SHALL fail startup with actionable error output when required gateway artifacts or runtime prerequisites (such as container runtime/compose support) are unavailable.

#### Scenario: Required artifact missing
- **WHEN** a required gateway artifact path cannot be resolved during host startup
- **THEN** the host exits with an error message that identifies the missing artifact and required location

#### Scenario: Container runtime unavailable
- **WHEN** the container runtime cannot execute the configured gateway stack
- **THEN** the host exits with an error message indicating the runtime prerequisite failure

### Requirement: Gateway host usage is documented
The system SHALL include developer-facing documentation describing prerequisites and the standard command flow for starting and stopping the gateway through Aspire.

#### Scenario: Developer checks host instructions
- **WHEN** a developer reads the host documentation
- **THEN** the documentation includes prerequisite checks and start/stop commands for Aspire-managed gateway execution
