# Todo: E-commerce port, step 1: the same API contracts as the JVM sample

Plan: `plan.md`. Spec: `spec.md`.

## Steps

- [x] 1. Document ProblemDetails on the JVM error responses and move the JVM documentation tests into the module tests (1.1-1.7, 2.1-2.4)
- [x] 2. Copy the JVM EventCatalog into the .NET sample (3.1-3.3)
- [x] 3. Copy each module's JVM contracts: OpenAPI and AsyncAPI documents with stub endpoints and handlers (6.1-6.2, 7.1-7.16, 9.1-9.14, 11.1-11.16, 12.1-12.12, 14.1-14.14, 15.1-15.13, 4.1, 5.3)
- [x] 4. Copy the JVM API and purchase tests (8.1, 10.1, 13.1, 16.1, 18.1, 4.1, 5.1-5.3; app-level documentation part dropped by Q22)
- [x] 5. Port the shopping cart behaviour behind the cart API (19.1-19.7)
- [ ] 6. Port the shop pages (20.1-20.3)
- [ ] 7. Set Kafka up as in the JVM (21.1-21.4)
