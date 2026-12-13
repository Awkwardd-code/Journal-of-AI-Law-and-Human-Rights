# Architecture

## Journal.Core

Contains domain documents and foundational contracts. It is independent of Web, API, Application, and Infrastructure dependencies.

## Journal.Application

Contains DTOs, feature interfaces, application services, validators, and mappings. It depends on Core and coordinates use cases without depending on ASP.NET or MongoDB implementation details.

## Journal.Infrastructure

Contains the official MongoDB configuration and future repositories, identity integration, email, private file storage, logging adapters, and external services. It implements contracts from Core or Application.

## Journal.Web

Hosts the MVC and Razor presentation layer. It may depend on Application and Infrastructure, and registers infrastructure services through dependency injection.

## Journal.API

Hosts future REST API endpoints and API middleware. It may depend on Application and Infrastructure, and registers infrastructure services through dependency injection.

## Tests

Unit tests focus on Core and Application behavior. Integration tests validate composed infrastructure and application behavior.

## Dependency direction

Web and API depend inward on Application and Infrastructure. Infrastructure implements Core/Application contracts. Core remains independent and has no application-framework or database dependencies.
