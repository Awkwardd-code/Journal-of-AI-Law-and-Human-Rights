# Journal of AI Law and Human Rights

This repository initializes the professional foundation for the Journal of AI Law and Human Rights academic publishing platform. It is an architecture-first initialization only; no public pages, dashboards, authentication, submission workflows, APIs, or database records have been implemented.

## Technology stack

- ASP.NET Core 10
- C#
- ASP.NET Core MVC and Razor Views
- ASP.NET Core Web API
- MongoDB and the official MongoDB .NET Driver
- HTML5, CSS3, JavaScript, and Bootstrap 5
- Serilog
- FluentValidation
- xUnit

## Architecture

The solution uses a layered, modular architecture:

- **Journal.Core**: Domain documents, enums, constants, interfaces, and shared types. It does not reference application or infrastructure projects.
- **Journal.Application**: DTOs, service contracts, validators, mapping, and future feature orchestration.
- **Journal.Infrastructure**: MongoDB access, repository implementations, identity preparation, email, file storage, logging, and external service integrations.
- **Journal.Web**: MVC presentation project and Razor views.
- **Journal.API**: REST API host and future API contracts.
- **Tests**: Unit and integration test projects.

## Folder structure

```text
JournalOfAILawAndHumanRights/
  src/
    Journal.Web/
    Journal.API/
    Journal.Core/
    Journal.Application/
    Journal.Infrastructure/
  tests/
    Journal.UnitTests/
    Journal.IntegrationTests/
  docs/
    Architecture/
    Database/
    Modules/
    API/
    Development-Roadmap/
  scripts/
```

## Prerequisites

- .NET 10 SDK
- Visual Studio 2026 or another compatible IDE
- MongoDB local instance or an approved connection for future development
- MongoDB Compass (optional)
- Git

## Installation

1. Clone or open the repository.
2. Restore dependencies:

   ```powershell
   dotnet restore JournalOfAILawAndHumanRights.sln
   ```

3. Build the solution:

   ```powershell
   dotnet build JournalOfAILawAndHumanRights.sln
   ```

## Running the applications

Run the Web project:

```powershell
dotnet run --project src/Journal.Web/Journal.Web.csproj
```

Run the API project:

```powershell
dotnet run --project src/Journal.API/Journal.API.csproj
```

Swagger is available for the API in the Development environment.

### Web UI previews

The Web project includes UI-only scaffolding for the role workspaces and account screens:

- Admin workspace: `/Admin`
- Reviewer workspace: `/Reviewer`
- Sign in: `/Identity/Account/Login`
- Registration: `/Identity/Account/Register`
- Account recovery: `/Identity/Account/ForgotPassword` and `/Identity/Account/ResetPassword`
- Access denied: `/Identity/Account/AccessDenied`

These pages are visual and navigational previews only. Authentication, authorization, account persistence, and workspace operations are not implemented.

The public header pages are available at `/`, `/archive`, `/current-issue`, `/guidelines`, `/call-for-papers`, and `/about`. Archive, current-issue, and call-for-papers pages show empty states until journal publications and announcements are available.

## MongoDB configuration

Configure `MongoDB` in `appsettings.json` or environment-specific configuration. The placeholder connection uses the local MongoDB default endpoint and contains no credentials.

The infrastructure registers `MongoDbSettings`, `MongoDbContext`, and `MongoIndexConfiguration` through dependency injection. The initialization does not connect to a production database, create collections or indexes, seed records, or create users.

For production credentials, use environment variables, a secrets provider, or a deployment secret store. Never commit secrets or private manuscript files.

## Future development

Add features by preserving the existing boundaries: place domain types in Core, application workflows in Application, infrastructure implementations in Infrastructure, and presentation contracts in Web or API. Use the module and implementation-roadmap documents in `docs/` to plan future work.
# Journal-of-AI-Law-and-Human-Rights
