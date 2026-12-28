# ADR-0010: Aspire for local development

**Status:** accepted

## Context
The brief asks for one command to start everything locally on macOS, with a demo plan.

## Decision
`src/Tollgate.AppHost` starts Postgres (persistent volume `tollgate-pg`), the migrator, the sample API, the gateway on port 5200 and the web app on port 5100. The gateway and web wait for the migrator to finish. Service discovery gives the gateway the sample API address. Demo mode is switched on for the web app only here.

## Rejected
- **docker-compose plus scripts:** more moving parts, and no dashboard with logs and traces.

## Consequences
- Needs Docker and the .NET 10 SDK. The first build may download the Aspire CLI bundle.
- To reset data: `docker volume rm tollgate-pg`.
- Projects are added with `AddDotnetProject` (package `Aspire.Hosting.Dotnet`), the replacement for the obsolete `AddProject<T>`; the AppHost refers to them by path, not by project reference.
