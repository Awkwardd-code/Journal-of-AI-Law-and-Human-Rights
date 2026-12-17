# Journal of AI Law and Human Rights

This repository contains the Journal of AI Law and Human Rights web platform foundation, public journal pages, role-gated workspaces, and a working account authentication flow. Author manuscript submission, private file storage, reviewer assignments and reports, and Editor screening/decisions are connected to the shared MongoDB submission collection. Revision handling, publication, notifications, and most administrative account-management workflows remain incomplete.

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

### Deploying the web app to Render

The root `Dockerfile` publishes the ASP.NET Core Web project and listens on Render's injected `PORT`. In Render, create a **Web Service** from this repository, select **Docker**, and use the root `Dockerfile`. Choose a plan that supports a persistent disk; no Render service or paid plan is provisioned by this repository.

Attach a persistent disk mounted at `/var/data`, then set these service environment variables:

- `ASPNETCORE_ENVIRONMENT=Production`
- `ReverseProxy__TrustForwardedHeaders=true` (Render is the trusted ingress proxy; do not enable this when exposing Kestrel directly)
- `APP_BASE_URL=https://<your-render-service>.onrender.com`
- `Authentication__CookieName=__Host-Journal.Auth`
- `Authentication__DataProtectionKeyPath=/var/data/data-protection-keys`
- `FileStorage__PrivateRoot=/var/data/private`
- `MongoDB__ConnectionString` and `MongoDB__DatabaseName` for a reachable production MongoDB deployment
- `Authentication__Google__ClientId` and `Authentication__Google__ClientSecret`
- `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__FromAddress`, and `Smtp__Security`

Add the Render service's HTTPS URL plus `/signin-google` to Google's authorized redirect URIs. Configure Cloudinary variables as well if profile-image uploads are required. Keep credentials in Render's environment settings, not in the repository. The persistent disk is required for the ASP.NET Data Protection key ring and private manuscript/reviewer files; choose and maintain a disk backup policy appropriate for those files.

### Deploying to Vercel

Vercel's Container runtime can build this application from `Dockerfile.vercel`. For an existing Vercel project, set **Settings → Build and Deployment → Framework Preset** to **Container**, then redeploy the latest commit if Vercel does not select the container automatically. The container listens on Vercel's default port 80, or on the configured `PORT`.

Vercel containers have an ephemeral, read-only filesystem apart from temporary `/tmp` storage. This application needs durable storage for Data Protection keys and private manuscript/reviewer files, so Vercel is not a suitable production host until those files and keys use durable external storage. Use Render with a persistent disk for the current configuration.

### Web application

Public journal pages include `/`, `/contact`, `/archives`, `/current-issue`, `/guidelines`, `/call-for-papers`, and `/about`. The archives, current-issue, and call-for-papers pages show empty states until publication data is available. The former `/archive` path redirects to `/archives`.

The account flow is implemented:

- Sign in: `/Identity/Account/Login`
- Registration: `/Identity/Account/Register`
- Account recovery: `/Identity/Account/ForgotPassword` and `/Identity/Account/ResetPassword`
- Account profile and active sessions: `/Identity/Account/Manage`
- Access denied: `/Identity/Account/AccessDenied`

Registration creates an account only after email verification. Password reset uses single-use, expiring links; successful reset revokes existing sessions. Sessions last seven days and can be individually or globally revoked. Google sign-in is enabled only when both OIDC client settings are supplied.

Admin, Author, Editor, and Reviewer workspaces require their corresponding role. Accounts support legacy single-role records and a `Roles` array for explicit multi-role access; the primary `Role` property remains for backward compatibility. Author submissions, Editor screening and decisions, and reviewer assignments/reports use shared persisted manuscript records; the Admin manuscript overview is read-only. Reviewers see only records assigned to their authenticated account, cannot access files before accepting an invitation, and receive no author names or contact details in the reviewer workspace. Reviewers can save private review drafts, score the journal's evaluation criteria, record structured factual issues, and submit versioned reports; editorial reads exclude unsubmitted drafts. Editors must confirm that a file is anonymized before assigning a reviewer. Public reviewer applications are stored with pending status, required declarations, selected expertise, and a CV kept in private file storage. The reviewer-application intake is not yet connected to an editorial review/approval screen. Invitation emails and in-app notification delivery are not yet configured. Revision handling, publication, audit history, and most account-management workflows remain incomplete.

The Archives and Current Issue pages can show a temporary, in-memory publication preview in Development when no real issues or published articles are available. `Archives:EnableDemoData` and `CurrentIssue:EnableDemoData` are enabled in `appsettings.Development.json`; remove or disable the relevant setting to hide a preview. The Current Issue preview reuses the latest sample archive issue and its papers. The Call for Papers page can show three illustrative calls in Development when there are no real active calls; `CallForPapers:EnableDemoData` controls that preview. Sample calls are not announced or accepting submissions. Preview records are never written to MongoDB, and real journal records automatically take precedence. The Archives monthly calendar filters papers by their recorded publication date.

## MongoDB configuration

Configure `MongoDB` in `appsettings.json` or through environment variables. Authentication stores accounts in the configured `users` collection and creates supporting unique and TTL indexes lazily when the first authentication operation is used. Manuscript submissions use the configured `Submissions` collection and create supporting indexes when the manuscript repository is first used. Use a dedicated production database and a restricted database user.

Authentication enforces unique normalized emails and unique provider/subject pairs. Older deployments may still have the legacy `ux_users_provider_subject` index, which is unique on subject alone. The application does not drop or migrate that index automatically; review existing data and indexes, take a backup, then have an authorized database operator migrate it explicitly.

Manuscript files and reviewer CVs are stored outside `wwwroot` under `FileStorage:PrivateRoot` (default: `App_Data/private`). Manuscripts accept PDF, DOC, or DOCX files up to 20 MiB; only the manuscript owner, authorized Editors, and assigned reviewers who accepted the review invitation can download them. Reviewer-application CVs accept PDF, DOC, or DOCX files up to 10 MiB and are not served publicly. Image binaries are stored in Cloudinary, not MongoDB. Existing public URL fields remain supported; public-content models support optional embedded `ImageAsset` metadata containing the Cloudinary public ID, asset ID, secure URL, format, resource type, dimensions, file size, folder, and timestamps for articles and issues, authors, editorial board members, calls, and announcements. Public views prefer the metadata URL and fall back to the legacy URL. Admin/Editor image-editing and upload workflows for this content are not yet implemented.

Workspace profile pictures are previewed locally, then uploaded server-side to Cloudinary as part of saving the profile. MongoDB stores the Cloudinary asset metadata and secure URL on the account; navigation and profile views use that saved URL. Replacing or removing a photo deletes its Cloudinary asset only after the account update succeeds and no other account references that asset. Failed cleanup is recorded in the `cloudinary_image_cleanup` collection and retried by a hosted service. Configure `Cloudinary__CloudName`, `Cloudinary__ApiKey`, and `Cloudinary__ApiSecret` in the root `.env` file or a deployment secret store. JPEG, PNG, and WebP uploads default to a 5 MiB maximum, 6000×6000 dimensions, and 24 million pixels; configure the corresponding `Cloudinary__MaximumImage*` settings in `.env` to adjust the limits. The hard size limit is 10 MiB. Keep the API secret server-side; uploads return an explicit configuration error until all three Cloudinary credentials are supplied.

In Development, the Web project loads a root `.env` file when present without overriding environment variables already set by the process. Copy `.env.example` to `.env` for local configuration and provide SMTP settings to enable email verification and password recovery.

## Authentication configuration

Set `Smtp:Host`, `Smtp:Port`, `Smtp:Username`, `Smtp:Password`, and `Smtp:FromAddress` for email delivery. For Google sign-in, configure both `Authentication:Google:ClientId` and `Authentication:Google:ClientSecret`, and register `https://<public-host>/signin-google` as an authorized redirect URI. Sign-in resolves an existing Google subject before considering email, links an unlinked subject only to a matching verified journal account, and fails closed on identity conflicts. The application never automatically transfers or merges provider identities; such cases require verified support reconciliation.

Production startup requires an HTTPS `APP_BASE_URL`, a non-loopback MongoDB connection, Google and SMTP configuration, an `Authentication:CookieName` beginning with `__Host-`, and a persistent `Authentication:DataProtectionKeyPath` shared by application instances. The development defaults in `appsettings.json` are not production credentials or deployment settings.

Use environment variables, a secrets provider, or a deployment secret store for credentials. Never commit secrets or private manuscript files.

Run the automated tests with:

```powershell
dotnet test .\tests\Journal.UnitTests\Journal.UnitTests.csproj
dotnet test .\tests\Journal.IntegrationTests\Journal.IntegrationTests.csproj
```

## Future development

Add features by preserving the existing boundaries: place domain types in Core, application workflows in Application, infrastructure implementations in Infrastructure, and presentation contracts in Web or API. Remaining work includes durable notification delivery, revision handling, publication and issue management, audit history, dynamic admin operations, and opt-in demo data for general-purpose dashboards.
# Journal-of-AI-Law-and-Human-Rights
