# Progress: OpenAPI and AsyncAPI generation research

## Checked

- JVM build.gradle: springdoc-openapi-starter-webmvc-ui 3.2.0, springdoc-openapi-gradle-plugin 2.1.0 (boots the app on port 18086 with the in-memory profile and downloads 6 URLs into eventcatalog/specs), springwolf-core and springwolf-ui 2.9.0.
- JVM application.properties: springwolf docket with 3 servers and 4 groups; springdoc 2 groups by path pattern.
- JVM core/documentation: 9 custom Springwolf extensions (class scanner, module grouping, x-module, x-in-memory bindings, x-eventcatalog-message-type, message descriptions, queue binding descriptions, in-memory publishing controller, nested record payload creator).
- JVM ECommerceDocumentationTests: structural assertions, not a full-document diff.
- Target specs: inspected shape of asyncapi-payments, asyncapi-orders, openapi-shopping_carts, openapi-orders.
- .NET repo: Swashbuckle 10.3.1 in Core.WebApi and all 4 ECommerce APIs; Microsoft.AspNetCore.OpenApi 10.0.14 only in ProjectManagement.Api; no AsyncAPI library; Verify.XunitV3 33.4.0 in EventsVersioning.Tests; ECommerce uses Core.Kafka (one topic per producer, key = type name), Aspire 13.6.5, no RabbitMQ.

- NuGet: Saunter 0.13.0 (2024-01-16, last); Neuroglia.AsyncApi 3.0.6 (2025-04-08); LEGO AsyncAPI.NET 5.2.4 stable, 6.0.0-beta (2026-08-31); ByteBard.AsyncAPI.NET 4.0.0 (2026-10-30); Bielu.AspNetCore.AsyncApi 3.4.0 (2026-11-29, net10/net11); SlimMessageBus.Host.AsyncApi 3.6.1 (uses Saunter); Springwolf 3.0.0 released 2026-11-27 (JVM sample uses 2.9.0).
- Cloned bielu/Bielu.AspNetCore.ApiDescriptions to scratchpad, read README, attributes, multiple documents, build-time generation, Scalar broker console docs. Channel/Operation attributes are not AllowMultiple.

- Spike in scratchpad (net10, Microsoft.AspNetCore.OpenApi 10.0.15 + ApiDescription.Server 10.0.15 + Bielu.AspNetCore.AsyncApi 3.4.0): `dotnet build` wrote Spike.json, Spike_shopping_carts.json (OpenAPI) and Spike_payments.json (AsyncAPI). Recorded the shape differences in findings.md.

- Microsoft.AspNetCore.OpenApi docs (Context7, aspnetcore.docs): 3.1 default on .NET 10, named documents, ShouldInclude, build-time options.
- Springwolf docs: features, groups, publishing plugins.
- Other packages: Paramore.Brighter.AsyncAPI 10.8.2, ConcordIO.AsyncApi.Server 0.8.7, no first-party Wolverine or MassTransit support found.
- Diff tools: oasdiff v1.41.0, @asyncapi/diff 0.6.1, @asyncapi/cli 6.3.1, Verify 33.8.0.
- Removed the scratchpad spike and the cloned Bielu repository; no processes left running.

## Left

- Nothing. The harness refused to let the research agent write findings.md; the full findings were returned to the caller instead.
